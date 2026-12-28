using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Services;

namespace NihomeBackend.IntegrationTests.Controllers;

public sealed class RfqsControllerTests(NihomeWebApplicationFactory factory) : IntegrationTestBase(factory)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    { Converters = { new JsonStringEnumConverter() } };

    [Fact]
    public async Task Upload_FollowsTheRfqFileLimitSetInSettings_AndKeepsSupplierFileTypes()
    {
        const string settingsPath = "/api/site-settings/upload-limits/rfqs";
        var fixture = await SeedAsync();
        await LoginAsync("ADMIN");
        var original = (await ReadJsonAsync(await Client.GetAsync(settingsPath)))
            .GetProperty("maxFileSizeMb").GetInt32();
        async Task<HttpResponseMessage> Upload(string name, int megabytes)
        {
            using var form = new MultipartFormDataContent();
            form.Add(new ByteArrayContent(new byte[megabytes * 1024 * 1024]), "file", name);
            using var request = new HttpRequestMessage(HttpMethod.Post, Base(fixture.ProjectId) + "/documents/upload")
            { Content = form };
            request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
            return await Client.SendAsync(request);
        }
        try
        {
            (await Client.PutAsJsonAsync(settingsPath, new { maxFileSizeMb = 1 })).EnsureSuccessStatusCode();

            // Procurement uploads supplier files without settings permission but must know the limit.
            await LoginAsync("PROCUREMENT");
            (await ReadJsonAsync(await Client.GetAsync(settingsPath)))
                .GetProperty("maxFileSizeMb").GetInt32().Should().Be(1);
            var refused = await Upload("bao-gia-ncc-thep.pdf", 2);
            refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await refused.Content.ReadAsStringAsync()).Should()
                .Contain("bao-gia-ncc-thep.pdf").And.Contain("vượt giới hạn 1 MB");

            // Raised in Settings, a file above the old 26 MB request cap is accepted, and
            // RFQ evidence keeps its own type rule: a supplier's CAD drawing still uploads.
            await LoginAsync("ADMIN");
            (await Client.PutAsJsonAsync(settingsPath, new { maxFileSizeMb = 30 })).EnsureSuccessStatusCode();
            await LoginAsync("PROCUREMENT");
            var accepted = await Upload("bao-gia-ncc-thep.pdf", 27);
            accepted.StatusCode.Should().Be(HttpStatusCode.OK, await accepted.Content.ReadAsStringAsync());
            (await Upload("ban-ve-ket-cau.dwg", 1)).StatusCode.Should().Be(HttpStatusCode.OK);
        }
        finally
        {
            await LoginAsync("ADMIN");
            (await Client.PutAsJsonAsync(settingsPath, new { maxFileSizeMb = original })).EnsureSuccessStatusCode();
        }
    }

    [Fact]
    public async Task Lifecycle_PreservesRevisions_AwardsOnce_AndCreatesCorrectDownstreamContract()
    {
        var fixture = await SeedAsync();
        await LoginAsync("PROCUREMENT");
        var key = Guid.NewGuid().ToString();
        var draft = Draft(fixture);
        var created = await SendAsync(fixture.ProjectId, "", draft, key);
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        var detail = await DetailAsync(created);
        var replay = await SendAsync(fixture.ProjectId, "", draft, key);
        replay.Headers.GetValues("Idempotency-Replayed").Should().Contain("true");
        (await DetailAsync(replay)).Header.Id.Should().Be(detail.Header.Id);
        draft.Title = "Different payload";
        (await SendAsync(fixture.ProjectId, "", draft, key)).StatusCode.Should().Be(HttpStatusCode.Conflict);
        detail = await TransitionAsync(detail, "issue");
        var frozenLines = detail.Lines.Select(x => (x.ItemCode, x.Quantity)).ToList();
        detail = await SubmitAsync(detail, fixture.VendorId, 12.3456m, 0m);
        var firstBidId = detail.Bids.Single().Id;
        detail = await SubmitAsync(detail, fixture.OtherVendorId, 1m, null);
        detail.Bids.Single(x => x.VendorId == fixture.OtherVendorId).IsComplete.Should().BeFalse();
        detail.Bids.Single(x => x.VendorId == fixture.OtherVendorId).IsEligible.Should().BeFalse();
        detail = await SubmitAsync(detail, fixture.VendorId, 8.1234m, 2m);
        detail.Bids.Single(x => x.Id == firstBidId).IsCurrent.Should().BeFalse();
        detail.Bids.Single(x => x.Id == firstBidId).Lines.First().UnitPrice.Should().Be(12.3456m);
        detail.Lines.Select(x => (x.ItemCode, x.Quantity)).Should().Equal(frozenLines);
        detail.Lines[0].LowestUnitPrice.Should().Be(1m);
        var winningBid = detail.Bids.Single(x => x.VendorId == fixture.VendorId && x.IsCurrent);
        winningBid.Total.Should().Be(14.1543m); // 1.25 × 8.1234 rounded to 4dp, plus 2 × 2.
        winningBid.IsLowest.Should().BeTrue();
        detail = await TransitionAsync(detail, "evaluate");
        detail = await DetailAsync(await SendAsync(fixture.ProjectId, $"/{detail.Header.Id}/bids/evaluate",
            new RfqBidEvaluationRequest
            {
                BidId = winningBid.Id,
                CommercialScore = 90m,
                Note = "Commercial terms and delivery evidence reviewed.",
                RowVersion = detail.Header.RowVersion
            }));
        var materialRequestLineIds = await CreateApprovedMaterialRequestLinesAsync(fixture);
        var award = BatchAward(detail, winningBid.Id, materialRequestLineIds,
            "Complete scope and delivery confirmed");
        await AddFewQuotesEvidenceAsync(fixture, award);
        await LoginAsync("BGD");
        (await SendAsync(fixture.ProjectId, $"/{detail.Header.Id}/award-batch", award)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await SendAsync(fixture.ProjectId, $"/{detail.Header.Id}/award",
            new RfqAwardRequest { BidId = winningBid.Id, Reason = award.Reason, RowVersion = detail.Header.RowVersion }))
            .StatusCode.Should().Be(HttpStatusCode.Gone);
        var awarded = await ApproveSelectionAsync(detail, award, verifyReplay: true);
        awarded.Header.Status.Should().Be(RfqStatus.Awarded);
        awarded.SelectedBidId.Should().Be(winningBid.Id);
        JsonDocument.Parse(awarded.AwardSnapshotJson!).RootElement.GetProperty("comparison").GetProperty("Header").GetProperty("Status").GetInt32().Should().Be(2);
        var contract = await WithDbAsync(db => db.Contracts.AsNoTracking().SingleAsync(x => x.Id == awarded.ContractId));
        contract.Direction.Should().Be(ContractDirection.Downstream);
        contract.Type.Should().Be(ContractType.Supply);
        contract.CustomerId.Should().Be(fixture.CustomerId);
        contract.OperationalProjectId.Should().Be(fixture.ProjectId);
        contract.VendorId.Should().Be(fixture.VendorId);
        contract.Value.Should().Be(14.15m);
        contract.Status.Should().Be(ContractStatus.Draft);
        (await WithDbAsync(db => db.ContractLines.CountAsync(x => x.ContractId == contract.Id))).Should().Be(2);
        (await WithDbAsync(db => db.Contracts.CountAsync(x => x.OperationalProjectId == fixture.ProjectId))).Should().Be(1);
        var notified = await WithDbAsync(db => db.Notifications.Where(x => x.RefEntityType == "Rfq" && x.RefEntityId == detail.Header.Id)
            .Select(x => new { x.TemplateCode, x.UserId }).ToListAsync());
        notified.Count(x => x.TemplateCode == "procurement.rfq.issued").Should().Be(2);
        notified.Count(x => x.TemplateCode == "procurement.rfq.awarded").Should().Be(2);
        notified.Where(x => x.TemplateCode == "procurement.rfq.selection-pending").Select(x => x.UserId)
            .Should().BeEquivalentTo(new[] { await SeededUserIdAsync("DEPT_HEAD:PROCUREMENT"), await SeededUserIdAsync("BGD") });
        await LoginAsync("SUPER_ADMIN");
        var contractImpact = await Client.GetStringAsync($"/api/contracts/{contract.Id}/deletion-impact");
        contractImpact.Should().Contain("contract.rfqs").And.Contain("Block");
        await UploadSignedContractScanAsync(contract.Id);
        // A purchase contract is signed only after the limit-based approval (N-06); the review itself is covered in ContractsControllerTests.
        using var signRequest = new HttpRequestMessage(HttpMethod.Post, $"/api/contracts/{contract.Id}/transition")
        {
            Content = JsonContent.Create(new { newStatus = "Signed", rowVersion = await ApproveContractReviewAsync(contract.Id) }),
        };
        signRequest.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        var signed = await Client.SendAsync(signRequest);
        signed.IsSuccessStatusCode.Should().BeTrue(await signed.Content.ReadAsStringAsync());
        (await WithDbAsync(db => db.Contracts.SingleAsync(x => x.Id == contract.Id))).Status.Should().Be(ContractStatus.Signed);
        await LoginAsync("PROCUREMENT");
        var closed = await TransitionAsync(awarded, "close");
        closed.Header.Status.Should().Be(RfqStatus.Closed);
        (await SendAsync(fixture.ProjectId, $"/{closed.Header.Id}/cancel", new ProcurementTransitionRequest
        { RowVersion = closed.Header.RowVersion, Reason = "No longer needed" })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadAsync(closed)).Events.Should().HaveCount(closed.Events.Count);
    }

    [Theory]
    [InlineData(50, "PM")]
    [InlineData(49, "BGD")]
    [InlineData(null, "BGD")]
    public async Task Selection_AssignsTheRightActorsAndKeepsTheSubmittedRoute(int? limit, string finalRole)
    {
        var fixture = await SeedAsync();
        await LoginAsync("PROCUREMENT");
        var (legacyPending, proposal) = await SelectionProposalAsync(fixture);
        var head = await SeededUserIdAsync("DEPT_HEAD:PROCUREMENT");
        var finalApprover = await SeededUserIdAsync(finalRole);
        var otherRole = finalRole == "PM" ? "BGD" : "PM";
        var previousLimit = await SetSelectionLimitAsync(limit);
        try
        {
            var existing = await ReadAsync(legacyPending);
            existing.Header.Status.Should().Be(RfqStatus.UnderEvaluation);
            existing.Selection.Should().BeNull();
            var preview = await PreviewSelectionAsync(existing, proposal);
            preview.AmountVnd.Should().Be(50m);
            preview.LimitVnd.Should().Be(limit.HasValue ? (decimal?)limit.Value : null);
            preview.Steps[0].Candidates.Select(person => person.Id).Should().Contain(head).And.NotContain(fixture.OwnerId);
            preview.Steps[1].Candidates.Select(person => person.Id).Should().Contain(finalApprover)
                .And.NotContain(await SeededUserIdAsync(otherRole));
            proposal.ApproverUserIds = [head, finalApprover];
            var pending = await DetailAsync(await SendAsync(fixture.ProjectId, $"/{existing.Header.Id}/award-batch", proposal));
            pending.Selection!.Checked.Should().BeFalse();
            pending.Selection.CanWithdraw.Should().BeTrue();
            pending.ContractId.Should().BeNull();

            await AssertSelectionErrorAsync(await DecideSelectionAsync(pending, RfqSelectionDecision.Check), "RFQ_SELECTION_NOT_APPROVER");
            await LoginAsync(finalRole);
            await AssertSelectionErrorAsync(await DecideSelectionAsync(pending, RfqSelectionDecision.Approve), "RFQ_SELECTION_NOT_APPROVER");
            await SetSelectionLimitAsync(finalRole == "PM" ? null : 50m);

            await LoginAsync("DEPT_HEAD:PROCUREMENT");
            await AssertSelectionErrorAsync(await DecideSelectionAsync(pending, RfqSelectionDecision.Approve), "RFQ_SELECTION_STEP_CHANGED");
            (await DecideSelectionAsync(existing, RfqSelectionDecision.Check)).StatusCode.Should().Be(HttpStatusCode.Conflict);
            var checkedSelection = await DetailAsync(await DecideSelectionAsync(pending, RfqSelectionDecision.Check, "Supplier evidence checked."));
            checkedSelection.Selection!.Checked.Should().BeTrue();
            checkedSelection.Selection.LimitVnd.Should().Be(preview.LimitVnd);
            checkedSelection.ContractId.Should().BeNull();

            await LoginAsync(otherRole);
            await AssertSelectionErrorAsync(await DecideSelectionAsync(checkedSelection, RfqSelectionDecision.Approve), "RFQ_SELECTION_NOT_APPROVER");
            await LoginAsync(finalRole);
            (await ReadAsync(checkedSelection)).Selection!.CanDecide.Should().BeTrue();
            var awarded = await DetailAsync(await DecideSelectionAsync(checkedSelection, RfqSelectionDecision.Approve, "Approved selected quantities."));
            awarded.Header.Status.Should().Be(RfqStatus.Awarded);
            awarded.Selection.Should().BeNull();
            awarded.Events.Should().Contain(x => x.Action == "selection-checked" && x.Reason == "Supplier evidence checked.");
            awarded.Events.Should().Contain(x => x.Action == "selection-approved" && x.Reason == "Approved selected quantities.");
            (await WithDbAsync(db => db.Contracts.CountAsync(x => x.OperationalProjectId == fixture.ProjectId))).Should().Be(1);
        }
        finally
        {
            await SetSelectionLimitAsync(previousLimit);
        }
    }

    [Fact]
    public async Task Selection_ExcludesTheRfqAuthorEvenWhenTheyHoldTheCheckRight()
    {
        var fixture = await SeedAsync();
        var head = await SeededUserIdAsync("DEPT_HEAD:PROCUREMENT");
        await LoginAsync("DEPT_HEAD:PROCUREMENT");
        var draft = await CreateAsync(fixture);
        await LoginAsync("PROCUREMENT");
        var (detail, proposal) = await SelectionProposalAsync(fixture, draft);
        var preview = await PreviewSelectionAsync(detail, proposal);
        preview.Steps[0].Candidates.Should().NotContain(person => person.Id == head);
        proposal.ApproverUserIds = [head, await SeededUserIdAsync("BGD")];
        await AssertSelectionErrorAsync(await SendAsync(fixture.ProjectId, $"/{detail.Header.Id}/award-batch", proposal),
            "RFQ_SELECTION_CHECK_UNAVAILABLE");
    }

    [Fact]
    public async Task Selection_CanBeReturnedAndWithdrawnAndCannotModifyALegacyAward()
    {
        var fixture = await SeedAsync();
        await LoginAsync("PROCUREMENT");
        var (detail, proposal) = await SelectionProposalAsync(fixture);
        var (pending, _) = await SubmitForApprovalAsync(detail, proposal);
        await LoginAsync("DEPT_HEAD:PROCUREMENT");
        await AssertSelectionErrorAsync(await DecideSelectionAsync(pending, RfqSelectionDecision.Return, " "), "RFQ_SELECTION_REASON_REQUIRED");
        await AssertSelectionErrorAsync(await DecideSelectionAsync(pending, RfqSelectionDecision.Withdraw, "Wrong submitter"), "RFQ_SELECTION_NOT_SUBMITTER");
        var returned = await DetailAsync(await DecideSelectionAsync(pending, RfqSelectionDecision.Return, "Please revise the allocation."));
        returned.Selection.Should().BeNull();
        returned.Events.Should().Contain(x => x.Action == "selection-returned" && x.Reason == "Please revise the allocation.");
        (await WithDbAsync(db => db.Notifications.AnyAsync(x => x.RefEntityType == "Rfq" && x.RefEntityId == returned.Header.Id &&
            x.UserId == fixture.OwnerId && x.TemplateCode == "procurement.rfq.selection-returned"))).Should().BeTrue();
        proposal.RowVersion = returned.Header.RowVersion;
        (pending, _) = await SubmitForApprovalAsync(returned, proposal);
        var withdrawn = await DetailAsync(await DecideSelectionAsync(pending, RfqSelectionDecision.Withdraw, "Check other delivery dates."));
        withdrawn.Selection.Should().BeNull();
        withdrawn.Events.Should().Contain(x => x.Action == "selection-withdrawn" && x.Reason == "Check other delivery dates.");
        proposal.RowVersion = withdrawn.Header.RowVersion;
        var awarded = await ApproveSelectionAsync(withdrawn, proposal);
        JsonDocument.Parse(awarded.AwardSnapshotJson!).RootElement.GetProperty("previousSelections").GetArrayLength().Should().Be(2);

        const string legacySnapshot = """{"comparison":{"Header":{"Status":2}},"Lines":[]}""";
        await WithDbAsync(async db =>
        {
            (await db.Rfqs.FindAsync(awarded.Header.Id))!.AwardSnapshotJson = legacySnapshot;
            await db.SaveChangesAsync();
        });
        var legacyAward = await ReadAsync(awarded);
        legacyAward.Selection.Should().BeNull();
        legacyAward.AwardSnapshotJson.Should().Be(legacySnapshot);
        await AssertSelectionErrorAsync(await DecideSelectionAsync(legacyAward, RfqSelectionDecision.Approve), "RFQ_SELECTION_NOT_PENDING");
        var unchanged = await ReadAsync(legacyAward);
        unchanged.ContractId.Should().Be(awarded.ContractId);
        unchanged.AwardSnapshotJson.Should().Be(legacySnapshot);
    }

    [Fact]
    public async Task Selection_TheFinalApproverCannotCheckAsTheCheckersDelegate()
    {
        var fixture = await SeedAsync();
        await LoginAsync("PROCUREMENT");
        var (detail, proposal) = await SelectionProposalAsync(fixture);
        var today = await WithDbAsync(db => DisplaySettings.TodayAsync(db, CancellationToken.None));
        var head = await SeededUserIdAsync("DEPT_HEAD:PROCUREMENT");
        // The screen refuses this delegation (the Board lacks the head's rights); insert it to prove the server guard.
        var delegation = new ApprovalDelegation
        {
            DelegatorUserId = head,
            DelegateUserId = await SeededUserIdAsync("BGD"),
            StartDate = today,
            EndDate = today,
            Sources = PendingApprovalSources.RfqSelection,
            Reason = "Annual leave",
            CreatedByUserId = head,
        };
        await WithDbAsync(async db =>
        {
            db.ApprovalDelegations.Add(delegation);
            await db.SaveChangesAsync();
        });
        var previousLimit = await SetSelectionLimitAsync(null);
        try
        {
            var (pending, _) = await SubmitForApprovalAsync(detail, proposal);
            await LoginAsync("BGD");

            await AssertSelectionErrorAsync(await DecideSelectionAsync(pending, RfqSelectionDecision.Check), "RFQ_SELECTION_NOT_APPROVER");
        }
        finally
        {
            await SetSelectionLimitAsync(previousLimit);
            await WithDbAsync(async db =>
            {
                db.ApprovalDelegations.Remove(delegation);
                await db.SaveChangesAsync();
            });
        }
    }

    [Fact]
    public async Task Selection_DelegatedPmNeedsProjectScopeAndCanOnlyDecideTheAssignedRecord()
    {
        var fixture = await SeedAsync();
        await LoginAsync("PROCUREMENT");
        var otherProject = await SeedAsync();
        var (detail, proposal) = await SelectionProposalAsync(fixture);
        var previousLimit = await SetSelectionLimitAsync(50m);
        try
        {
            var standIn = await WithDbAsync(async db =>
            {
                var pm = (await db.Users.FindAsync(fixture.PmId))!;
                var user = new ApplicationUser
                {
                    FullName = "Trương Đức Minh",
                    Email = $"pm.{Guid.NewGuid():N}@nihome.test",
                    PhoneNumber = "09" + Random.Shared.Next(10_000_000, 99_999_999),
                    RoleEntityId = pm.RoleEntityId,
                    DepartmentRoleGroupId = pm.DepartmentRoleGroupId,
                    IsActive = true,
                };
                user.PasswordHash = new PasswordService().Hash(user, TestDataSeeder.DefaultPassword);
                db.Users.Add(user);
                await db.SaveChangesAsync();
                return user;
            });
            const string delegationsUrl = "/api/approval-delegations";
            var today = await WithDbAsync(db => DisplaySettings.TodayAsync(db, CancellationToken.None));
            await LoginAsync("PM");
            using var delegation = await Client.PostAsJsonAsync(delegationsUrl, new
            {
                delegateUserId = standIn.Id,
                startDate = today,
                endDate = today.AddDays(1),
                sources = new[] { PendingApprovalSources.RfqSelection },
                reason = "Annual leave",
            });
            delegation.StatusCode.Should().Be(HttpStatusCode.OK, await delegation.Content.ReadAsStringAsync());

            var (pending, _) = await SubmitForApprovalAsync(detail, proposal);
            await LoginAsync("DEPT_HEAD:PROCUREMENT");
            var checkedSelection = await DetailAsync(await DecideSelectionAsync(pending, RfqSelectionDecision.Check));

            Client.DefaultRequestHeaders.Authorization = null;
            await AuthTestHelper.AuthenticateAsync(Client, client =>
                AuthTestHelper.LoginAsync(client, standIn.PhoneNumber!, TestDataSeeder.DefaultPassword));
            (await DecideSelectionAsync(checkedSelection, RfqSelectionDecision.Approve)).StatusCode.Should().Be(HttpStatusCode.NotFound);

            await WithDbAsync(async db =>
            {
                foreach (var projectId in new[] { fixture.ProjectId, otherProject.ProjectId })
                    db.OperationalProjectMembers.Add(new OperationalProjectMember
                    {
                        OperationalProjectId = projectId,
                        UserId = standIn.Id,
                        Position = "Project manager covering leave",
                        StartedAt = DateTime.UtcNow,
                        CreatedByUserId = fixture.PmId,
                        UpdatedByUserId = fixture.PmId,
                    });
                await db.SaveChangesAsync();
            });
            var pick = (await ReadAsync(checkedSelection)).Selection!;
            pick.CanDecide.Should().BeTrue();
            using var wrongRecord = await SendAsync(otherProject.ProjectId, $"/{detail.Header.Id}/selection-decision",
                new RfqSelectionDecisionRequest { Decision = RfqSelectionDecision.Approve, RowVersion = checkedSelection.Header.RowVersion });
            wrongRecord.StatusCode.Should().Be(HttpStatusCode.NotFound);

            var awarded = await DetailAsync(await DecideSelectionAsync(checkedSelection, RfqSelectionDecision.Approve, "Checked scope and commercial terms."));
            awarded.Header.Status.Should().Be(RfqStatus.Awarded);
            var history = await Client.GetFromJsonAsync<ApprovalDelegationRecordUseResponse[]>(
                $"{delegationsUrl}/uses?source={PendingApprovalSources.RfqSelection}&recordId={detail.Header.Id}", JsonOptions);
            history.Should().ContainSingle().Which.DelegateName.Should().Be(standIn.FullName);
        }
        finally
        {
            await SetSelectionLimitAsync(previousLimit);
        }
    }

    [Fact]
    public async Task Selection_AManagerCanWithdrawOnceTheAssigneeCanNoLongerAct()
    {
        var fixture = await SeedAsync();
        await LoginAsync("PROCUREMENT");
        var (detail, proposal) = await SelectionProposalAsync(fixture);
        var previousLimit = await SetSelectionLimitAsync(50m);
        try
        {
            var (pending, _) = await SubmitForApprovalAsync(detail, proposal);
            await LoginAsync("DEPT_HEAD:PROCUREMENT");
            var checkedSelection = await DetailAsync(await DecideSelectionAsync(pending, RfqSelectionDecision.Check));
            checkedSelection.Selection!.CanWithdraw.Should().BeFalse();
            await WithDbAsync(async db =>
            {
                (await db.OperationalProjects.FindAsync(fixture.ProjectId))!.ProjectManagerUserId = fixture.OwnerId;
                await db.SaveChangesAsync();
            });

            var stranded = await ReadAsync(checkedSelection);
            stranded.Selection!.CanWithdraw.Should().BeTrue();
            var withdrawn = await DetailAsync(await DecideSelectionAsync(stranded, RfqSelectionDecision.Withdraw,
                "The project manager changed."));
            withdrawn.Selection.Should().BeNull();
        }
        finally
        {
            await SetSelectionLimitAsync(previousLimit);
        }
    }

    [Fact]
    public async Task Selection_ComparesLimitABeforeVat()
    {
        var fixture = await SeedAsync();
        await LoginAsync("PROCUREMENT");
        var (detail, proposal) = await SelectionProposalAsync(fixture, vatPercent: 10m);
        var previousLimit = await SetSelectionLimitAsync(50m);
        try
        {
            var preview = await PreviewSelectionAsync(detail, proposal);

            preview.AmountVnd.Should().Be(50m);
            preview.Steps[1].Candidates.Select(person => person.Id).Should().Contain(fixture.PmId);
        }
        finally
        {
            await SetSelectionLimitAsync(previousLimit);
        }
    }

    private async Task<(RfqDetailResponse Detail, RfqBatchAwardRequest Proposal)> SelectionProposalAsync(
        Fixture fixture, RfqDetailResponse? draft = null, decimal vatPercent = 0m)
    {
        var detail = await TransitionAsync(draft ?? await CreateAsync(fixture), "issue");
        var quote = Bid(detail, fixture.VendorId, 8m, 20m);
        quote.VatPercent = vatPercent;
        detail = await DetailAsync(await SendAsync(fixture.ProjectId, $"/{detail.Header.Id}/bids", quote));
        detail = await TransitionAsync(detail, "evaluate");
        var bidId = detail.Bids.Single().Id;
        detail = await DetailAsync(await SendAsync(fixture.ProjectId, $"/{detail.Header.Id}/bids/evaluate",
            new RfqBidEvaluationRequest { BidId = bidId, CommercialScore = 90m, Note = "Reviewed delivery and price.", RowVersion = detail.Header.RowVersion }));
        var proposal = BatchAward(detail, bidId, await CreateApprovedMaterialRequestLinesAsync(fixture), "Best value for listed items");
        await AddFewQuotesEvidenceAsync(fixture, proposal);
        return (detail, proposal);
    }

    private Task<decimal?> SetSelectionLimitAsync(decimal? limit) => WithDbAsync(async db =>
    {
        var settings = await db.SiteSettings.SingleAsync();
        var previous = settings.ProcurementApprovalLimit;
        settings.ProcurementApprovalLimit = limit;
        await db.SaveChangesAsync();
        return previous;
    });

    private static async Task AssertSelectionErrorAsync(HttpResponseMessage response, string code)
    {
        using (response)
        {
            var body = await response.Content.ReadAsStringAsync();
            response.StatusCode.Should().Be(HttpStatusCode.BadRequest, body);
            using var error = JsonDocument.Parse(body);
            error.RootElement.GetProperty("code").GetString().Should().Be(code);
        }
    }

    [Fact]
    public async Task Comparison_ReportsInactiveVendor_WithoutLosingPartialZeroPriceMinimum()
    {
        var fixture = await SeedAsync();
        await LoginAsync("PROCUREMENT");
        var detail = await TransitionAsync(await CreateAsync(fixture), "issue");
        detail = await SubmitAsync(detail, fixture.VendorId, 0m, 20m);
        detail = await SubmitAsync(detail, fixture.OtherVendorId, 0m, null);
        detail.Vendors.Should().OnlyContain(vendor => vendor.IsActive);
        detail.Lines[0].LowestUnitPrice.Should().Be(0m);

        await WithDbAsync(async db =>
        {
            (await db.Vendors.FindAsync(fixture.VendorId))!.IsActive = false;
            await db.SaveChangesAsync();
        });
        detail = await ReadAsync(detail);
        detail.Vendors.Single(vendor => vendor.Id == fixture.VendorId).IsActive.Should().BeFalse();
        detail.Vendors.Single(vendor => vendor.Id == fixture.OtherVendorId).IsActive.Should().BeTrue();
        detail.Lines[0].LowestUnitPrice.Should().Be(0m);
        detail.Lines[1].LowestUnitPrice.Should().BeNull();
        detail.Bids.Should().OnlyContain(bid => !bid.IsEligible && !bid.IsLowest);
        detail.Bids.Single(bid => bid.VendorId == fixture.OtherVendorId).IsComplete.Should().BeFalse();
        var references = await Client.GetAsync(Base(fixture.ProjectId) + "/references");
        references.EnsureSuccessStatusCode();
        var vendors = (await ReadJsonAsync(references)).GetProperty("vendors").EnumerateArray().ToList();
        vendors.Should().NotContain(vendor => vendor.GetProperty("id").GetInt32() == fixture.VendorId);
        vendors.Should().OnlyContain(vendor => vendor.GetProperty("isActive").GetBoolean());
    }

    [Theory]
    [InlineData("title")]
    [InlineData("long-title")]
    [InlineData("past-deadline")]
    [InlineData("owner")]
    [InlineData("empty-vendors")]
    [InlineData("duplicate-vendor")]
    [InlineData("inactive-vendor")]
    [InlineData("cross-project-boq")]
    [InlineData("unapproved-boq")]
    [InlineData("empty-lines")]
    [InlineData("duplicate-line")]
    [InlineData("cross-project-line")]
    [InlineData("zero-quantity")]
    [InlineData("over-limit")]
    [InlineData("quantity-precision")]
    [InlineData("note-length")]
    public async Task InvalidDraft_IsRejectedWithoutCreatingRfq(string partition)
    {
        var fixture = await SeedAsync();
        var draft = Draft(fixture);
        switch (partition)
        {
            case "title": draft.Title = "   "; break;
            case "long-title": draft.Title = new string('x', 201); break;
            case "past-deadline": draft.DueAt = DateTime.UtcNow.AddMinutes(-1); break;
            case "owner": draft.OwnerUserId = fixture.PmId; break;
            case "empty-vendors": draft.VendorIds.Clear(); break;
            case "duplicate-vendor": draft.VendorIds.Add(fixture.VendorId); break;
            case "inactive-vendor": await WithDbAsync(async db => { (await db.Vendors.FindAsync(fixture.VendorId))!.IsActive = false; await db.SaveChangesAsync(); }); break;
            case "cross-project-boq": draft.SourceBoqRevisionId = (await SeedAsync()).RevisionId; break;
            case "unapproved-boq": await WithDbAsync(async db => { (await db.ProjectBoqRevisions.FindAsync(fixture.RevisionId))!.Status = ProjectBoqRevisionStatus.Draft; await db.SaveChangesAsync(); }); break;
            case "empty-lines": draft.Lines.Clear(); break;
            case "duplicate-line": draft.Lines.Add(draft.Lines[0]); break;
            case "cross-project-line": draft.Lines[0].ProjectBoqLineId = (await SeedAsync()).LineIds[0]; break;
            case "zero-quantity": draft.Lines[0].Quantity = 0; break;
            case "over-limit": draft.Lines[0].Quantity = 1.250001m; break;
            case "quantity-precision": draft.Lines[0].Quantity = 0.0000001m; break;
            case "note-length": draft.Note = new string('x', 2001); break;
        }
        await LoginAsync("PROCUREMENT");
        (await SendAsync(fixture.ProjectId, "", draft)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await WithDbAsync(db => db.Rfqs.CountAsync(x => x.OperationalProjectId == fixture.ProjectId))).Should().Be(0);
    }

    [Fact]
    public async Task DraftUpdates_RequireConcurrency_AndIssuedScopeCannotChange()
    {
        var fixture = await SeedAsync();
        await LoginAsync("PROCUREMENT");
        var detail = await CreateAsync(fixture);
        var draft = Draft(fixture);
        var url = $"/{detail.Header.Id}";
        (await SendAsync(fixture.ProjectId, url, draft, method: HttpMethod.Put)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        draft.RowVersion = detail.Header.RowVersion;
        draft.Title = "Revised package";
        var updated = await DetailAsync(await SendAsync(fixture.ProjectId, url, draft, method: HttpMethod.Put));
        updated.Header.Title.Should().Be("Revised package");
        updated.Lines.Select(x => x.Id).Should().Equal(detail.Lines.Select(x => x.Id));
        draft.Title = "Stale overwrite";
        (await SendAsync(fixture.ProjectId, url, draft, method: HttpMethod.Put)).StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await ReadAsync(updated)).Header.Title.Should().Be("Revised package");
        updated = await TransitionAsync(updated, "issue");
        draft.RowVersion = updated.Header.RowVersion;
        (await SendAsync(fixture.ProjectId, url, draft, method: HttpMethod.Put)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadAsync(updated)).Header.RowVersion.Should().Be(updated.Header.RowVersion);
    }

    [Fact]
    public async Task ASupplierRemovedFromTheApprovedList_CannotBeIssuedToOrQuote()
    {
        var fixture = await SeedAsync();
        await LoginAsync("PROCUREMENT");
        var detail = await CreateAsync(fixture);
        Task SetApprovedAsync(bool approved) => WithDbAsync(async db =>
        {
            (await db.Vendors.FindAsync(fixture.VendorId))!.ApprovedAt = approved ? DateTime.UtcNow : null;
            await db.SaveChangesAsync();
        });
        async Task RefusedAsync(HttpResponseMessage response)
        {
            response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await response.Content.ReadAsStringAsync()).Should().Contain("RFQ_VENDOR_NOT_APPROVED");
        }

        await SetApprovedAsync(false);
        var url = $"/{detail.Header.Id}";
        var draft = Draft(fixture);
        draft.RowVersion = detail.Header.RowVersion;
        await RefusedAsync(await SendAsync(fixture.ProjectId, $"{url}/issue",
            new ProcurementTransitionRequest { RowVersion = detail.Header.RowVersion }));
        await RefusedAsync(await SendAsync(fixture.ProjectId, url, draft, method: HttpMethod.Put));
        (await ReadAsync(detail)).Vendors.Single(x => x.Id == fixture.VendorId).IsApproved.Should().BeFalse();

        await SetApprovedAsync(true);
        detail = await TransitionAsync(detail, "issue");
        await SetApprovedAsync(false);
        await RefusedAsync(await SendAsync(fixture.ProjectId, $"{url}/bids", Bid(detail, fixture.VendorId, 10m, 20m)));
    }

    [Fact]
    public async Task ADraftInvitingAStoppedSupplier_IsIssuedOnlyAfterThatSupplierIsRemoved()
    {
        var fixture = await SeedAsync();
        await LoginAsync("PROCUREMENT");
        var detail = await CreateAsync(fixture);
        await WithDbAsync(async db =>
        {
            (await db.Vendors.FindAsync(fixture.VendorId))!.IsActive = false;
            await db.SaveChangesAsync();
        });
        var url = $"/{detail.Header.Id}";
        var draft = Draft(fixture);
        draft.RowVersion = detail.Header.RowVersion;

        foreach (var refused in new[]
        {
            await SendAsync(fixture.ProjectId, $"{url}/issue", new ProcurementTransitionRequest { RowVersion = detail.Header.RowVersion }),
            await SendAsync(fixture.ProjectId, url, draft, method: HttpMethod.Put),
        })
        {
            refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await refused.Content.ReadAsStringAsync()).Should().Contain("RFQ_VENDOR_INACTIVE");
        }

        draft.VendorIds = [fixture.OtherVendorId];
        var saved = await DetailAsync(await SendAsync(fixture.ProjectId, url, draft, method: HttpMethod.Put));
        saved.Vendors.Select(vendor => vendor.Id).Should().Equal(fixture.OtherVendorId);
        (await TransitionAsync(saved, "issue")).Header.Status.Should().Be(RfqStatus.Issued);
    }

    [Fact]
    public async Task ProjectScope_IsEnforcedOnReadWriteExportReferencesAndCachedReplay()
    {
        var fixture = await SeedAsync();
        var other = await SeedAsync();
        await LoginAsync("PROCUREMENT");
        var key = Guid.NewGuid().ToString();
        var draft = Draft(fixture);
        var detail = await DetailAsync(await SendAsync(fixture.ProjectId, "", draft, key));
        var unrelated = await CreateAsync(other);
        (await Client.GetAsync(Base(other.ProjectId) + $"/{detail.Header.Id}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await SendAsync(other.ProjectId, $"/{detail.Header.Id}/issue", new ProcurementTransitionRequest { RowVersion = detail.Header.RowVersion }))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);
        var list = await Client.GetStringAsync(Base(fixture.ProjectId));
        list.Should().Contain(detail.Header.Code).And.NotContain(unrelated.Header.Code);
        var export = await Client.GetStringAsync(Base(fixture.ProjectId) + "/export");
        export.Should().Contain(detail.Header.Code).And.NotContain(unrelated.Header.Code);
        await WithDbAsync(async db =>
        {
            var member = await db.OperationalProjectMembers.SingleAsync(x => x.OperationalProjectId == fixture.ProjectId && x.UserId == fixture.OwnerId);
            member.EndedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
        });
        foreach (var suffix in new[] { "", "/export", "/references", $"/{detail.Header.Id}", $"/{detail.Header.Id}/export", $"/{detail.Header.Id}/documents/1/download" })
            (await Client.GetAsync(Base(fixture.ProjectId) + suffix)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await SendAsync(fixture.ProjectId, "", draft, key)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        Client.DefaultRequestHeaders.Authorization = null;
        (await Client.GetAsync(Base(other.ProjectId))).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        await LoginAsync("SALE");
        (await Client.GetAsync(Base(other.ProjectId))).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task TenderRfq_LinksToPreparingTenderOfSameProject_AndListFiltersByTender()
    {
        // M-03: Procurement asks supplier prices for a bid; the RFQ keeps a link to its tender.
        var fixture = await SeedAsync();
        var other = await SeedAsync();
        var tenderId = await AddTenderAsync(fixture, TenderStatus.Preparing);
        var submittedTenderId = await AddTenderAsync(fixture, TenderStatus.Submitted);
        var otherProjectTenderId = await AddTenderAsync(other, TenderStatus.Preparing);
        await LoginAsync("PROCUREMENT");
        // Procurement picks the tender on the RFQ form: only this project's tenders in preparation.
        var references = await Client.GetFromJsonAsync<RfqReferenceResponse>(Base(fixture.ProjectId) + "/references", JsonOptions);
        references!.Tenders!.Select(x => x.Id).Should().Equal(tenderId);

        foreach (var rejected in new[] { submittedTenderId, otherProjectTenderId })
        {
            var invalid = Draft(fixture);
            invalid.SourceTenderId = rejected;
            (await SendAsync(fixture.ProjectId, "", invalid)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        }
        (await WithDbAsync(db => db.Rfqs.CountAsync(x => x.OperationalProjectId == fixture.ProjectId))).Should().Be(0);

        var draft = Draft(fixture);
        draft.SourceTenderId = tenderId;
        var linked = await DetailAsync(await SendAsync(fixture.ProjectId, "", draft));
        linked.Header.SourceTenderId.Should().Be(tenderId);
        linked.Header.SourceTenderCode.Should().NotBeNullOrWhiteSpace();
        var unlinked = await CreateAsync(fixture);
        unlinked.Header.SourceTenderId.Should().BeNull();

        var list = await Client.GetFromJsonAsync<RfqListResponse>(Base(fixture.ProjectId) + $"?sourceTenderId={tenderId}", JsonOptions);
        list!.Items.Select(x => x.Id).Should().Equal(linked.Header.Id);
        list.Items.Single().SourceTenderCode.Should().Be(linked.Header.SourceTenderCode);

        await WithDbAsync(async db =>
        {
            (await db.Tenders.SingleAsync(x => x.Id == tenderId)).ArchivedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
        });
        var stale = await SendAsync(fixture.ProjectId, "", draft);
        stale.StatusCode.Should().Be(HttpStatusCode.Conflict);
        using var error = JsonDocument.Parse(await stale.Content.ReadAsStringAsync());
        error.RootElement.GetProperty("code").GetString().Should().Be("RECORD_ARCHIVED");
        (await WithDbAsync(db => db.Rfqs.CountAsync(x => x.OperationalProjectId == fixture.ProjectId))).Should().Be(2);
    }

    [Fact]
    public async Task TenderRfq_CanPriceTenderApprovedBoq_ButCannotBeAwardedUntilBoqIsApproved()
    {
        var fixture = await SeedAsync();
        var tenderId = await AddTenderAsync(fixture, TenderStatus.Preparing);
        await WithDbAsync(async db => { (await db.ProjectBoqRevisions.FindAsync(fixture.RevisionId))!.Status = ProjectBoqRevisionStatus.TenderApproved; await db.SaveChangesAsync(); });
        await LoginAsync("PROCUREMENT");

        // Only an RFQ linked to a tender may use the tender-approved BOQ.
        (await SendAsync(fixture.ProjectId, "", Draft(fixture))).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var references = await Client.GetFromJsonAsync<RfqReferenceResponse>(Base(fixture.ProjectId) + "/references", JsonOptions);
        references!.Revisions.Should().ContainSingle(x => x.Id == fixture.RevisionId && x.Tender);

        var draft = Draft(fixture);
        draft.SourceTenderId = tenderId;
        var detail = await DetailAsync(await SendAsync(fixture.ProjectId, "", draft));
        detail.TenderBoq.Should().BeTrue();
        detail = await TransitionAsync(detail, "issue");
        detail = await SubmitAsync(detail, fixture.VendorId, 10m, 20m);
        detail = await TransitionAsync(detail, "evaluate");
        var bidId = detail.Bids.Single().Id;
        detail = await DetailAsync(await SendAsync(fixture.ProjectId, $"/{detail.Header.Id}/bids/evaluate",
            new RfqBidEvaluationRequest { BidId = bidId, CommercialScore = 90m, Note = "Commercial terms reviewed.", RowVersion = detail.Header.RowVersion }));

        var materialRequestLineIds = await CreateApprovedMaterialRequestLinesAsync(fixture);
        var award = BatchAward(detail, bidId, materialRequestLineIds, "Complete scope confirmed");
        await AddFewQuotesEvidenceAsync(fixture, award);
        (await SendAsync(fixture.ProjectId, $"/{detail.Header.Id}/award-batch", award)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadAsync(detail)).Header.Status.Should().Be(RfqStatus.UnderEvaluation);

        // The block lifts once Procurement promotes the tender BOQ to the contract BOQ.
        await WithDbAsync(async db => { (await db.ProjectBoqRevisions.FindAsync(fixture.RevisionId))!.Status = ProjectBoqRevisionStatus.Approved; await db.SaveChangesAsync(); });
        (await ApproveSelectionAsync(detail, award)).Header.Status.Should().Be(RfqStatus.Awarded);
    }

    private Task<int> AddTenderAsync(Fixture fixture, TenderStatus status) => WithDbAsync(async db =>
    {
        var tender = new Tender
        {
            Code = $"TD-{Guid.NewGuid():N}"[..18],
            Name = "Gói thầu hỏi giá NCC",
            CustomerId = fixture.CustomerId,
            OperationalProjectId = fixture.ProjectId,
            InvitationSource = "Direct",
            InvitationReceivedByUserId = fixture.PmId,
            SubmissionDeadline = DateTime.UtcNow.AddDays(20),
            Status = status,
        };
        db.Tenders.Add(tender);
        await db.SaveChangesAsync();
        return tender.Id;
    });

    [Fact]
    public async Task List_FiltersSortsPaginates_AndExportUsesSameSelection()
    {
        var fixture = await SeedAsync();
        await LoginAsync("PROCUREMENT");
        var first = await CreateAsync(fixture);
        var secondDraft = Draft(fixture);
        secondDraft.Title = "=SUM(1,1)";
        secondDraft.DueAt = first.Header.DueAt.AddDays(1);
        var second = await DetailAsync(await SendAsync(fixture.ProjectId, "", secondDraft));
        var list = await Client.GetFromJsonAsync<RfqListResponse>(Base(fixture.ProjectId) + "?sortBy=dueAt&sortDirection=asc&pageSize=1", JsonOptions);
        list!.Total.Should().Be(2);
        list.Items.Single().Id.Should().Be(first.Header.Id);
        var page = await Client.GetFromJsonAsync<RfqListResponse>(Base(fixture.ProjectId) + "?sortBy=dueAt&sortDirection=asc&pageSize=1&page=2", JsonOptions);
        page!.Items.Single().Id.Should().Be(second.Header.Id);
        var filter = $"?search=SUM&status=Draft&ownerUserId={fixture.OwnerId}&dueFrom={Uri.EscapeDataString(first.Header.DueAt.ToString("O"))}";
        (await Client.GetFromJsonAsync<RfqListResponse>(Base(fixture.ProjectId) + filter, JsonOptions))!.Items.Single().Id.Should().Be(second.Header.Id);
        var export = await Client.GetStringAsync(Base(fixture.ProjectId) + "/export" + filter);
        export.Should().Contain("'=SUM(1,1)").And.NotContain(first.Header.Code);
        (await Client.GetAsync(Base(fixture.ProjectId) + "?page=0")).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await Client.GetAsync(Base(fixture.ProjectId) + "?status=999")).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await Client.GetAsync(Base(fixture.ProjectId) + "?dueFrom=2030-01-02&dueTo=2030-01-01")).StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Theory]
    [InlineData("cross-rfq-line")]
    [InlineData("uninvited-vendor")]
    [InlineData("negative-price")]
    [InlineData("precision")]
    [InlineData("empty-lines")]
    [InlineData("duplicate-lines")]
    [InlineData("payment-terms")]
    [InlineData("lead-time")]
    [InlineData("validity")]
    [InlineData("overflow")]
    [InlineData("wrong-document")]
    public async Task InvalidBid_PreservesRfqAndHistory(string partition)
    {
        var fixture = await SeedAsync();
        await LoginAsync("PROCUREMENT");
        var detail = await TransitionAsync(await CreateAsync(fixture), "issue");
        var bid = Bid(detail, fixture.VendorId, 2m, 3m);
        switch (partition)
        {
            case "cross-rfq-line": bid.Lines[0].RfqLineId = int.MaxValue; break;
            case "uninvited-vendor": bid.VendorId = (await SeedAsync()).VendorId; break;
            case "negative-price": bid.Lines[0].UnitPrice = -1; break;
            case "precision": bid.Lines[0].UnitPrice = 1.00001m; break;
            case "empty-lines": bid.Lines.Clear(); break;
            case "duplicate-lines": bid.Lines.Add(bid.Lines[0]); break;
            case "payment-terms": bid.PaymentTerms = "  "; break;
            case "lead-time": bid.LeadTimeDays = -1; break;
            case "validity": bid.ValidUntil = detail.Header.DueAt.AddDays(-1); break;
            case "overflow": bid.Lines[0].UnitPrice = 1000000000000m; break;
            case "wrong-document": bid.DocumentIds.Add(long.MaxValue); break;
        }
        (await SendAsync(fixture.ProjectId, $"/{detail.Header.Id}/bids", bid)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var unchanged = await ReadAsync(detail);
        unchanged.Header.RowVersion.Should().Be(detail.Header.RowVersion);
        unchanged.Bids.Should().BeEmpty();
        unchanged.Events.Should().HaveCount(detail.Events.Count);
    }

    [Fact]
    public async Task WithdrawalAndExpiredBid_CannotBeAwarded_AndZeroPricesRemainExplicit()
    {
        var fixture = await SeedAsync();
        await LoginAsync("PROCUREMENT");
        var detail = await TransitionAsync(await CreateAsync(fixture), "issue");
        detail = await SubmitAsync(detail, fixture.VendorId, 0m, 0m);
        detail.Bids.Single().Total.Should().Be(0);
        detail.Lines.Should().OnlyContain(x => x.LowestUnitPrice == 0);
        var bidId = detail.Bids.Single().Id;
        detail = await DetailAsync(await SendAsync(fixture.ProjectId, $"/{detail.Header.Id}/bids/{bidId}/withdraw", new ProcurementTransitionRequest
        { RowVersion = detail.Header.RowVersion, Reason = new string('R', 2000) }));
        detail.Events.Single(x => x.Action == "bid-withdrawn").Reason.Should().HaveLength(2000);
        detail.Bids.Single().IsEligible.Should().BeFalse();
        detail.Lines.Should().OnlyContain(x => x.LowestUnitPrice == null);
        detail = await SubmitAsync(detail, fixture.OtherVendorId, 10m, 20m);
        detail = await TransitionAsync(detail, "evaluate");
        var currentId = detail.Bids.Single(x => x.VendorId == fixture.OtherVendorId).Id;
        await WithDbAsync(async db => { (await db.RfqBids.FindAsync(currentId))!.ValidUntil = DateTime.UtcNow.AddDays(-2); await db.SaveChangesAsync(); });
        foreach (var rejectedId in new[] { bidId, currentId })
        {
            var attempt = new RfqBatchAwardRequest
            {
                RowVersion = detail.Header.RowVersion,
                Reason = "Attempt invalid award",
                Lines = detail.Lines.Select(line => new RfqBatchAwardLineRequest
                {
                    BidId = rejectedId,
                    RfqLineId = line.Id,
                    Quantity = line.Quantity,
                    ContractType = ContractType.Supply,
                    MaterialRequestAllocations = [new() { MaterialRequestLineId = int.MaxValue, Quantity = line.Quantity }],
                }).ToList(),
            };
            await AddFewQuotesEvidenceAsync(fixture, attempt);
            (await SendAsync(fixture.ProjectId, $"/{detail.Header.Id}/award-batch", attempt)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        }
        (await WithDbAsync(db => db.Contracts.CountAsync(x => x.OperationalProjectId == fixture.ProjectId))).Should().Be(0);
        (await ReadAsync(detail)).Header.RowVersion.Should().Be(detail.Header.RowVersion);
    }

    [Fact]
    public async Task Files_AreProjectScoped_AndLinkedEvidenceBlocksDeletion()
    {
        var fixture = await SeedAsync();
        var other = await SeedAsync();
        var fileId = await AddDocumentAsync(fixture.ProjectId);
        var wrongFileId = await AddDocumentAsync(other.ProjectId);
        await LoginAsync("PROCUREMENT");
        var detail = await CreateAsync(fixture);
        (await SendAsync(fixture.ProjectId, $"/{detail.Header.Id}/documents", new RfqAttachDocumentRequest
        { DocumentId = wrongFileId, RowVersion = detail.Header.RowVersion })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        detail = await DetailAsync(await SendAsync(fixture.ProjectId, $"/{detail.Header.Id}/documents", new RfqAttachDocumentRequest
        { DocumentId = fileId, RowVersion = detail.Header.RowVersion }));
        detail.Documents.Single().Id.Should().Be(fileId);
        (await WithDbAsync(db => db.ProjectDocuments.SingleAsync(x => x.Id == fileId))).SourceRecordId.Should().Be(detail.Header.Id);
        var references = await Client.GetFromJsonAsync<RfqReferenceResponse>(Base(fixture.ProjectId) + "/references", JsonOptions);
        references!.Documents.Should().NotContain(x => x.Id == fileId || x.Id == wrongFileId);
        (await Client.GetAsync(Base(other.ProjectId) + $"/{detail.Header.Id}/documents/{fileId}/download")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        using var scope = Factory.Services.CreateScope();
        var documentService = scope.ServiceProvider.GetRequiredService<IProjectDocumentService>();
        var deletion = () => documentService.DeleteAsync(fixture.ProjectId, fileId, fixture.OwnerId, true);
        await deletion.Should().ThrowAsync<ProjectDocumentValidationException>();
        await LoginAsync("SUPER_ADMIN");
        var impact = await Client.GetStringAsync($"/api/vendors/{fixture.VendorId}/deletion-impact");
        impact.Should().Contain("vendor.rfqs").And.Contain("Block");
        (await WithDbAsync(db => db.ProjectDocuments.SingleAsync(x => x.Id == fileId))).DeletedAt.Should().BeNull();
    }

    [Fact]
    public async Task Overdue_NotificationsAreOncePerRfq_AndClosedProjectsRejectWrites()
    {
        var fixture = await SeedAsync();
        await LoginAsync("PROCUREMENT");
        var detail = await TransitionAsync(await CreateAsync(fixture), "issue");
        await WithDbAsync(async db => { (await db.Rfqs.FindAsync(detail.Header.Id))!.DueAt = DateTime.UtcNow.AddMinutes(-1); await db.SaveChangesAsync(); });
        for (var run = 0; run < 2; run++)
        {
            using var scope = Factory.Services.CreateScope();
            await scope.ServiceProvider.GetRequiredService<RfqService>().NotifyOverdueAsync(default);
        }
        (await WithDbAsync(db => db.Notifications.CountAsync(x => x.RefEntityType == "Rfq" && x.RefEntityId == detail.Header.Id &&
            x.TemplateCode == "procurement.rfq.overdue"))).Should().Be(2);
        var list = await Client.GetFromJsonAsync<RfqListResponse>(Base(fixture.ProjectId) + "?overdue=true", JsonOptions);
        list!.Items.Single().Overdue.Should().BeTrue();
        detail = await ReadAsync(detail);
        (await SendAsync(fixture.ProjectId, $"/{detail.Header.Id}/bids", Bid(detail, fixture.VendorId, 1, 2))).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        await WithDbAsync(async db => { (await db.OperationalProjects.FindAsync(fixture.ProjectId))!.Status = OperationalProjectStatus.Completed; await db.SaveChangesAsync(); });
        (await SendAsync(fixture.ProjectId, "", Draft(fixture))).StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Theory]
    [InlineData("owner-left")]
    [InlineData("owner-inactive")]
    [InlineData("boq-replaced")]
    [InlineData("boq-replaced-other-currency")]
    public async Task Award_RevalidatesDependencies_AndPreservesStateAfterRejection(string change)
    {
        var fixture = await SeedAsync();
        await LoginAsync("PROCUREMENT");
        var detail = await SubmitAsync(await TransitionAsync(await CreateAsync(fixture), "issue"), fixture.VendorId, 10, 20);
        detail = await TransitionAsync(detail, "evaluate");
        detail = await DetailAsync(await SendAsync(fixture.ProjectId, $"/{detail.Header.Id}/bids/evaluate",
            new RfqBidEvaluationRequest
            {
                BidId = detail.Bids.Single().Id,
                CommercialScore = 80m,
                Note = "Commercial evidence reviewed before award.",
                RowVersion = detail.Header.RowVersion
            }));
        var materialRequestLineIds = await CreateApprovedMaterialRequestLinesAsync(fixture);
        var award = BatchAward(detail, detail.Bids.Single().Id, materialRequestLineIds,
            "Selected after evaluation");
        await AddFewQuotesEvidenceAsync(fixture, award);
        var (pending, finalRole) = await SubmitForApprovalAsync(detail, award);
        await LoginAsync("DEPT_HEAD:PROCUREMENT");
        var checkedSelection = await DetailAsync(await DecideSelectionAsync(pending, RfqSelectionDecision.Check));
        await WithDbAsync(async db =>
        {
            if (change == "owner-left")
                (await db.OperationalProjectMembers.SingleAsync(x => x.OperationalProjectId == fixture.ProjectId && x.UserId == fixture.OwnerId)).EndedAt = DateTime.UtcNow;
            if (change == "owner-inactive") (await db.Users.FindAsync(fixture.OwnerId))!.IsActive = false;
            if (change.StartsWith("boq-replaced", StringComparison.Ordinal)) db.ProjectBoqRevisions.Add(new ProjectBoqRevision
            {
                OperationalProjectId = fixture.ProjectId,
                Currency = change == "boq-replaced-other-currency" ? "USD" : "VND",
                Status = ProjectBoqRevisionStatus.Approved,
                RevisionNumber = 2,
                ApprovedAt = DateTime.UtcNow.AddMinutes(1),
                PreparedByUserId = fixture.PmId,
                Lines = [new() { ItemCode = "REVISED", Description = "Revised scope", Unit = "m3", ApprovedQuantity = 1, BudgetUnitPrice = 5 }],
            });
            await db.SaveChangesAsync();
        });
        try
        {
            await LoginAsync(finalRole);
            (await DecideSelectionAsync(checkedSelection, RfqSelectionDecision.Approve))
                .StatusCode.Should().Be(HttpStatusCode.BadRequest);
            var unchanged = await ReadAsync(detail);
            unchanged.Header.RowVersion.Should().Be(checkedSelection.Header.RowVersion);
            unchanged.ContractId.Should().BeNull();
            unchanged.AwardSnapshotJson.Should().BeNull();
            unchanged.Selection!.AdvanceBlockedCode.Should().Be(change.StartsWith("boq-replaced", StringComparison.Ordinal)
                ? "RFQ_SELECTION_BOQ_CHANGED" : "RFQ_SELECTION_OWNER_INELIGIBLE");
            (await WithDbAsync(db => db.Contracts.CountAsync(x => x.OperationalProjectId == fixture.ProjectId))).Should().Be(0);
        }
        finally
        {
            if (change == "owner-inactive") await WithDbAsync(async db => { (await db.Users.FindAsync(fixture.OwnerId))!.IsActive = true; await db.SaveChangesAsync(); });
        }
    }

    [Fact]
    public async Task VendorPortal_TokenScopesReadAndCreatesBidInRfqCurrency()
    {
        var fixture = await SeedAsync();
        var fileId = await AddDocumentAsync(fixture.ProjectId);
        var wrongFileId = await AddDocumentAsync(fixture.ProjectId);
        await LoginAsync("PROCUREMENT");
        var detail = await CreateAsync(fixture);
        detail = await DetailAsync(await SendAsync(fixture.ProjectId, $"/{detail.Header.Id}/documents",
            new RfqAttachDocumentRequest { DocumentId = fileId, RowVersion = detail.Header.RowVersion }));
        detail = await TransitionAsync(detail, "issue");
        const string token = "rfq-portal-test-token";
        await WithDbAsync(async db =>
        {
            var invitation = await db.RfqInvitations.SingleAsync(x =>
                x.RfqId == detail.Header.Id && x.VendorId == fixture.OtherVendorId);
            invitation.PortalTokenHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
            invitation.PortalTokenExpiresAt = DateTime.UtcNow.AddDays(2);
            await db.SaveChangesAsync();
        });

        Client.DefaultRequestHeaders.Authorization = null;
        using var portalRequest = new HttpRequestMessage(HttpMethod.Get, "/api/vendor-rfqs");
        portalRequest.Headers.Add("X-RFQ-Portal-Token", token);
        var portalResponse = await Client.SendAsync(portalRequest);
        portalResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var portalJson = await portalResponse.Content.ReadAsStringAsync();
        portalJson.Should().Contain(detail.Header.Code)
            .And.Contain("supplier-quotation.pdf")
            .And.NotContain("budgetUnitPrice")
            .And.NotContain("customerName")
            .And.NotContain("bids");
        using var wrongDownload = new HttpRequestMessage(HttpMethod.Get,
            $"/api/vendor-rfqs/documents/{wrongFileId}/download");
        wrongDownload.Headers.Add("X-RFQ-Portal-Token", token);
        (await Client.SendAsync(wrongDownload)).StatusCode.Should().Be(HttpStatusCode.NotFound);

        var portalKey = Guid.NewGuid().ToString();
        using var submit = new HttpRequestMessage(HttpMethod.Post, "/api/vendor-rfqs/bids")
        {
            Content = JsonContent.Create(new VendorPortalBidRequest
            {
                LeadTimeDays = 5,
                PaymentTerms = "Net 30 after delivery",
                ValidUntil = detail.Header.DueAt.AddDays(2),
                Currency = "USD",
                ExchangeRateToVnd = 25_000m,
                FreightAmount = 10m,
                DiscountPercent = 5m,
                VatPercent = 10m,
                Lines = detail.Lines.Select(x => new RfqBidLineRequest { RfqLineId = x.Id, UnitPrice = 2m }).ToList(),
            })
        };
        submit.Headers.Add("X-RFQ-Portal-Token", token);
        submit.Headers.Add("Idempotency-Key", portalKey);
        var submitted = await Client.SendAsync(submit);
        submitted.StatusCode.Should().Be(HttpStatusCode.OK, await submitted.Content.ReadAsStringAsync());
        var stored = await WithDbAsync(db => db.RfqBids.AsNoTracking().SingleAsync(x =>
            x.RfqId == detail.Header.Id && x.VendorId == fixture.OtherVendorId));
        stored.SubmittedViaPortal.Should().BeTrue();
        // The bid quotes in the RFQ's own currency; the request's currency and
        // exchange rate are ignored so every bid in the RFQ is comparable.
        stored.Currency.Should().Be("VND");
        stored.ExchangeRateToVnd.Should().Be(1m);
        stored.TotalOriginal.Should().BeGreaterThan(stored.Subtotal);
        stored.Total.Should().Be(stored.TotalOriginal);
        (await WithDbAsync(db => db.Set<RfqEvent>().AsNoTracking().CountAsync(x =>
            x.RfqId == detail.Header.Id && x.Action == "portal-bid-submitted"))).Should().Be(1);
        (await WithDbAsync(db => db.Set<RfqEvent>().AsNoTracking().CountAsync(x =>
            x.RfqId == detail.Header.Id && x.Action == "bid-submitted"))).Should().Be(0);
        await LoginAsync("PROCUREMENT");
        var internalDetail = await ReadAsync(detail);
        var portalBid = internalDetail.Bids.Single(x => x.VendorId == fixture.OtherVendorId);
        portalBid.SubmittedViaPortal.Should().BeTrue();
        portalBid.SubmittedBy.Should().Contain("Alternative supplier").And.Contain("vendor portal");
        internalDetail.Events.Single(x => x.Action == "portal-bid-submitted").Actor
            .Should().StartWith("Alternative supplier").And.EndWith("(vendor portal)");
        Client.DefaultRequestHeaders.Authorization = null;

        const string otherToken = "other-rfq-portal-token";
        await WithDbAsync(async db =>
        {
            var invitation = await db.RfqInvitations.SingleAsync(x =>
                x.RfqId == detail.Header.Id && x.VendorId == fixture.VendorId);
            invitation.PortalTokenHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(otherToken)));
            invitation.PortalTokenExpiresAt = DateTime.UtcNow.AddDays(2);
            await db.SaveChangesAsync();
        });
        using var crossTokenReplay = new HttpRequestMessage(HttpMethod.Post, "/api/vendor-rfqs/bids")
        {
            Content = JsonContent.Create(new VendorPortalBidRequest
            {
                LeadTimeDays = 5,
                PaymentTerms = "Net 30 after delivery",
                ValidUntil = detail.Header.DueAt.AddDays(2),
                Currency = "USD",
                ExchangeRateToVnd = 25_000m,
                FreightAmount = 10m,
                DiscountPercent = 5m,
                VatPercent = 10m,
                Lines = detail.Lines.Select(x => new RfqBidLineRequest { RfqLineId = x.Id, UnitPrice = 2m }).ToList(),
            })
        };
        crossTokenReplay.Headers.Add("X-RFQ-Portal-Token", otherToken);
        crossTokenReplay.Headers.Add("Idempotency-Key", portalKey);
        (await Client.SendAsync(crossTokenReplay)).StatusCode.Should().Be(HttpStatusCode.Conflict);

        using var invalidRequest = new HttpRequestMessage(HttpMethod.Get, "/api/vendor-rfqs");
        invalidRequest.Headers.Add("X-RFQ-Portal-Token", "invalid-token");
        (await Client.SendAsync(invalidRequest)).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task BatchAward_SplitsLinesCreatesContractsAndBlocksMaterialRequestOverAllocation()
    {
        var fixture = await SeedAsync();
        var materialRequestLineIds = await WithDbAsync(async db =>
        {
            var request = new MaterialRequest
            {
                OperationalProjectId = fixture.ProjectId,
                Code = UniqueSlug("MR-RFQ-AWARD"),
                Status = MaterialRequestStatus.Approved,
                SiteRequesterUserId = fixture.PmId,
                ResponsibleSiteUserId = fixture.PmId,
                AssignedProcurementUserId = fixture.OwnerId,
                RequiredAt = DateTime.UtcNow.AddDays(5),
                ApprovedAt = DateTime.UtcNow,
                Lines =
                [
                    new() { ProjectBoqLineId = fixture.LineIds[0], RequestedQuantity = 1.25m },
                    new() { ProjectBoqLineId = fixture.LineIds[1], RequestedQuantity = 2m },
                ],
            };
            db.MaterialRequests.Add(request);
            await db.SaveChangesAsync();
            return request.Lines.Select(x => x.Id).ToArray();
        });

        await LoginAsync("PROCUREMENT");
        var detail = await TransitionAsync(await CreateAsync(fixture), "issue");
        detail = await SubmitAsync(detail, fixture.VendorId, 10m, 20m);
        detail = await SubmitAsync(detail, fixture.OtherVendorId, 8m, null);
        detail = await TransitionAsync(detail, "evaluate");
        var unevaluatedAward = new RfqBatchAwardRequest
        {
            Reason = "Must not award before commercial evaluation.",
            RowVersion = detail.Header.RowVersion,
            Lines =
            [
                new()
                {
                    BidId = detail.Bids.Single(x => x.VendorId == fixture.VendorId).Id,
                    RfqLineId = detail.Lines[0].Id,
                    Quantity = 1.25m,
                    ContractType = ContractType.Supply,
                    MaterialRequestAllocations = [new() { MaterialRequestLineId = materialRequestLineIds[0], Quantity = 1.25m }]
                },
                new()
                {
                    BidId = detail.Bids.Single(x => x.VendorId == fixture.VendorId).Id,
                    RfqLineId = detail.Lines[1].Id,
                    Quantity = 2m,
                    ContractType = ContractType.Supply,
                    MaterialRequestAllocations = [new() { MaterialRequestLineId = materialRequestLineIds[1], Quantity = 2m }]
                },
            ],
        };
        await AddFewQuotesEvidenceAsync(fixture, unevaluatedAward);
        (await SendAsync(fixture.ProjectId, $"/{detail.Header.Id}/award-batch", unevaluatedAward)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await WithDbAsync(db => db.Contracts.CountAsync(x => x.OperationalProjectId == fixture.ProjectId))).Should().Be(0);
        await LoginAsync("PROCUREMENT");
        foreach (var bid in detail.Bids.Where(x => x.IsCurrent))
            detail = await DetailAsync(await SendAsync(fixture.ProjectId, $"/{detail.Header.Id}/bids/evaluate",
                new RfqBidEvaluationRequest
                {
                    BidId = bid.Id,
                    CommercialScore = bid.VendorId == fixture.VendorId ? 90m : 70m,
                    Note = "Commercial terms reviewed by Procurement.",
                    RowVersion = detail.Header.RowVersion
                }));

        var vendorBid = detail.Bids.Single(x => x.VendorId == fixture.VendorId && x.IsCurrent);
        var otherBid = detail.Bids.Single(x => x.VendorId == fixture.OtherVendorId && x.IsCurrent);
        otherBid.IsComplete.Should().BeFalse();
        otherBid.WeightedScore.Should().NotBeNull("a partial quotation must be scoreable for its quoted split-award line");
        var request = new RfqBatchAwardRequest
        {
            Reason = "Split delivery capacity and commercial risk.",
            OverrideReason = "Two suppliers are required to meet the delivery window.",
            RowVersion = detail.Header.RowVersion,
            Lines =
            [
                new()
                {
                    BidId = vendorBid.Id,
                    RfqLineId = detail.Lines[0].Id,
                    Quantity = .5m,
                    ContractType = ContractType.Supply,
                    MaterialRequestAllocations = [new() { MaterialRequestLineId = materialRequestLineIds[0], Quantity = .5m }]
                },
                new()
                {
                    BidId = otherBid.Id,
                    RfqLineId = detail.Lines[0].Id,
                    Quantity = .75m,
                    ContractType = ContractType.Supply,
                    MaterialRequestAllocations = [new() { MaterialRequestLineId = materialRequestLineIds[0], Quantity = .75m }]
                },
                new()
                {
                    BidId = vendorBid.Id,
                    RfqLineId = detail.Lines[1].Id,
                    Quantity = 2m,
                    ContractType = ContractType.Supply,
                    MaterialRequestAllocations = [new() { MaterialRequestLineId = materialRequestLineIds[1], Quantity = 2m }]
                },
            ],
        };

        await AddFewQuotesEvidenceAsync(fixture, request);
        var awarded = await ApproveSelectionAsync(detail, request);
        awarded.Header.Status.Should().Be(RfqStatus.Awarded);
        awarded.Awards.Should().HaveCount(2);
        var awards = awarded.Awards!;
        awards.Select(x => x.ContractId).Should().OnlyHaveUniqueItems();
        awards.SelectMany(x => x.Lines).Sum(x => x.MaterialRequestAllocations.Sum(a => a.Quantity)).Should().Be(3.25m);
        (await WithDbAsync(db => db.Contracts.AsNoTracking().CountAsync(x => x.OperationalProjectId == fixture.ProjectId))).Should().Be(2);
        (await WithDbAsync(db => db.RfqAwardMaterialRequestAllocations.AsNoTracking()
            .Where(x => materialRequestLineIds.Contains(x.MaterialRequestLineId)).SumAsync(x => x.Quantity))).Should().Be(3.25m);

        var secondFixture = await SeedAsync();
        var secondDetail = await LoginCreateIssueBidEvaluateAsync(secondFixture);
        var invalid = new RfqBatchAwardRequest
        {
            Reason = "Invalid over-allocation attempt.",
            RowVersion = secondDetail.Header.RowVersion,
            Lines = secondDetail.Lines.Select((line, index) => new RfqBatchAwardLineRequest
            {
                BidId = secondDetail.Bids.Single().Id,
                RfqLineId = line.Id,
                Quantity = line.Quantity,
                ContractType = ContractType.Supply,
                MaterialRequestAllocations = [new() { MaterialRequestLineId = materialRequestLineIds[Math.Min(index, 1)], Quantity = line.Quantity }],
            }).ToList(),
        };
        await AddFewQuotesEvidenceAsync(secondFixture, invalid);
        await LoginAsync("PROCUREMENT");
        (await SendAsync(secondFixture.ProjectId, $"/{secondDetail.Header.Id}/award-batch", invalid)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await WithDbAsync(db => db.Contracts.CountAsync(x => x.OperationalProjectId == secondFixture.ProjectId))).Should().Be(0);
    }

    /// <summary>M-11: these fixtures invite two suppliers, so an award needs a reason type, an explanation and a document.</summary>
    private async Task AddFewQuotesEvidenceAsync(Fixture fixture, RfqBatchAwardRequest request)
    {
        request.FewQuotesReasonType = RfqFewQuotesReason.ExclusiveSupplier;
        request.FewQuotesExplanation = "Only this supplier holds the certified product line.";
        request.FewQuotesDocumentIds = [await AddDocumentAsync(fixture.ProjectId)];
    }

    private async Task<(RfqDetailResponse Detail, int ThirdVendorId, int WinningBidId)> IssueWithThreeVendorsAsync(Fixture fixture)
    {
        var thirdVendorId = await WithDbAsync(async db =>
        {
            var vendor = new Vendor
            {
                ApprovedAt = DateTime.UtcNow,
                VendorCode = UniqueSlug("NCC"),
                CompanyName = UniqueSlug("Third supplier"),
                VendorType = VendorType.Supplier,
                IsActive = true,
                Phone = "0912345678",
                CreatedByUserId = fixture.OwnerId
            };
            db.Vendors.Add(vendor);
            await db.SaveChangesAsync();
            return vendor.Id;
        });
        await LoginAsync("PROCUREMENT");
        var draft = Draft(fixture);
        draft.VendorIds = [fixture.VendorId, fixture.OtherVendorId, thirdVendorId];
        var detail = await TransitionAsync(await DetailAsync(await SendAsync(fixture.ProjectId, "", draft)), "issue");
        detail = await SubmitAsync(detail, fixture.VendorId, 10m, 20m);
        detail = await SubmitAsync(detail, fixture.OtherVendorId, 11m, 21m);
        detail = await SubmitAsync(detail, thirdVendorId, 12m, 22m);
        detail = await TransitionAsync(detail, "evaluate");
        var winningBidId = detail.Bids.Single(x => x.VendorId == fixture.VendorId).Id;
        detail = await DetailAsync(await SendAsync(fixture.ProjectId, $"/{detail.Header.Id}/bids/evaluate",
            new RfqBidEvaluationRequest { BidId = winningBidId, CommercialScore = 90m, Note = "Commercial terms reviewed.", RowVersion = detail.Header.RowVersion }));
        return (detail, thirdVendorId, winningBidId);
    }

    [Fact]
    public async Task FewQuotes_NeedReasonExplanationAndDocument_AndEvidenceStaysApartFromPackageFiles()
    {
        var fixture = await SeedAsync();
        var otherProject = await SeedAsync();
        var materialRequestLineIds = await CreateApprovedMaterialRequestLinesAsync(fixture);
        await LoginAsync("PROCUREMENT");
        var detail = await TransitionAsync(await CreateAsync(fixture), "issue");
        // One supplier sends three revisions and the other sends none: that is one quoting supplier.
        detail = await SubmitAsync(detail, fixture.VendorId, 10m, 20m);
        detail = await SubmitAsync(detail, fixture.VendorId, 9m, 19m);
        detail = await SubmitAsync(detail, fixture.VendorId, 8m, 18m);
        detail = await TransitionAsync(detail, "evaluate");
        var bidId = detail.Bids.Single(x => x.IsCurrent).Id;
        detail = await DetailAsync(await SendAsync(fixture.ProjectId, $"/{detail.Header.Id}/bids/evaluate",
            new RfqBidEvaluationRequest { BidId = bidId, CommercialScore = 90m, Note = "Commercial terms reviewed.", RowVersion = detail.Header.RowVersion }));
        var path = $"/{detail.Header.Id}/award-batch";
        var documentId = await AddDocumentAsync(fixture.ProjectId);
        var foreignDocumentId = await AddDocumentAsync(otherProject.ProjectId);

        RfqBatchAwardRequest Award(Action<RfqBatchAwardRequest>? change = null)
        {
            var request = BatchAward(detail, bidId, materialRequestLineIds, "Only certified supplier");
            request.FewQuotesReasonType = RfqFewQuotesReason.ExclusiveSupplier;
            request.FewQuotesExplanation = "Capability profile and certificate attached.";
            request.FewQuotesDocumentIds = [documentId];
            change?.Invoke(request);
            return request;
        }

        var missingEverything = await SendAsync(fixture.ProjectId, path, Award(r =>
        {
            r.FewQuotesReasonType = null;
            r.FewQuotesExplanation = null;
            r.FewQuotesDocumentIds = null;
        }));
        missingEverything.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var error = JsonDocument.Parse(await missingEverything.Content.ReadAsStringAsync()).RootElement;
        error.GetProperty("code").GetString().Should().Be("RFQ_FEW_QUOTES_JUSTIFICATION_REQUIRED");
        error.GetProperty("params").GetProperty("count").GetInt32().Should().Be(1);
        error.GetProperty("params").GetProperty("required").GetInt32().Should().Be(3);
        foreach (var incomplete in new Action<RfqBatchAwardRequest>[]
        {
            r => r.FewQuotesReasonType = null,
            r => r.FewQuotesExplanation = "  ab  ",
            r => r.FewQuotesDocumentIds = [],
        })
        {
            var rejected = await SendAsync(fixture.ProjectId, path, Award(incomplete));
            rejected.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            JsonDocument.Parse(await rejected.Content.ReadAsStringAsync()).RootElement.GetProperty("code").GetString()
                .Should().Be("RFQ_FEW_QUOTES_JUSTIFICATION_REQUIRED");
        }
        var deletedDocumentId = await AddDocumentAsync(fixture.ProjectId);
        await WithDbAsync(async db =>
        {
            (await db.ProjectDocuments.FindAsync(deletedDocumentId))!.DeletedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
        });
        foreach (var unusable in new[] { foreignDocumentId, deletedDocumentId })
        {
            var invalid = await SendAsync(fixture.ProjectId, path, Award(r => r.FewQuotesDocumentIds = [unusable]));
            invalid.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            JsonDocument.Parse(await invalid.Content.ReadAsStringAsync()).RootElement.GetProperty("code").GetString()
                .Should().Be("RFQ_DOCUMENTS_INVALID");
        }
        var unchanged = await ReadAsync(detail);
        unchanged.Header.RowVersion.Should().Be(detail.Header.RowVersion);
        unchanged.FewQuotesReasonType.Should().BeNull();
        (await WithDbAsync(db => db.Contracts.CountAsync(x => x.OperationalProjectId == fixture.ProjectId))).Should().Be(0);

        var awarded = await ApproveSelectionAsync(detail, Award());
        awarded.Header.Status.Should().Be(RfqStatus.Awarded);
        awarded.FewQuotesReasonType.Should().Be(RfqFewQuotesReason.ExclusiveSupplier);
        awarded.FewQuotesExplanation.Should().Be("Capability profile and certificate attached.");
        awarded.AwardEvidence.Should().ContainSingle(x => x.Id == documentId);
        awarded.Documents.Should().NotContain(x => x.Id == documentId);
        awarded.AwardReason.Should().Be("Only certified supplier");
        awarded.Events.Select(x => x.Action).Should().Contain(["batch-awarded", "few-quotes-exclusive-supplier"]);
        var fewQuotes = JsonDocument.Parse(awarded.AwardSnapshotJson!).RootElement.GetProperty("fewQuotes");
        fewQuotes.GetProperty("count").GetInt32().Should().Be(1);
        fewQuotes.GetProperty("required").GetInt32().Should().Be(3);
    }

    [Fact]
    public async Task ThreeQuotingSuppliers_AwardAsBefore_AndIgnoreAnyReasonSent()
    {
        var fixture = await SeedAsync();
        var materialRequestLineIds = await CreateApprovedMaterialRequestLinesAsync(fixture);
        var (detail, _, winningBidId) = await IssueWithThreeVendorsAsync(fixture);
        var award = BatchAward(detail, winningBidId, materialRequestLineIds, "Lowest evaluated price");
        var documentId = await AddDocumentAsync(fixture.ProjectId);
        award.FewQuotesReasonType = RfqFewQuotesReason.Other;
        award.FewQuotesExplanation = "Sent although three suppliers quoted.";
        award.FewQuotesDocumentIds = [documentId];
        var awarded = await ApproveSelectionAsync(detail, award);
        awarded.Header.Status.Should().Be(RfqStatus.Awarded);
        awarded.FewQuotesReasonType.Should().BeNull();
        awarded.AwardEvidence.Should().BeEmpty();
        awarded.Events.Should().NotContain(x => x.Action.StartsWith("few-quotes"));
        (await WithDbAsync(db => db.ProjectDocuments.AsNoTracking().SingleAsync(x => x.Id == documentId))).SourceEntityType.Should().BeNull();
    }

    [Fact]
    public async Task Quotation_CountsThroughItsWrittenDayInTheCompanyZone()
    {
        var fixture = await SeedAsync();
        await LoginAsync("PROCUREMENT");
        var detail = await TransitionAsync(await CreateAsync(fixture), "issue");
        detail = await SubmitAsync(detail, fixture.VendorId, 1m, 2m);
        detail = await SubmitAsync(detail, fixture.OtherVendorId, 1m, 2m);
        var lastDayId = detail.Bids.Single(x => x.VendorId == fixture.VendorId).Id;
        var expiredId = detail.Bids.Single(x => x.VendorId == fixture.OtherVendorId).Id;
        // In UTC-12 the company day began in the past, so comparing instants would call the quote expired.
        var previousZone = await SetCompanyZoneAsync("Etc/GMT+12");
        try
        {
            var zone = await WithDbAsync(db => DisplaySettings.ZoneAsync(db, CancellationToken.None));
            var today = DateTime.SpecifyKind(DisplaySettings.TodayIn(zone), DateTimeKind.Utc);
            await WithDbAsync(async db =>
            {
                (await db.RfqBids.FindAsync(lastDayId))!.ValidUntil = today;
                (await db.RfqBids.FindAsync(expiredId))!.ValidUntil = today.AddDays(-1);
                await db.SaveChangesAsync();
            });

            var read = await ReadAsync(detail);

            read.Bids.Single(x => x.Id == lastDayId).IsEligible.Should().BeTrue();
            read.Bids.Single(x => x.Id == expiredId).IsEligible.Should().BeFalse();
            read.QuotedVendorCount.Should().Be(1);
        }
        finally
        {
            await SetCompanyZoneAsync(previousZone);
        }
    }

    private Task<string> SetCompanyZoneAsync(string zoneId) => WithDbAsync(async db =>
    {
        var settings = await db.SiteSettings.FirstOrDefaultAsync();
        if (settings is null) db.SiteSettings.Add(settings = new SiteSettings());
        var previous = settings.DisplayTimeZoneId;
        settings.DisplayTimeZoneId = zoneId;
        await db.SaveChangesAsync();
        return previous;
    });

    [Fact]
    public async Task ExpiredQuotation_DoesNotCountTowardTheThreeSuppliers()
    {
        var fixture = await SeedAsync();
        var materialRequestLineIds = await CreateApprovedMaterialRequestLinesAsync(fixture);
        var (detail, thirdVendorId, winningBidId) = await IssueWithThreeVendorsAsync(fixture);
        var expiredBidId = detail.Bids.Single(x => x.VendorId == thirdVendorId).Id;
        await WithDbAsync(async db => { (await db.RfqBids.FindAsync(expiredBidId))!.ValidUntil = DateTime.UtcNow.AddDays(-2); await db.SaveChangesAsync(); });
        await LoginAsync("PROCUREMENT");
        var rejected = await SendAsync(fixture.ProjectId, $"/{detail.Header.Id}/award-batch", BatchAward(detail, winningBidId, materialRequestLineIds, "Lowest evaluated price"));
        rejected.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var error = JsonDocument.Parse(await rejected.Content.ReadAsStringAsync()).RootElement;
        error.GetProperty("code").GetString().Should().Be("RFQ_FEW_QUOTES_JUSTIFICATION_REQUIRED");
        error.GetProperty("params").GetProperty("count").GetInt32().Should().Be(2);
    }

    [Theory]
    [InlineData("withdrawn")]
    [InlineData("inactive-supplier")]
    [InlineData("unapproved-supplier")]
    public async Task WithdrawnQuotationOrInactiveSupplier_DoesNotCountTowardTheThreeSuppliers(string change)
    {
        var fixture = await SeedAsync();
        var materialRequestLineIds = await CreateApprovedMaterialRequestLinesAsync(fixture);
        var (detail, thirdVendorId, winningBidId) = await IssueWithThreeVendorsAsync(fixture);
        var thirdBidId = detail.Bids.Single(x => x.VendorId == thirdVendorId).Id;
        await WithDbAsync(async db =>
        {
            if (change == "withdrawn") (await db.RfqBids.FindAsync(thirdBidId))!.WithdrawnAt = DateTime.UtcNow;
            else if (change == "inactive-supplier") (await db.Vendors.FindAsync(thirdVendorId))!.IsActive = false;
            else (await db.Vendors.FindAsync(thirdVendorId))!.ApprovedAt = null;
            await db.SaveChangesAsync();
        });
        await LoginAsync("PROCUREMENT");
        var rejected = await SendAsync(fixture.ProjectId, $"/{detail.Header.Id}/award-batch",
            BatchAward(detail, winningBidId, materialRequestLineIds, "Lowest evaluated price"));
        rejected.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var error = JsonDocument.Parse(await rejected.Content.ReadAsStringAsync()).RootElement;
        error.GetProperty("code").GetString().Should().Be("RFQ_FEW_QUOTES_JUSTIFICATION_REQUIRED");
        error.GetProperty("params").GetProperty("count").GetInt32().Should().Be(2);
    }

    [Fact]
    public async Task ARevokedSupplier_CannotWin_AndItsPortalLinkAnswersLikeADeadOne()
    {
        var fixture = await SeedAsync();
        var materialRequestLineIds = await CreateApprovedMaterialRequestLinesAsync(fixture);
        var (detail, _, winningBidId) = await IssueWithThreeVendorsAsync(fixture);
        var winnerId = detail.Bids.Single(x => x.Id == winningBidId).VendorId;
        const string token = "rfq-portal-revoked-token";
        await WithDbAsync(async db =>
        {
            var invitation = await db.RfqInvitations.SingleAsync(x => x.RfqId == detail.Header.Id && x.VendorId == winnerId);
            invitation.PortalTokenHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
            invitation.PortalTokenExpiresAt = DateTime.UtcNow.AddDays(2);
            (await db.Vendors.FindAsync(winnerId))!.ApprovedAt = null;
            await db.SaveChangesAsync();
        });

        using var portal = new HttpRequestMessage(HttpMethod.Get, "/api/vendor-rfqs");
        portal.Headers.Add("X-RFQ-Portal-Token", token);
        var dead = await Client.SendAsync(portal);
        dead.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await dead.Content.ReadAsStringAsync()).Should().NotContain("APPROVED");

        await LoginAsync("PROCUREMENT");
        var refused = await SendAsync(fixture.ProjectId, $"/{detail.Header.Id}/award-batch",
            BatchAward(detail, winningBidId, materialRequestLineIds, "Lowest evaluated price"));
        refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await refused.Content.ReadAsStringAsync()).Should().Contain("RFQ_VENDOR_NOT_APPROVED");
    }

    [Fact]
    public async Task FewQuotesReason_AndOverrideReason_AreRecordedSeparately()
    {
        var fixture = await SeedAsync();
        var materialRequestLineIds = await CreateApprovedMaterialRequestLinesAsync(fixture);
        var (detail, thirdVendorId, _) = await IssueWithThreeVendorsAsync(fixture);
        var thirdBidId = detail.Bids.Single(x => x.VendorId == thirdVendorId).Id;
        await WithDbAsync(async db => { (await db.RfqBids.FindAsync(thirdBidId))!.WithdrawnAt = DateTime.UtcNow; await db.SaveChangesAsync(); });
        var lowerScoreBidId = detail.Bids.Single(x => x.VendorId == fixture.OtherVendorId).Id;
        detail = await DetailAsync(await SendAsync(fixture.ProjectId, $"/{detail.Header.Id}/bids/evaluate",
            new RfqBidEvaluationRequest { BidId = lowerScoreBidId, CommercialScore = 40m, Note = "Lower commercial score.", RowVersion = (await ReadAsync(detail)).Header.RowVersion }));
        var award = BatchAward(detail, lowerScoreBidId, materialRequestLineIds, "Delivery date");
        award.OverrideReason = "Faster delivery outweighs the score.";
        award.FewQuotesReasonType = RfqFewQuotesReason.Other;
        award.FewQuotesExplanation = "Two suppliers could deliver in time.";
        award.FewQuotesDocumentIds = [await AddDocumentAsync(fixture.ProjectId)];
        var awarded = await ApproveSelectionAsync(detail, award);
        awarded.Header.Status.Should().Be(RfqStatus.Awarded);
        awarded.FewQuotesReasonType.Should().Be(RfqFewQuotesReason.Other);
        awarded.Events.Should().Contain(x => x.Action == "batch-awarded" && x.Reason!.Contains("Faster delivery outweighs the score."));
        awarded.Events.Should().Contain(x => x.Action == "few-quotes-other" && x.Reason == "Two suppliers could deliver in time.");
    }

    [Fact]
    public async Task AwardEvidence_IsNeverListedOrDownloadableOnTheSupplierPortal()
    {
        var fixture = await SeedAsync();
        var packageFileId = await AddDocumentAsync(fixture.ProjectId);
        var evidenceId = await AddDocumentAsync(fixture.ProjectId);
        await LoginAsync("PROCUREMENT");
        var draft = await CreateAsync(fixture);
        var detail = await DetailAsync(await SendAsync(fixture.ProjectId, $"/{draft.Header.Id}/documents",
            new RfqAttachDocumentRequest { DocumentId = packageFileId, RowVersion = draft.Header.RowVersion }));
        detail = await TransitionAsync(detail, "issue");
        const string token = "rfq-portal-evidence-token";
        await WithDbAsync(async db =>
        {
            var invitation = await db.RfqInvitations.SingleAsync(x => x.RfqId == detail.Header.Id && x.VendorId == fixture.OtherVendorId);
            invitation.PortalTokenHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
            invitation.PortalTokenExpiresAt = DateTime.UtcNow.AddDays(2);
            var evidence = await db.ProjectDocuments.FindAsync(evidenceId);
            evidence!.OriginalFileName = "capability-certificate.pdf";
            evidence.SourceEntityType = "Rfq";
            evidence.SourceRecordId = detail.Header.Id;
            evidence.SourceSlot = RfqService.AwardEvidenceSlot;
            db.RfqDocuments.Add(new RfqDocument { RfqId = detail.Header.Id, ProjectDocumentId = evidenceId });
            await db.SaveChangesAsync();
        });
        Client.DefaultRequestHeaders.Authorization = null;
        using var list = new HttpRequestMessage(HttpMethod.Get, "/api/vendor-rfqs");
        list.Headers.Add("X-RFQ-Portal-Token", token);
        var listed = await (await Client.SendAsync(list)).Content.ReadAsStringAsync();
        listed.Should().Contain("supplier-quotation.pdf").And.NotContain("capability-certificate.pdf");
        using var download = new HttpRequestMessage(HttpMethod.Get, $"/api/vendor-rfqs/documents/{evidenceId}/download");
        download.Headers.Add("X-RFQ-Portal-Token", token);
        (await Client.SendAsync(download)).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    private const string MinimumQuotesUrl = "/api/site-settings/rfq-minimum-quotes";

    private async Task<HttpResponseMessage> PutMinimumQuotesAsync(int count)
    {
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsAdminAsync);
        return await Client.PutAsJsonAsync(MinimumQuotesUrl, new { days = count });
    }

    private static async Task<JsonElement> RefusalAsync(HttpResponseMessage response)
    {
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
    }

    [Fact]
    public async Task MinimumQuotes_IsSetByAdminWithinItsRange()
    {
        await LoginAsync("PROCUREMENT");
        (await Client.PutAsJsonAsync(MinimumQuotesUrl, new { days = 2 })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        foreach (var outside in new[] { 0, 21 })
            (await RefusalAsync(await PutMinimumQuotesAsync(outside))).GetProperty("code").GetString().Should().Be("RFQ_MIN_QUOTES_INVALID");
        var stored = await Client.GetFromJsonAsync<JsonElement>(MinimumQuotesUrl);
        stored.GetProperty("days").GetInt32().Should().Be(3);
        stored.GetProperty("min").GetInt32().Should().Be(1);
        stored.GetProperty("max").GetInt32().Should().Be(20);
    }

    [Fact]
    public async Task MinimumQuotes_IsLockedOnTheProposal_AndAllowsTheInvitedEnoughReason()
    {
        var fixture = await SeedAsync();
        var materialRequestLineIds = await CreateApprovedMaterialRequestLinesAsync(fixture);
        var (detail, thirdVendorId, winningBidId) = await IssueWithThreeVendorsAsync(fixture);
        var thirdBidId = detail.Bids.Single(x => x.VendorId == thirdVendorId).Id;
        await WithDbAsync(async db => { (await db.RfqBids.FindAsync(thirdBidId))!.WithdrawnAt = DateTime.UtcNow; await db.SaveChangesAsync(); });
        detail = await ReadAsync(detail);
        var award = BatchAward(detail, winningBidId, materialRequestLineIds, "Best price");
        award.FewQuotesReasonType = RfqFewQuotesReason.InsufficientResponses;
        award.FewQuotesExplanation = "Three suppliers were invited and two quoted.";
        award.FewQuotesDocumentIds = [await AddDocumentAsync(fixture.ProjectId)];
        var (pending, finalRole) = await SubmitForApprovalAsync(detail, award);
        try
        {
            (await PutMinimumQuotesAsync(5)).StatusCode.Should().Be(HttpStatusCode.OK);
            await LoginAsync("PROCUREMENT");
            (await ReadAsync(pending)).MinimumQuotedVendors.Should().Be(3);
            // A proposal submitted before the setting existed carries no number and keeps 3.
            await WithDbAsync(async db =>
            {
                var rfq = await db.Rfqs.SingleAsync(x => x.Id == detail.Header.Id);
                rfq.AwardSnapshotJson = rfq.AwardSnapshotJson!.Replace("\"minimumQuotedVendors\":3", "\"minimumQuotedVendors\":null");
                await db.SaveChangesAsync();
            });
            pending = await ReadAsync(pending);
            pending.MinimumQuotedVendors.Should().Be(3);

            await LoginAsync("DEPT_HEAD:PROCUREMENT");
            var checkedSelection = await DetailAsync(await DecideSelectionAsync(pending, RfqSelectionDecision.Check));
            await LoginAsync(finalRole);
            var awarded = await DetailAsync(await DecideSelectionAsync(checkedSelection, RfqSelectionDecision.Approve));

            awarded.FewQuotesReasonType.Should().Be(RfqFewQuotesReason.InsufficientResponses);
            awarded.Events.Should().Contain(x => x.Action == "few-quotes-insufficient-responses");
            var snapshot = await WithDbAsync(db => db.Rfqs.Where(x => x.Id == detail.Header.Id).Select(x => x.AwardSnapshotJson).SingleAsync());
            JsonDocument.Parse(snapshot!).RootElement.GetProperty("fewQuotes").GetProperty("required").GetInt32().Should().Be(3);
        }
        finally
        {
            await PutMinimumQuotesAsync(3);
        }
    }

    [Fact]
    public async Task QuotesAreRecounted_AtCheck_AndAResubmissionUsesTheCurrentMinimum()
    {
        var fixture = await SeedAsync();
        var materialRequestLineIds = await CreateApprovedMaterialRequestLinesAsync(fixture);
        var (detail, thirdVendorId, winningBidId) = await IssueWithThreeVendorsAsync(fixture);
        var (pending, _) = await SubmitForApprovalAsync(detail, BatchAward(detail, winningBidId, materialRequestLineIds, "Best price"));
        var thirdBidId = detail.Bids.Single(x => x.VendorId == thirdVendorId).Id;
        await WithDbAsync(async db => { (await db.RfqBids.FindAsync(thirdBidId))!.WithdrawnAt = DateTime.UtcNow; await db.SaveChangesAsync(); });

        await LoginAsync("DEPT_HEAD:PROCUREMENT");
        var recount = await RefusalAsync(await DecideSelectionAsync(await ReadAsync(pending), RfqSelectionDecision.Check));
        recount.GetProperty("code").GetString().Should().Be("RFQ_FEW_QUOTES_JUSTIFICATION_REQUIRED");
        recount.GetProperty("params").GetProperty("required").GetInt32().Should().Be(3);
        var returned = await DetailAsync(await DecideSelectionAsync(await ReadAsync(pending), RfqSelectionDecision.Return, "A quotation was withdrawn."));
        try
        {
            (await PutMinimumQuotesAsync(5)).StatusCode.Should().Be(HttpStatusCode.OK);
            await LoginAsync("PROCUREMENT");
            var again = BatchAward(await ReadAsync(returned), winningBidId, materialRequestLineIds, "Best price");
            var refusal = await RefusalAsync(await SendAsync(fixture.ProjectId, $"/{detail.Header.Id}/award-batch", again));
            refusal.GetProperty("params").GetProperty("required").GetInt32().Should().Be(5);

            (await PutMinimumQuotesAsync(2)).StatusCode.Should().Be(HttpStatusCode.OK);
            await LoginAsync("PROCUREMENT");
            var (resubmitted, _) = await SubmitForApprovalAsync(await ReadAsync(returned),
                BatchAward(await ReadAsync(returned), winningBidId, materialRequestLineIds, "Best price"));
            resubmitted.MinimumQuotedVendors.Should().Be(2);
        }
        finally
        {
            await PutMinimumQuotesAsync(3);
        }
    }

    [Fact]
    public async Task InvitedEnoughReason_IsRefused_WhenFewerWereInvitedThanRequired()
    {
        var fixture = await SeedAsync();
        var materialRequestLineIds = await CreateApprovedMaterialRequestLinesAsync(fixture);
        var detail = await LoginCreateIssueBidEvaluateAsync(fixture);
        var bidId = detail.Bids.Single(x => x.IsCurrent).Id;
        detail = await DetailAsync(await SendAsync(fixture.ProjectId, $"/{detail.Header.Id}/bids/evaluate",
            new RfqBidEvaluationRequest { BidId = bidId, CommercialScore = 90m, Note = "Commercial terms reviewed.", RowVersion = detail.Header.RowVersion }));
        var award = BatchAward(detail, bidId, materialRequestLineIds, "Only quotation received");
        await AddFewQuotesEvidenceAsync(fixture, award);
        award.FewQuotesReasonType = RfqFewQuotesReason.InsufficientResponses;

        var refusal = await RefusalAsync(await SendAsync(fixture.ProjectId, $"/{detail.Header.Id}/award-batch", award));

        refusal.GetProperty("code").GetString().Should().Be("RFQ_FEW_QUOTES_REASON_NOT_ALLOWED");
        refusal.GetProperty("params").GetProperty("count").GetInt32().Should().Be(2);
        refusal.GetProperty("params").GetProperty("required").GetInt32().Should().Be(3);
    }

    [Fact]
    public async Task Issue_IsRefused_WhileALineHasNoUnit()
    {
        var fixture = await SeedAsync();
        var description = await WithDbAsync(async db =>
        {
            var line = await db.ProjectBoqLines.SingleAsync(x => x.Id == fixture.LineIds[0]);
            line.Unit = string.Empty;
            await db.SaveChangesAsync();
            return line.Description;
        });
        await LoginAsync("PROCUREMENT");
        var detail = await CreateAsync(fixture);

        var refusal = await RefusalAsync(await SendAsync(fixture.ProjectId, $"/{detail.Header.Id}/issue",
            new ProcurementTransitionRequest { RowVersion = detail.Header.RowVersion }));

        refusal.GetProperty("code").GetString().Should().Be("BOQ_LINE_UNIT_MISSING");
        refusal.GetProperty("params").GetProperty("line").GetString().Should().Be(description);
        (await ReadAsync(detail)).Header.Status.Should().Be(RfqStatus.Draft);
        (await WithDbAsync(db => db.RfqInvitations.AnyAsync(x => x.RfqId == detail.Header.Id && x.PortalTokenHash != null))).Should().BeFalse();
    }

    private async Task<RfqDetailResponse> LoginCreateIssueBidEvaluateAsync(Fixture fixture)
    {
        await LoginAsync("PROCUREMENT");
        var detail = await TransitionAsync(await CreateAsync(fixture), "issue");
        detail = await SubmitAsync(detail, fixture.VendorId, 10m, 20m);
        return await TransitionAsync(detail, "evaluate");
    }

    private async Task<RfqSelectionPreviewResponse> PreviewSelectionAsync(RfqDetailResponse detail, RfqBatchAwardRequest proposal)
    {
        using var response = await SendAsync(detail.Header.OperationalProjectId, $"/{detail.Header.Id}/selection-preview", proposal);
        var body = await response.Content.ReadAsStringAsync();
        response.IsSuccessStatusCode.Should().BeTrue(body);
        return JsonSerializer.Deserialize<RfqSelectionPreviewResponse>(body, JsonOptions)!;
    }

    private Task<HttpResponseMessage> DecideSelectionAsync(RfqDetailResponse detail,
        RfqSelectionDecision decision, string? note = null, string? key = null) =>
        SendAsync(detail.Header.OperationalProjectId, $"/{detail.Header.Id}/selection-decision",
            new RfqSelectionDecisionRequest { Decision = decision, Note = note, RowVersion = detail.Header.RowVersion }, key);

    private async Task<(RfqDetailResponse Pending, string FinalRole)> SubmitForApprovalAsync(
        RfqDetailResponse detail, RfqBatchAwardRequest proposal)
    {
        await LoginAsync("PROCUREMENT");
        var preview = await PreviewSelectionAsync(detail, proposal);
        var finalRole = preview.LimitVnd is not { } limit || preview.AmountVnd > limit ? "BGD" : "PM";
        proposal.ApproverUserIds = [await SeededUserIdAsync("DEPT_HEAD:PROCUREMENT"), await SeededUserIdAsync(finalRole)];
        var pending = await DetailAsync(await SendAsync(detail.Header.OperationalProjectId, $"/{detail.Header.Id}/award-batch", proposal));
        pending.ContractId.Should().BeNull();
        return (pending, finalRole);
    }

    private async Task<RfqDetailResponse> ApproveSelectionAsync(RfqDetailResponse detail, RfqBatchAwardRequest proposal,
        bool verifyReplay = false)
    {
        var (pending, finalRole) = await SubmitForApprovalAsync(detail, proposal);
        await LoginAsync("DEPT_HEAD:PROCUREMENT");
        var checkedSelection = await DetailAsync(await DecideSelectionAsync(pending, RfqSelectionDecision.Check));
        checkedSelection.ContractId.Should().BeNull();
        await LoginAsync(finalRole);
        var key = Guid.NewGuid().ToString();
        var awarded = await DetailAsync(await DecideSelectionAsync(checkedSelection, RfqSelectionDecision.Approve, key: key));
        if (verifyReplay)
        {
            using var replay = await DecideSelectionAsync(checkedSelection, RfqSelectionDecision.Approve, key: key);
            replay.Headers.GetValues("Idempotency-Replayed").Should().Contain("true");
            (await DetailAsync(replay)).ContractId.Should().Be(awarded.ContractId);
            (await DecideSelectionAsync(checkedSelection, RfqSelectionDecision.Approve)).StatusCode.Should().Be(HttpStatusCode.Conflict);
        }
        return awarded;
    }

    private Task<int> SeededUserIdAsync(string role) => WithDbAsync(db =>
        db.Users.Where(user => user.PhoneNumber == TestDataSeeder.BusinessRolePhonesByCode[role]).Select(user => user.Id).SingleAsync());

    private sealed record Fixture(int ProjectId, int CustomerId, int OwnerId, int PmId, int RevisionId, int[] LineIds, int VendorId, int OtherVendorId);

    private Task<Fixture> SeedAsync() => WithDbAsync(async db =>
    {
        var owner = await db.Users.SingleAsync(x => x.PhoneNumber == TestDataSeeder.BusinessRolePhonesByCode["PROCUREMENT"]);
        var pm = await db.Users.SingleAsync(x => x.PhoneNumber == TestDataSeeder.BusinessRolePhonesByCode["PM"]);
        var customer = new Customer
        {
            Name = "RFQ customer",
            Type = CustomerType.Individual,
            SourceCode = "referral",
            Contacts = [new() { FullName = "RFQ contact", Phone = "0912345678", IsPrimary = true }]
        };
        var project = new OperationalProject { Code = UniqueSlug("PJ-RFQ"), Name = "Factory procurement", Customer = customer, ProjectManagerUserId = pm.Id };
        db.OperationalProjects.Add(project);
        await db.SaveChangesAsync();
        db.OperationalProjectMembers.Add(new OperationalProjectMember
        {
            OperationalProjectId = project.Id,
            UserId = owner.Id,
            Position = "Procurement",
            StartedAt = DateTime.UtcNow,
            CreatedByUserId = pm.Id,
            UpdatedByUserId = pm.Id
        });
        var revision = new ProjectBoqRevision
        {
            OperationalProjectId = project.Id,
            RevisionNumber = 1,
            Currency = "VND",
            Status = ProjectBoqRevisionStatus.Approved,
            PreparedByUserId = pm.Id,
            ApprovedByUserId = pm.Id,
            ApprovedAt = DateTime.UtcNow,
            Lines = [new() { ItemCode = "CONCRETE", Description = "Ready mixed concrete", Unit = "m3", ApprovedQuantity = 1.25m, BudgetUnitPrice = 30m },
                new() { ItemCode = "STEEL", Description = "Reinforcement steel", Unit = "ton", ApprovedQuantity = 2m, BudgetUnitPrice = 50m }]
        };
        db.ProjectBoqRevisions.Add(revision);
        var vendor = new Vendor
        {
            ApprovedAt = DateTime.UtcNow,
            VendorCode = UniqueSlug("NCC"),
            CompanyName = UniqueSlug("Concrete supplier"),
            VendorType = VendorType.Supplier,
            IsActive = true,
            Phone = "0912345678",
            CreatedByUserId = owner.Id
        };
        var other = new Vendor
        {
            ApprovedAt = DateTime.UtcNow,
            VendorCode = UniqueSlug("NCC"),
            CompanyName = UniqueSlug("Alternative supplier"),
            VendorType = VendorType.Both,
            IsActive = true,
            Email = "quotes@example.test",
            CreatedByUserId = owner.Id
        };
        db.Vendors.AddRange(vendor, other);
        await db.SaveChangesAsync();
        WorkflowConfigSeeder.Seed(db);
        return new Fixture(project.Id, customer.Id, owner.Id, pm.Id, revision.Id, revision.Lines.Select(x => x.Id).ToArray(), vendor.Id, other.Id);
    });

    private Task<long> AddDocumentAsync(int projectId) => WithDbAsync(async db =>
    {
        var document = new ProjectDocument
        {
            OperationalProjectId = projectId,
            Category = ProjectDocumentCategory.Procurement,
            OriginalFileName = "supplier-quotation.pdf",
            ContentType = "application/pdf",
            LocalPath = $"/files/projects/{projectId}/quotation.pdf"
        };
        db.ProjectDocuments.Add(document);
        await db.SaveChangesAsync();
        return document.Id;
    });

    private Task<int[]> CreateApprovedMaterialRequestLinesAsync(Fixture fixture) => WithDbAsync(async db =>
    {
        var request = new MaterialRequest
        {
            OperationalProjectId = fixture.ProjectId,
            Code = UniqueSlug("MR-RFQ-COVERAGE"),
            Status = MaterialRequestStatus.Approved,
            SiteRequesterUserId = fixture.PmId,
            ResponsibleSiteUserId = fixture.PmId,
            AssignedProcurementUserId = fixture.OwnerId,
            RequiredAt = DateTime.UtcNow.AddDays(5),
            ApprovedAt = DateTime.UtcNow,
            Lines =
            [
                new() { ProjectBoqLineId = fixture.LineIds[0], RequestedQuantity = 1.25m },
                new() { ProjectBoqLineId = fixture.LineIds[1], RequestedQuantity = 2m },
            ],
        };
        db.MaterialRequests.Add(request);
        await db.SaveChangesAsync();
        return request.Lines.Select(x => x.Id).ToArray();
    });

    private static RfqBatchAwardRequest BatchAward(RfqDetailResponse detail, int bidId,
        IReadOnlyList<int> materialRequestLineIds, string reason) => new()
        {
            Reason = reason,
            RowVersion = detail.Header.RowVersion,
            Lines = detail.Lines.Select((line, index) => new RfqBatchAwardLineRequest
            {
                BidId = bidId,
                RfqLineId = line.Id,
                ContractType = ContractType.Supply,
                Quantity = line.Quantity,
                MaterialRequestAllocations =
                [
                    new() { MaterialRequestLineId = materialRequestLineIds[index], Quantity = line.Quantity },
                ],
            }).ToList(),
        };

    private static RfqUpsertRequest Draft(Fixture fixture) => new()
    {
        Title = "Concrete and steel package",
        SourceBoqRevisionId = fixture.RevisionId,
        OwnerUserId = fixture.OwnerId,
        DueAt = DateTime.UtcNow.AddDays(10),
        VendorIds = [fixture.VendorId, fixture.OtherVendorId],
        Lines = [new() { ProjectBoqLineId = fixture.LineIds[0], Quantity = 1.25m }, new() { ProjectBoqLineId = fixture.LineIds[1], Quantity = 2m }],
    };
    private static RfqBidRequest Bid(RfqDetailResponse detail, int vendorId, decimal first, decimal? second) => new()
    {
        VendorId = vendorId,
        RowVersion = detail.Header.RowVersion,
        PaymentTerms = "30% advance, 70% after delivery",
        LeadTimeDays = 7,
        ValidUntil = detail.Header.DueAt.AddDays(10),
        Lines = new[] { new RfqBidLineRequest { RfqLineId = detail.Lines[0].Id, UnitPrice = first },
            second.HasValue ? new RfqBidLineRequest { RfqLineId = detail.Lines[1].Id, UnitPrice = second.Value } : null }.Where(x => x is not null).Select(x => x!).ToList(),
    };
    private async Task LoginAsync(string role)
    {
        Client.DefaultRequestHeaders.Authorization = null;
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, role));
    }
    private static string Base(int projectId) => $"/api/operational-projects/{projectId}/procurement/rfqs";
    private async Task<HttpResponseMessage> SendAsync(int projectId, string suffix, object body, string? key = null, HttpMethod? method = null)
    {
        using var request = new HttpRequestMessage(method ?? HttpMethod.Post, Base(projectId) + suffix) { Content = JsonContent.Create(body) };
        request.Headers.Add("Idempotency-Key", key ?? Guid.NewGuid().ToString());
        return await Client.SendAsync(request);
    }
    private static async Task<RfqDetailResponse> DetailAsync(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        response.IsSuccessStatusCode.Should().BeTrue(body);
        return JsonSerializer.Deserialize<RfqDetailResponse>(body, JsonOptions)!;
    }
    private async Task<RfqDetailResponse> CreateAsync(Fixture fixture) => await DetailAsync(await SendAsync(fixture.ProjectId, "", Draft(fixture)));
    private async Task<RfqDetailResponse> ReadAsync(RfqDetailResponse detail) => await DetailAsync(await Client.GetAsync(Base(detail.Header.OperationalProjectId) + $"/{detail.Header.Id}"));
    private async Task<RfqDetailResponse> TransitionAsync(RfqDetailResponse detail, string action) => await DetailAsync(await SendAsync(detail.Header.OperationalProjectId,
        $"/{detail.Header.Id}/{action}", new ProcurementTransitionRequest { RowVersion = detail.Header.RowVersion }));
    private async Task<RfqDetailResponse> SubmitAsync(RfqDetailResponse detail, int vendorId, decimal first, decimal? second) =>
        await DetailAsync(await SendAsync(detail.Header.OperationalProjectId, $"/{detail.Header.Id}/bids", Bid(detail, vendorId, first, second)));
}
