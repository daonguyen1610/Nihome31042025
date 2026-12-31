using System.Net;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.Rbac;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Services;

namespace NihomeBackend.IntegrationTests.Controllers;

/// <summary>
/// "Chờ tôi duyệt" in Việc của tôi. For each source: the person who decides now sees the record,
/// its author and an unrelated person do not, and once the approver decides it is gone.
/// Records are set up in the database; the decision goes through the real endpoint.
/// </summary>
public sealed class PendingApprovalsControllerTests(NihomeWebApplicationFactory factory) : IntegrationTestBase(factory)
{
    private const string Unrelated = "ARCHITECT";

    private static readonly System.Text.Json.JsonSerializerOptions JsonOptions = new(System.Text.Json.JsonSerializerDefaults.Web);

    /// <summary>A waiting record, the people around it, and the request that decides it.</summary>
    private sealed record Waiting(string Source, int RecordId, string ApproverRole, string AuthorRole, string DecideUrl, object DecideBody,
        string? DecideRole = null);

    private async Task<HttpResponseMessage> SendAsync(string role, HttpMethod method, string url, object? body = null)
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, role));
        using var request = new HttpRequestMessage(method, url);
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));
        if (body is not null) request.Content = JsonContent.Create(body);
        return await Client.SendAsync(request);
    }

    private async Task DecideAsync(string role, string url, object body)
    {
        using var response = await SendAsync(role, HttpMethod.Post, url, body);
        response.StatusCode.Should().BeOneOf([HttpStatusCode.OK, HttpStatusCode.NoContent], await response.Content.ReadAsStringAsync());
    }

    private async Task<List<PendingApprovalItemResponse>> ListAsync(string role)
    {
        using var response = await SendAsync(role, HttpMethod.Get, "/api/my-work/approvals");
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<PendingApprovalsResponse>(JsonOptions))!.Items;
    }

    private async Task<bool> SeesAsync(string role, Waiting waiting) =>
        (await ListAsync(role)).Any(item => item.Source == waiting.Source && item.Id == waiting.RecordId);

    private Task<Waiting> SeedAsync(string source) => source switch
    {
        PendingApprovalSources.Quote => QuoteAsync(),
        PendingApprovalSources.ContractReview => ContractReviewAsync(),
        PendingApprovalSources.OpportunityAssessment => OpportunityAssessmentAsync(),
        PendingApprovalSources.TenderStage => TenderStageAsync(),
        PendingApprovalSources.ContractAppendix => ContractAppendixAsync(),
        PendingApprovalSources.InputPriceOffer => InputPriceOfferAsync(),
        PendingApprovalSources.FinanceReview => FinanceReviewAsync(),
        PendingApprovalSources.WorkPackageBoq => WorkPackageBoqAsync(),
        PendingApprovalSources.TaskConfirmation => TaskConfirmationAsync(),
        PendingApprovalSources.BoqRevision => BoqRevisionAsync(),
        PendingApprovalSources.MaterialRequest => MaterialRequestAsync(),
        PendingApprovalSources.VariationOrderCheck => VariationOrderAsync(VariationOrderStatus.Submitted, requiresBoard: false),
        PendingApprovalSources.VariationOrder => VariationOrderAsync(VariationOrderStatus.Checked, requiresBoard: false),
        PendingApprovalSources.DesignTask => DesignTaskAsync(),
        PendingApprovalSources.DesignReview => DesignReviewAsync(),
        PendingApprovalSources.QuantityPlan => QuantityPlanAsync(),
        PendingApprovalSources.HseFine => HseFineAsync(),
        PendingApprovalSources.QsBatch => QsBatchAsync(),
        PendingApprovalSources.CmPreparationChange => PreparationChangeAsync(),
        PendingApprovalSources.CmSchedule => CmScheduleAsync(),
        PendingApprovalSources.ProjectSchedule => ProjectScheduleAsync(),
        PendingApprovalSources.ProjectClosure => ProjectClosureAsync(),
        PendingApprovalSources.IfcRelease => IfcReleaseAsync(),
        PendingApprovalSources.ScheduleExtension => ScheduleExtensionAsync(),
        PendingApprovalSources.PaymentBatch => PaymentBatchAsync(),
        PendingApprovalSources.EquipmentTransfer => EquipmentTransferAsync(),
        PendingApprovalSources.HrRequest => HrRequestAsync(),
        PendingApprovalSources.RfqSelection => RfqSelectionAsync(),
        _ => throw new ArgumentOutOfRangeException(nameof(source), source, null),
    };

    [Theory]
    [MemberData(nameof(Sources))]
    public async Task OnlyThePersonWhoDecidesNowSeesIt_AndItLeavesTheListOnceDecided(string source)
    {
        var waiting = await SeedAsync(source);

        (await SeesAsync(waiting.ApproverRole, waiting)).Should().BeTrue("the approver has it to decide");
        (await SeesAsync(waiting.AuthorRole, waiting)).Should().BeFalse("the author never decides their own record");
        (await SeesAsync(Unrelated, waiting)).Should().BeFalse("a person outside the flow has nothing to decide");
        if (source == PendingApprovalSources.QsBatch)
        {
            (await SeesAsync("PM", waiting)).Should().BeFalse("the PM step waits for the CM check");
            var item = (await ListAsync(waiting.ApproverRole)).Single(x => x.Source == source && x.Id == waiting.RecordId);
            item.StepNameKey.Should().Be("construction.qs.approval.step.cm");
            item.StepName.Should().BeNull();
            item.LinkUrl.Should().Contain($"&batchId={waiting.RecordId}#qs-{waiting.RecordId}");
        }
        if (source == PendingApprovalSources.DesignReview)
        {
            // The page reads the design dossier from the route and the review from the query.
            var dossierId = System.Text.RegularExpressions.Regex.Match(waiting.DecideUrl, @"design-projects/(\d+)/").Groups[1].Value;
            (await ListAsync(waiting.ApproverRole)).Single(item => item.Source == source && item.Id == waiting.RecordId)
                .LinkUrl.Should().Be($"/admin/design-reviews/{dossierId}?reviewId={waiting.RecordId}");
        }
        if (source == PendingApprovalSources.OpportunityAssessment)
        {
            // The Duyệt button is on the Cổng 1 tab, so the link opens that tab.
            (await ListAsync(waiting.ApproverRole)).Single(item => item.Source == source && item.Id == waiting.RecordId)
                .LinkUrl.Should().Be($"/admin/opportunities/{waiting.RecordId}?tab=assessment");
        }

        await DecideAsync(waiting.DecideRole ?? waiting.ApproverRole, waiting.DecideUrl, waiting.DecideBody);

        (await SeesAsync(waiting.ApproverRole, waiting)).Should().BeFalse("a decided record is no longer waiting");
        if (source == PendingApprovalSources.QsBatch)
        {
            var item = (await ListAsync("PM")).Single(x => x.Source == source && x.Id == waiting.RecordId);
            item.StepNameKey.Should().Be("construction.qs.approval.step.pm");
            item.StepName.Should().BeNull();
        }
    }

    public static TheoryData<string> Sources => new()
    {
        PendingApprovalSources.Quote,
        PendingApprovalSources.ContractReview,
        PendingApprovalSources.OpportunityAssessment,
        PendingApprovalSources.TenderStage,
        PendingApprovalSources.ContractAppendix,
        PendingApprovalSources.InputPriceOffer,
        PendingApprovalSources.FinanceReview,
        PendingApprovalSources.WorkPackageBoq,
        PendingApprovalSources.TaskConfirmation,
        PendingApprovalSources.BoqRevision,
        PendingApprovalSources.MaterialRequest,
        PendingApprovalSources.VariationOrderCheck,
        PendingApprovalSources.VariationOrder,
        PendingApprovalSources.DesignTask,
        PendingApprovalSources.DesignReview,
        PendingApprovalSources.QuantityPlan,
        PendingApprovalSources.HseFine,
        PendingApprovalSources.QsBatch,
        PendingApprovalSources.CmPreparationChange,
        PendingApprovalSources.CmSchedule,
        PendingApprovalSources.ProjectSchedule,
        PendingApprovalSources.ProjectClosure,
        PendingApprovalSources.IfcRelease,
        PendingApprovalSources.ScheduleExtension,
        PendingApprovalSources.PaymentBatch,
        PendingApprovalSources.EquipmentTransfer,
        PendingApprovalSources.HrRequest,
        PendingApprovalSources.RfqSelection
    };

    [Theory]
    [MemberData(nameof(Sources))]
    public async Task TheAuthorWhoIsAlsoTheNamedApprover_DoesNotSeeTheirOwnRecord(string source)
    {
        var waiting = await SeedAsync(source);
        (await SeesAsync(waiting.ApproverRole, waiting)).Should().BeTrue("the approver has it to decide before they author it");

        await SelfSendAsync(waiting);

        (await SeesAsync(waiting.ApproverRole, waiting)).Should().BeFalse("nobody decides a record they made themselves");
    }

    /// <summary>Makes the approver the author of the waiting record, as if they had sent it themselves.</summary>
    private Task SelfSendAsync(Waiting waiting) => WithDbAsync(async db =>
    {
        var approver = await PendingApprovalFixture.UserIdAsync(db, waiting.ApproverRole);
        var id = waiting.RecordId;
        switch (waiting.Source)
        {
            case PendingApprovalSources.Quote: (await db.Quotes.SingleAsync(x => x.Id == id)).SubmittedByUserId = approver; break;
            case PendingApprovalSources.ContractReview: (await db.Contracts.SingleAsync(x => x.Id == id)).ReviewSubmittedByUserId = approver; break;
            case PendingApprovalSources.OpportunityAssessment: (await db.OpportunityAssessments.SingleAsync(x => x.OpportunityId == id)).SubmittedByUserId = approver; break;
            case PendingApprovalSources.TenderStage: (await db.Tenders.SingleAsync(x => x.Id == id)).StageRequestedByUserId = approver; break;
            case PendingApprovalSources.ContractAppendix: (await db.ContractAppendices.SingleAsync(x => x.Id == id)).SubmittedByUserId = approver; break;
            case PendingApprovalSources.InputPriceOffer: (await db.ProcurementInputPriceOffers.SingleAsync(x => x.Id == id)).CreatedByUserId = approver; break;
            case PendingApprovalSources.FinanceReview: (await db.DepartmentFinanceReviews.SingleAsync(x => x.Id == id)).CreatedByUserId = approver; break;
            case PendingApprovalSources.WorkPackageBoq: (await db.ProjectBoqRevisions.SingleAsync(x => x.Id == id)).PreparedByUserId = approver; break;
            case PendingApprovalSources.TaskConfirmation: (await db.DepartmentWorkTasks.SingleAsync(x => x.Id == id)).AssigneeUserId = approver; break;
            case PendingApprovalSources.BoqRevision: (await db.ProjectBoqRevisions.SingleAsync(x => x.Id == id)).PreparedByUserId = approver; break;
            case PendingApprovalSources.MaterialRequest: (await db.MaterialRequests.SingleAsync(x => x.Id == id)).SiteRequesterUserId = approver; break;
            case PendingApprovalSources.VariationOrderCheck:
            case PendingApprovalSources.VariationOrder: (await db.VariationOrders.SingleAsync(x => x.Id == id)).PreparedByUserId = approver; break;
            case PendingApprovalSources.PaymentBatch: (await db.PaymentBatches.SingleAsync(x => x.Id == id)).SubmittedByUserId = approver; break;
            case PendingApprovalSources.ScheduleExtension: (await db.ScheduleExtensionRequests.SingleAsync(x => x.Id == id)).RequestedByUserId = approver; break;
            case PendingApprovalSources.DesignTask:
                var task = await db.DesignScheduleTasks.SingleAsync(x => x.Id == id);
                task.AssigneeMemberId = task.ApproverMemberId;
                break;
            case PendingApprovalSources.DesignReview: (await db.DesignReviews.SingleAsync(x => x.Id == id)).DesignManagerUserId = approver; break;
            case PendingApprovalSources.QuantityPlan: (await db.ConstructionQuantityPlans.SingleAsync(x => x.Id == id)).SubmittedByUserId = approver; break;
            case PendingApprovalSources.HseFine:
                (await db.HseFines.SingleAsync(x => x.Id == id)).ProposedByUserId = approver;
                break;
            case PendingApprovalSources.QsBatch: (await db.ConstructionQsBatches.SingleAsync(x => x.Id == id)).CreatedByUserId = approver; break;
            case PendingApprovalSources.CmPreparationChange:
                (await db.ConstructionPreparationChanges.SingleAsync(x => x.Id == id)).SubmittedByUserId = approver;
                break;
            case PendingApprovalSources.CmSchedule: (await db.CmScheduleBaselines.SingleAsync(x => x.Id == id)).CreatedByUserId = approver; break;
            case PendingApprovalSources.ProjectSchedule: (await db.ProjectScheduleRevisions.SingleAsync(x => x.Id == id)).SubmittedByUserId = approver; break;
            case PendingApprovalSources.ProjectClosure: (await db.ProjectClosureGates.SingleAsync(x => x.Id == id)).SubmittedByUserId = approver; break;
            case PendingApprovalSources.IfcRelease:
                var release = await db.IfcReleases.SingleAsync(x => x.Id == id);
                release.CreatedByUserId = approver;
                release.SubmittedByUserId = approver;
                break;
            case PendingApprovalSources.EquipmentTransfer: (await db.EquipmentTransfers.SingleAsync(x => x.Id == id)).CreatedByUserId = approver; break;
            case PendingApprovalSources.HrRequest: (await db.HrRequests.SingleAsync(x => x.Id == id)).RequesterUserId = approver; break;
            case PendingApprovalSources.RfqSelection: (await db.Rfqs.SingleAsync(x => x.Id == id)).OwnerUserId = approver; break;
            default: throw new ArgumentOutOfRangeException(nameof(waiting), waiting.Source, null);
        }
        await db.SaveChangesAsync();
    });

    public static TheoryData<string> DelegableSources()
    {
        var data = new TheoryData<string>();
        // Complaint handling is delegated too, but nothing about it is approved (ProjectComplaintsControllerTests).
        foreach (var source in ApprovalDelegationRules.ApprovalSources) data.Add(source);
        return data;
    }

    /// <summary>
    /// Ủy quyền duyệt for every delegable source: a colleague of the approver's role (and department) sees the
    /// record in Chờ tôi duyệt as the away approver's, opens it, decides it through the real endpoint, and the
    /// decision leaves a "duyệt thay" record. Contract appendices and the CM check of a variation order go to every
    /// holder of the right, so a colleague of the same role decides them as themselves.
    /// </summary>
    [Theory]
    [MemberData(nameof(DelegableSources))]
    public async Task ADelegateOfTheSameRole_DecidesItForTheAwayApprover_AndLeavesADuyetThayRecord(string source)
    {
        var waiting = await SeedAsync(source);
        var (delegatorId, standIn) = await StandInAsync(waiting);
        var delegationId = await DelegateAsync(delegatorId, standIn.Id, sources: null);
        try
        {
            await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsync(c, standIn.Phone, TestDataSeeder.DefaultPassword));
            var item = (await CurrentListAsync()).SingleOrDefault(entry => entry.Source == source && entry.Id == waiting.RecordId);
            item.Should().NotBeNull("the delegate sees what waits for the away approver");
            var decidesAsThemselves = source is PendingApprovalSources.ContractAppendix or PendingApprovalSources.VariationOrderCheck;
            if (decidesAsThemselves)
                item!.OnBehalfOfUserName.Should().BeNull();
            else
            {
                item!.OnBehalfOfUserName.Should().NotBeNullOrEmpty();
                using var onBehalf = await SendCurrentAsync(HttpMethod.Get, "/api/approval-delegations/on-behalf");
                onBehalf.StatusCode.Should().Be(HttpStatusCode.OK);
                (await onBehalf.Content.ReadAsStringAsync()).Should().Contain($"\"source\":\"{source}\"");
            }

            using (var page = await SendCurrentAsync(HttpMethod.Get, ViewUrlOf(waiting.DecideUrl)))
            {
                page.StatusCode.Should().Be(HttpStatusCode.OK, "the delegate opens the record before deciding it");
                if (source == PendingApprovalSources.QuantityPlan)
                    (await ReadJsonAsync(page)).GetProperty("open").GetProperty("canDecide").GetBoolean().Should().BeTrue();
                if (source == PendingApprovalSources.ProjectSchedule)
                    (await page.Content.ReadAsStringAsync()).Should().Contain($"\"id\":{waiting.RecordId},",
                        "the delegate reads the revision they decide");
            }

            // The page behind the link reads its project or dossier before it shows the record.
            if (PageRootOf(item!.LinkUrl) is { } pageRoot)
            {
                using var opened = await SendCurrentAsync(HttpMethod.Get, pageRoot);
                opened.StatusCode.Should().Be(HttpStatusCode.OK, $"the delegate opens {item.LinkUrl}");
            }

            using (var decided = await SendCurrentAsync(HttpMethod.Post, waiting.DecideUrl, waiting.DecideBody))
                decided.StatusCode.Should().BeOneOf([HttpStatusCode.OK, HttpStatusCode.NoContent], await decided.Content.ReadAsStringAsync());

            var uses = await WithDbAsync(db => db.ApprovalDelegationUses.AsNoTracking()
                .Where(use => use.ApprovalDelegationId == delegationId).ToListAsync());
            if (decidesAsThemselves)
                uses.Should().BeEmpty("a person who may decide it themselves does not use the delegation");
            else
            {
                var use = uses.Should().ContainSingle().Subject;
                use.Source.Should().Be(source);
                use.Action.Should().Be(source switch
                {
                    PendingApprovalSources.EquipmentTransfer or PendingApprovalSources.QsBatch
                        or PendingApprovalSources.HseFine => ApprovalDelegationActions.Approve,
                    PendingApprovalSources.TenderStage or PendingApprovalSources.TaskConfirmation
                        or PendingApprovalSources.OpportunityAssessment or PendingApprovalSources.IfcRelease
                    or PendingApprovalSources.RfqSelection => ApprovalDelegationActions.Return,
                    _ => ApprovalDelegationActions.Reject,
                });
                use.RecordCode.Should().NotBeNullOrEmpty();
                use.LinkUrl.Should().StartWith("/admin/");
            }
            (await CurrentListAsync()).Should().NotContain(entry => entry.Source == source && entry.Id == waiting.RecordId);
        }
        finally
        {
            await RevokeAsync(delegationId);
        }
    }

    [Fact]
    public async Task TheSelectedPmCannotCompleteTheCmCheckAsADelegate()
    {
        var (pmId, checker) = await StandInAsync("PM");
        var batch = await SeedQsBatchAsync("PM", checker.Id);
        var url = QsBatchUrl(batch);
        var delegationId = await DelegateAsync(checker.Id, pmId, PendingApprovalSources.QsBatch);
        try
        {
            using var check = await SendAsync("PM", HttpMethod.Post, $"{url}/cm-decision",
                new { approved = true, reason = "Measured on site", rowVersion = CrmConcurrency.Encode(batch.RowVersion) });
            check.StatusCode.Should().Be(HttpStatusCode.BadRequest, await check.Content.ReadAsStringAsync());
            (await ReadJsonAsync(check)).GetProperty("code").GetString().Should().Be("QS_PM_CANNOT_CHECK");

            var stored = await WithDbAsync(db => db.ConstructionQsBatches.AsNoTracking().SingleAsync(x => x.Id == batch.Id));
            stored.Status.Should().Be(ConstructionReviewStatus.PendingCmReview);
            stored.CmReviewedByUserId.Should().BeNull();
            stored.RowVersion.Should().Equal(batch.RowVersion);
            (await CurrentListAsync()).Should().NotContain(item => item.Source == PendingApprovalSources.QsBatch && item.Id == batch.Id);
            (await WithDbAsync(db => db.ApprovalDelegationUses.CountAsync(x => x.ApprovalDelegationId == delegationId)))
                .Should().Be(0);
        }
        finally
        {
            await RevokeAsync(delegationId);
        }
    }

    [Fact]
    public async Task QsDelegationOpensOnlyTheAssignedBatchAndEndsWhenTheCheckerLosesAccess()
    {
        var (_, checker) = await StandInAsync("PM");
        var (_, delegateUser) = await StandInAsync("PM");
        var batch = await SeedQsBatchAsync("PM", checker.Id);
        var delegationId = await DelegateAsync(checker.Id, delegateUser.Id, PendingApprovalSources.QsBatch);
        var sibling = await WithDbAsync(async db =>
        {
            var drafts = Enumerable.Range(0, ConstructionProjectPage.Size + 1).Select(_ => new ConstructionQsBatch
            {
                OperationalProjectId = batch.OperationalProjectId,
                ContractId = batch.ContractId,
                Code = PendingApprovalFixture.Unique("QS-PA"),
                Description = "Unassigned batch",
                Direction = batch.Direction,
                PeriodFrom = batch.PeriodFrom,
                PeriodTo = batch.PeriodTo,
                CreatedByUserId = batch.CreatedByUserId,
                LastEditedByUserId = batch.LastEditedByUserId,
            }).ToList();
            db.AddRange(drafts);
            db.ApprovalDelegationUses.Add(new ApprovalDelegationUse
            {
                ApprovalDelegationId = delegationId,
                Source = PendingApprovalSources.QsBatch,
                RecordId = batch.Id,
                Action = ApprovalDelegationActions.Return,
                RecordCode = batch.Code,
            });
            await db.SaveChangesAsync();
            return drafts[0];
        });
        var url = QsBatchUrl(batch);
        var list = url[..url.LastIndexOf('/')];
        var history = $"/api/approval-delegations/uses?source=QsBatch&recordId={batch.Id}";

        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsync(c, delegateUser.Phone, TestDataSeeder.DefaultPassword));
        (await CurrentListAsync()).Should().Contain(item => item.Source == PendingApprovalSources.QsBatch && item.Id == batch.Id);
        using (var page = await Client.GetAsync($"{list}?page=1&recordId={batch.Id}"))
        {
            page.StatusCode.Should().Be(HttpStatusCode.OK);
            var rows = await ReadJsonAsync(page);
            rows.GetArrayLength().Should().Be(1);
            rows[0].GetProperty("id").GetInt32().Should().Be(batch.Id);
        }
        (await Client.GetAsync(list)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await Client.GetAsync(QsBatchUrl(sibling))).StatusCode.Should().Be(HttpStatusCode.NotFound);
        using (var uses = await Client.GetAsync(history))
            (await ReadJsonAsync(uses)).GetArrayLength().Should().Be(1);

        await WithDbAsync(async db =>
        {
            var member = await db.OperationalProjectMembers.SingleAsync(x =>
                x.OperationalProjectId == batch.OperationalProjectId && x.UserId == checker.Id);
            member.EndedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
            return true;
        });
        (await CurrentListAsync()).Should().NotContain(item => item.Source == PendingApprovalSources.QsBatch && item.Id == batch.Id);
        (await Client.GetAsync(url)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        using (var uses = await Client.GetAsync(history))
            (await ReadJsonAsync(uses)).GetArrayLength().Should().Be(0);
        using (var delegations = await Client.GetAsync("/api/approval-delegations"))
        {
            var rows = (await ReadJsonAsync(delegations)).GetProperty("items");
            rows.EnumerateArray().Single(row => row.GetProperty("id").GetInt32() == delegationId)
                .GetProperty("uses").GetArrayLength().Should().Be(0);
        }

        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsync(c, checker.Phone, TestDataSeeder.DefaultPassword));
        (await CurrentListAsync()).Should().NotContain(item => item.Source == PendingApprovalSources.QsBatch && item.Id == batch.Id);
    }

    /// <summary>A delegation for other kinds of approval does not reach this one, in the list or at the endpoint.</summary>
    [Theory]
    [InlineData(PendingApprovalSources.MaterialRequest)]
    [InlineData(PendingApprovalSources.HseFine)]
    [InlineData(PendingApprovalSources.DesignTask)]
    [InlineData(PendingApprovalSources.Quote)]
    public async Task ADelegateOutsideTheScope_NeitherSeesNorDecidesIt(string source)
    {
        var waiting = await SeedAsync(source);
        var (delegatorId, standIn) = await StandInAsync(waiting);
        var delegationId = await DelegateAsync(delegatorId, standIn.Id, sources: PendingApprovalSources.ContractReview);
        try
        {
            await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsync(c, standIn.Phone, TestDataSeeder.DefaultPassword));
            (await CurrentListAsync()).Should().NotContain(entry => entry.Source == source && entry.Id == waiting.RecordId);
            using (var refused = await SendCurrentAsync(HttpMethod.Post, waiting.DecideUrl, waiting.DecideBody))
                refused.IsSuccessStatusCode.Should().BeFalse(await refused.Content.ReadAsStringAsync());
            (await SeesAsync(waiting.ApproverRole, waiting)).Should().BeTrue("the record still waits for its approver");
            (await WithDbAsync(db => db.ApprovalDelegationUses.CountAsync(use => use.ApprovalDelegationId == delegationId))).Should().Be(0);
        }
        finally
        {
            await RevokeAsync(delegationId);
        }
    }

    /// <summary>A leave request of a salesperson, waiting for the Board at its last step.</summary>
    private async Task<Waiting> HrRequestAsync()
    {
        var (id, rowVersion) = await WithDbAsync(async db =>
        {
            var requester = await PendingApprovalFixture.UserIdAsync(db, "SALE");
            var approver = await PendingApprovalFixture.UserIdAsync(db, "BGD");
            var today = await DisplaySettings.TodayAsync(db, CancellationToken.None);
            var request = new HrRequest
            {
                Code = $"NS-T-{Guid.NewGuid():N}"[..20],
                Type = HrRequestType.Leave,
                Status = HrRequestStatus.Pending,
                RequesterUserId = requester,
                Reason = "Việc gia đình",
                LeaveFrom = today.AddDays(30),
                LeaveTo = today.AddDays(31),
                CurrentApproverUserId = approver,
                StepsJson = QuoteApprovalChain.Write([new QuoteApprovalStep(1, "Ban Giám đốc duyệt",
                    DefaultApproverRules.Board.Key, 24, approver, "BGĐ", DateTime.UtcNow, null)]),
                Events = [new HrRequestEvent { Action = "submit", ActorUserId = requester }],
            };
            db.HrRequests.Add(request);
            await db.SaveChangesAsync();
            return (request.Id, CrmConcurrency.Encode(request.RowVersion));
        });
        return new Waiting(PendingApprovalSources.HrRequest, id, "BGD", "SALE", $"/api/hr-requests/{id}/decision",
            new { action = "Reject", note = "Trùng đợt nghiệm thu", rowVersion });
    }

    private async Task<Waiting> RfqSelectionAsync()
    {
        var (projectId, rfqId, version) = await WithDbAsync(async db =>
        {
            var project = await PendingApprovalFixture.ProjectAsync(db, "PM");
            var owner = await PendingApprovalFixture.UserIdAsync(db, "PROCUREMENT");
            var head = await PendingApprovalFixture.UserIdAsync(db, "DEPT_HEAD:PROCUREMENT");
            var board = await PendingApprovalFixture.UserIdAsync(db, "BGD");
            var rfq = new Rfq
            {
                OperationalProjectId = project.Id,
                Code = $"RFQ-PA-{Guid.NewGuid():N}"[..20],
                Title = "Gói cáp điện nhà xưởng",
                SourceBoqRevision = new ProjectBoqRevision
                {
                    OperationalProjectId = project.Id,
                    RevisionNumber = 1,
                    Currency = "VND",
                    Status = ProjectBoqRevisionStatus.Approved,
                    PreparedByUserId = owner,
                },
                OwnerUserId = owner,
                DueAt = DateTime.UtcNow.AddDays(10),
                Status = RfqStatus.UnderEvaluation,
                // An empty rule key decides by permission alone; returning needs no award lines.
                AwardSnapshotJson = System.Text.Json.JsonSerializer.Serialize(new
                {
                    active = new
                    {
                        proposal = new { reason = "Giá tốt nhất", rowVersion = "", lines = Array.Empty<object>() },
                        submittedBy = owner,
                        createdBy = owner,
                        amountVnd = 1000m,
                        limitVnd = (decimal?)null,
                        check = new QuoteApprovalStep(1, "Kiểm tra", "", 24, head, "TBP Cung ứng", DateTime.UtcNow, null),
                        approval = new QuoteApprovalStep(2, "Ban Giám đốc duyệt", "", 24, board, "BGĐ", DateTime.UtcNow, null),
                        lines = Array.Empty<object>(),
                        evidence = Array.Empty<object>(),
                    },
                    prior = Array.Empty<object>(),
                }, JsonOptions),
            };
            db.Rfqs.Add(rfq);
            await db.SaveChangesAsync();
            return (project.Id, rfq.Id, Convert.ToBase64String(rfq.RowVersion));
        });
        return new(PendingApprovalSources.RfqSelection, rfqId, "DEPT_HEAD:PROCUREMENT", "PROCUREMENT",
            $"/api/operational-projects/{projectId}/procurement/rfqs/{rfqId}/selection-decision",
            new { decision = "Return", note = "Bổ sung cam kết tiến độ", rowVersion = version });
    }

    /// <summary>The project or design dossier a page link reads first, or null when it reads neither.</summary>
    private static string? PageRootOf(string linkUrl)
    {
        var match = System.Text.RegularExpressions.Regex.Match(
            linkUrl, @"^/admin/(operational-projects|design-projects|procurement-control/projects)/(\d+)");
        if (!match.Success) return null;
        var resource = match.Groups[1].Value == "design-projects" ? "design-projects" : "operational-projects";
        return $"/api/{resource}/{match.Groups[2].Value}";
    }

    /// <summary>The read endpoint of the page a decide endpoint belongs to.</summary>
    private static string ViewUrlOf(string decideUrl)
    {
        foreach (var pattern in new[]
        {
            @"^/api/work-packages/\d+",
            @"^/api/operational-projects/\d+/hse-violations/\d+/fines",
            @"^/api/operational-projects/\d+/(construction/quantity-plan|construction/preparation-changes|construction/schedule|master-schedule|design-schedule|closure)",
            @"^/api/operational-projects/\d+/(procurement/boq-revisions|procurement/material-requests|procurement/rfqs|construction/qs-batches|construction/variation-orders|construction/schedule-extensions)/\d+",
            @"^/api/(quotes|contracts|tenders|opportunities|ifc-releases)/\d+",
            @"^/api/finance/payment-batches/\d+",
            @"^/api/equipment",
            @"^/api/hr-requests/\d+",
        })
        {
            var match = System.Text.RegularExpressions.Regex.Match(decideUrl, pattern);
            if (match.Success) return match.Value;
        }
        throw new ArgumentOutOfRangeException(nameof(decideUrl), decideUrl, null);
    }

    /// <summary>The seeded holder of the role, and a new colleague with the same role and department.</summary>
    private Task<(int DelegatorId, StandInUser StandIn)> StandInAsync(string roleReference) => WithDbAsync(async db =>
        (await PendingApprovalFixture.UserIdAsync(db, roleReference), await PendingApprovalFixture.StandInAsync(db, roleReference)));

    private async Task<(int DelegatorId, StandInUser StandIn)> StandInAsync(Waiting waiting)
    {
        var pair = await StandInAsync(waiting.ApproverRole);
        if (waiting.Source != PendingApprovalSources.HseFine) return pair;

        // A fine delegate needs project access independently of the delegation.
        await WithDbAsync(async db =>
        {
            var projectId = await db.HseFines.Where(x => x.Id == waiting.RecordId)
                .Select(x => x.HseViolation.OperationalProjectId).SingleAsync();
            db.OperationalProjectMembers.Add(new OperationalProjectMember
            {
                OperationalProjectId = projectId,
                UserId = pair.StandIn.Id,
                Position = "PM",
                StartedAt = DateTime.UtcNow,
                CreatedByUserId = pair.DelegatorId,
                UpdatedByUserId = pair.DelegatorId,
            });
            await db.SaveChangesAsync();
        });
        return pair;
    }

    /// <summary>A delegation running today, written directly so the test is about deciding, not creating.</summary>
    private Task<int> DelegateAsync(int delegatorId, int delegateId, string? sources) => WithDbAsync(async db =>
    {
        var today = await DisplaySettings.TodayAsync(db, CancellationToken.None);
        var delegation = new ApprovalDelegation
        {
            DelegatorUserId = delegatorId,
            DelegateUserId = delegateId,
            StartDate = today,
            EndDate = today,
            Sources = sources,
            Reason = "Nghỉ phép",
            CreatedByUserId = delegatorId,
            CreatedAt = DateTime.UtcNow,
        };
        db.ApprovalDelegations.Add(delegation);
        await db.SaveChangesAsync();
        return delegation.Id;
    });

    /// <summary>Ends the delegation so the other tests of this class see the seeded approver alone.</summary>
    private Task RevokeAsync(int delegationId) => WithDbAsync(async db =>
    {
        var delegation = await db.ApprovalDelegations.SingleAsync(item => item.Id == delegationId);
        delegation.RevokedAt = DateTime.UtcNow;
        delegation.RevokedByUserId = delegation.DelegatorUserId;
        await db.SaveChangesAsync();
    });

    private async Task<HttpResponseMessage> SendCurrentAsync(HttpMethod method, string url, object? body = null)
    {
        using var request = new HttpRequestMessage(method, url);
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));
        if (body is not null) request.Content = JsonContent.Create(body);
        return await Client.SendAsync(request);
    }

    private async Task<List<PendingApprovalItemResponse>> CurrentListAsync()
    {
        using var response = await SendCurrentAsync(HttpMethod.Get, "/api/my-work/approvals");
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<PendingApprovalsResponse>(JsonOptions))!.Items;
    }

    [Fact]
    public async Task TheListNeedsASignedInUser()
    {
        Client.DefaultRequestHeaders.Authorization = null;

        (await Client.GetAsync("/api/my-work/approvals")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    // ---- Quote: the current step's approver, never the sender or the owner ----

    /// <summary>
    /// A quote waiting in the default flow: a Kinh doanh head checks (step 1), then the Board approves (step 2).
    /// <paramref name="atBoard"/> puts it at step 2, after the check.
    /// </summary>
    private async Task<Waiting> QuoteAsync(bool atBoard = false)
    {
        var (quoteId, version) = await WithDbAsync(async db =>
        {
            var customer = await PendingApprovalFixture.CustomerAsync(db);
            var opportunity = new Opportunity { Name = "Nhà xưởng Hưng Phát", CustomerId = customer.Id, Stage = OpportunityStage.Proposal };
            db.Opportunities.Add(opportunity);
            await db.SaveChangesAsync();
            var author = await PendingApprovalFixture.UserIdAsync(db, "SALE");
            var checker = await PendingApprovalFixture.UserIdAsync(db, "DEPT_HEAD:CRM");
            var board = await PendingApprovalFixture.UserIdAsync(db, "BGD");
            var now = DateTime.UtcNow;
            QuoteApprovalStep[] steps =
            [
                new(1, "Phòng Kinh doanh kiểm tra", NihomeBackend.Models.Rbac.DefaultApproverRules.CrmHead.Key, 24, checker, "Trưởng bộ phận Kinh doanh", now, atBoard ? now : null),
                new(2, "Ban Giám đốc phê duyệt", NihomeBackend.Models.Rbac.DefaultApproverRules.Board.Key, 48, board, "Ban Giám đốc", atBoard ? now : null, null),
            ];
            var quote = new Quote
            {
                Code = PendingApprovalFixture.Unique("QT-PA"),
                OpportunityId = opportunity.Id,
                CustomerId = opportunity.CustomerId,
                Status = QuoteStatus.PendingApproval,
                ValidUntil = DateTime.UtcNow.AddDays(30),
                GrandTotal = 750_000_000m,
                OwnerUserId = author,
                SubmittedByUserId = author,
                SubmittedAt = DateTime.UtcNow,
                ApprovalApproverUserId = atBoard ? board : checker,
                ApprovalStepsJson = QuoteApprovalChain.Write(steps),
                ApprovalStepIndex = atBoard ? 1 : 0,
            };
            db.Quotes.Add(quote);
            await db.SaveChangesAsync();
            return (quote.Id, Convert.ToBase64String(quote.RowVersion));
        });
        return new(PendingApprovalSources.Quote, quoteId, atBoard ? "BGD" : "DEPT_HEAD:CRM", "SALE",
            $"/api/quotes/{quoteId}/reject-internal",
            new { rowVersion = version, note = "Thiếu điều khoản thanh toán trong báo giá." });
    }

    private static string ApproveUrl(Waiting waiting) => $"/api/quotes/{waiting.RecordId}/approve";

    private Task<Quote> QuoteRowAsync(Waiting waiting) =>
        WithDbAsync(db => db.Quotes.AsNoTracking().SingleAsync(item => item.Id == waiting.RecordId));

    [Fact]
    public async Task QuoteChain_EachStepSeesItAtItsTurn_AndNobodyBefore()
    {
        var waiting = await QuoteAsync();

        (await SeesAsync("DEPT_HEAD:CRM", waiting)).Should().BeTrue("step 1 is the Kinh doanh head's");
        foreach (var other in new[] { "BGD", "DEPT_HEAD:PROCUREMENT", "SALE", Unrelated })
            (await SeesAsync(other, waiting)).Should().BeFalse($"{other} has nothing to decide at step 1");

        await DecideAsync("DEPT_HEAD:CRM", ApproveUrl(waiting), new { note = "Đủ hồ sơ, chuyển Ban Giám đốc." });

        (await SeesAsync("DEPT_HEAD:CRM", waiting)).Should().BeFalse("they decided step 1");
        (await SeesAsync("BGD", waiting)).Should().BeTrue("step 2 is the Board's now");
        foreach (var other in new[] { "DEPT_HEAD:PROCUREMENT", "SALE", Unrelated })
            (await SeesAsync(other, waiting)).Should().BeFalse($"{other} has nothing to decide at step 2");

        await DecideAsync("BGD", ApproveUrl(waiting), new { note = "Đồng ý." });

        (await SeesAsync("BGD", waiting)).Should().BeFalse("an approved quote is no longer waiting");
        (await QuoteRowAsync(waiting)).Status.Should().Be(QuoteStatus.Approved);
    }

    /// <summary>The Board's step too: a colleague of the same role decides for the away member, and the use is recorded.</summary>
    [Fact]
    public async Task QuoteStepTwo_ADelegateOfTheBoard_DecidesForTheAwayMember_AndLeavesADuyetThayRecord()
    {
        var waiting = await QuoteAsync(atBoard: true);
        var (delegatorId, standIn) = await StandInAsync("BGD");
        var delegationId = await DelegateAsync(delegatorId, standIn.Id, sources: null);
        try
        {
            await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsync(c, standIn.Phone, TestDataSeeder.DefaultPassword));
            var item = (await CurrentListAsync()).SingleOrDefault(entry =>
                entry.Source == PendingApprovalSources.Quote && entry.Id == waiting.RecordId);
            item.Should().NotBeNull("the delegate sees what waits for the away Board member");
            item!.OnBehalfOfUserName.Should().NotBeNullOrEmpty();

            using (var decided = await SendCurrentAsync(HttpMethod.Post, ApproveUrl(waiting), new { note = "Duyệt thay." }))
                decided.StatusCode.Should().Be(HttpStatusCode.OK, await decided.Content.ReadAsStringAsync());

            var use = (await WithDbAsync(db => db.ApprovalDelegationUses.AsNoTracking()
                .Where(entry => entry.ApprovalDelegationId == delegationId).ToListAsync())).Should().ContainSingle().Subject;
            use.Source.Should().Be(PendingApprovalSources.Quote);
            use.Action.Should().Be(ApprovalDelegationActions.Approve);
            (await QuoteRowAsync(waiting)).Status.Should().Be(QuoteStatus.Approved);
            (await CurrentListAsync()).Should().NotContain(entry =>
                entry.Source == PendingApprovalSources.Quote && entry.Id == waiting.RecordId);
        }
        finally
        {
            await RevokeAsync(delegationId);
        }
    }

    /// <summary>
    /// A colleague who also owns the quote may not decide it for the away head: the quote is not in their list,
    /// and calling the endpoint runs as themselves, so they are refused and nothing is recorded as "duyệt thay".
    /// </summary>
    [Fact]
    public async Task QuoteDelegate_WhoOwnsTheQuote_NeitherSeesItNorDecidesItForTheAwayApprover()
    {
        var waiting = await QuoteAsync();
        var (delegatorId, standIn) = await StandInAsync("DEPT_HEAD:CRM");
        await WithDbAsync(async db =>
        {
            (await db.Quotes.SingleAsync(item => item.Id == waiting.RecordId)).OwnerUserId = standIn.Id;
            await db.SaveChangesAsync();
        });
        var delegationId = await DelegateAsync(delegatorId, standIn.Id, sources: null);
        try
        {
            await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsync(c, standIn.Phone, TestDataSeeder.DefaultPassword));
            (await CurrentListAsync()).Should().NotContain(entry =>
                entry.Source == PendingApprovalSources.Quote && entry.Id == waiting.RecordId);

            foreach (var (action, body) in new (string, object)[]
            {
                ("approve", new { note = "Duyệt thay." }),
                ("reject-internal", new { note = "Trả lại thay." }),
            })
            {
                using var refused = await SendCurrentAsync(HttpMethod.Post, $"/api/quotes/{waiting.RecordId}/{action}", body);
                refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
                (await ReadJsonAsync(refused)).GetProperty("code").GetString().Should().Be("QUOTE_APPROVAL_NOT_CHOSEN");
            }

            var quote = await QuoteRowAsync(waiting);
            quote.Status.Should().Be(QuoteStatus.PendingApproval);
            quote.ApprovalApproverUserId.Should().Be(delegatorId);
            quote.ApprovalStepIndex.Should().Be(0);
            (await WithDbAsync(db => db.ApprovalDelegationUses.CountAsync(entry => entry.ApprovalDelegationId == delegationId)))
                .Should().Be(0, "nothing was decided on the head's behalf");
            (await SeesAsync("DEPT_HEAD:CRM", waiting)).Should().BeTrue("the head still has it to decide");
        }
        finally
        {
            await RevokeAsync(delegationId);
        }
    }

    // ---- Contract review: the reviewer whose turn it is, never the sender or the owner ----

    private async Task<Waiting> ContractReviewAsync()
    {
        var (contractId, version) = await WithDbAsync(async db =>
        {
            var customer = await PendingApprovalFixture.CustomerAsync(db);
            var author = await PendingApprovalFixture.UserIdAsync(db, "SALE");
            var reviewer = await PendingApprovalFixture.UserIdAsync(db, "LEGAL_OFFICER");
            var step = new QuoteApprovalStep(1, "Pháp chế kiểm tra", new NihomeBackend.Models.Rbac.ApproverRule(["LEGAL_OFFICER"], []).Key, 24, reviewer, "Pháp chế",
                DateTime.UtcNow, null);
            var contract = new Contract
            {
                ContractNumber = PendingApprovalFixture.Unique("HD-PA"),
                CustomerId = customer.Id,
                Direction = ContractDirection.Upstream,
                Type = ContractType.DesignAndBuild,
                Status = ContractStatus.UnderReview,
                Value = 2_000_000_000m,
                OwnerUserId = author,
                ReviewSubmittedByUserId = author,
                ReviewStepsJson = QuoteApprovalChain.Write([step]),
                ReviewStepIndex = 0,
            };
            db.Contracts.Add(contract);
            await db.SaveChangesAsync();
            return (contract.Id, Convert.ToBase64String(contract.RowVersion));
        });
        return new(PendingApprovalSources.ContractReview, contractId, "LEGAL_OFFICER", "SALE", $"/api/contracts/{contractId}/review/reject",
            new { rowVersion = version, note = "Điều khoản bảo hành chưa đúng mẫu." });
    }

    // ---- Opportunity assessment (Cổng 1): the reviewer whose turn it is, never the sender or the owner ----

    private async Task<Waiting> OpportunityAssessmentAsync()
    {
        var (opportunityId, version) = await WithDbAsync(async db =>
        {
            var customer = await PendingApprovalFixture.CustomerAsync(db);
            var author = await PendingApprovalFixture.UserIdAsync(db, "SALE");
            var reviewer = await PendingApprovalFixture.UserIdAsync(db, "DEPT_HEAD:CRM");
            var opportunity = new Opportunity
            {
                Name = "Nhà xưởng Tân Uyên",
                CustomerId = customer.Id,
                OwnerUserId = author,
                Stage = OpportunityStage.Qualification,
            };
            db.Opportunities.Add(opportunity);
            await db.SaveChangesAsync();
            var step = new QuoteApprovalStep(1, "Trưởng bộ phận Kinh doanh kiểm tra", NihomeBackend.Models.Rbac.DefaultApproverRules.CrmHead.Key, 24, reviewer,
                "Trưởng bộ phận Kinh doanh", DateTime.UtcNow, null);
            var assessment = new OpportunityAssessment
            {
                OpportunityId = opportunity.Id,
                Status = OpportunityAssessmentStatus.PendingApproval,
                SubmittedByUserId = author,
                StepsJson = QuoteApprovalChain.Write([step]),
                StepIndex = 0,
            };
            db.OpportunityAssessments.Add(assessment);
            await db.SaveChangesAsync();
            return (opportunity.Id, Convert.ToBase64String(assessment.RowVersion));
        });
        return new(PendingApprovalSources.OpportunityAssessment, opportunityId, "DEPT_HEAD:CRM", "SALE",
            $"/api/opportunities/{opportunityId}/assessment/return",
            new { rowVersion = version, note = "Bổ sung biên bản khảo sát hiện trường." });
    }

    // ---- Tender stage: the person asked to approve finishing the stage, never the sender or the preparer ----

    private async Task<Waiting> TenderStageAsync()
    {
        var (tenderId, version) = await WithDbAsync(async db =>
        {
            // The test seeder does not load workflows; the stage's approver role comes from this one (the shipped default).
            if (!await db.WorkflowConfigs.AnyAsync(item => item.Module == TenderStageFlow.Module && item.Action == TenderStageFlow.Action))
                db.WorkflowConfigs.Add(new WorkflowConfig
                {
                    Module = TenderStageFlow.Module,
                    Action = TenderStageFlow.Action,
                    Name = "Duyệt chuyển bước gói thầu",
                    StepsJson = """[{"order":1,"name":"Duyệt hoàn tất Nhận thông tin","approverRoles":["DEPT_HEAD:CRM"],"approverRoleGroups":[],"slaHours":24}]""",
                });
            var customer = await PendingApprovalFixture.CustomerAsync(db);
            var preparer = await PendingApprovalFixture.UserIdAsync(db, "TENDER_QS");
            var approver = await PendingApprovalFixture.UserIdAsync(db, "DEPT_HEAD:CRM");
            var tender = new Tender
            {
                Code = PendingApprovalFixture.Unique("TD-PA"),
                Name = "Gói thầu nhà máy Hưng Phát",
                CustomerId = customer.Id,
                InvitationReceivedByUserId = preparer,
                SubmissionDeadline = DateTime.UtcNow.AddDays(20),
                PreparerUserId = preparer,
                Stage = TenderStage.Received,
                StageApproverUserId = approver,
                StageRequestedByUserId = preparer,
                StageRequestedAt = DateTime.UtcNow,
            };
            db.Tenders.Add(tender);
            await db.SaveChangesAsync();
            return (tender.Id, Convert.ToBase64String(tender.RowVersion));
        });
        return new(PendingApprovalSources.TenderStage, tenderId, "DEPT_HEAD:CRM", "TENDER_QS", $"/api/tenders/{tenderId}/stage-approval/return",
            new { rowVersion = version, note = "Kế hoạch chưa phân công phòng Thiết kế." });
    }

    // ---- Contract appendix: holders of the contract approve right, never the sender ----

    private async Task<Waiting> ContractAppendixAsync()
    {
        var (contractId, appendixId) = await WithDbAsync(async db =>
        {
            var customer = await PendingApprovalFixture.CustomerAsync(db);
            var author = await PendingApprovalFixture.UserIdAsync(db, "SALE");
            var contract = new Contract
            {
                ContractNumber = PendingApprovalFixture.Unique("HD-PA"),
                CustomerId = customer.Id,
                Direction = ContractDirection.Upstream,
                Type = ContractType.DesignAndBuild,
                Status = ContractStatus.Signed,
                Value = 2_000_000_000m,
                OwnerUserId = author,
            };
            db.Contracts.Add(contract);
            await db.SaveChangesAsync();
            var appendix = new ContractAppendix
            {
                ContractId = contract.Id,
                VoNumber = 1,
                Title = "Bổ sung hạng mục sân bãi",
                Reason = "Chủ đầu tư yêu cầu thêm sân bãi",
                ValueDelta = 150_000_000m,
                Status = ContractAppendixStatus.Submitted,
                SubmittedAt = DateTime.UtcNow,
                SubmittedByUserId = author,
            };
            db.ContractAppendices.Add(appendix);
            await db.SaveChangesAsync();
            return (contract.Id, appendix.Id);
        });
        return new(PendingApprovalSources.ContractAppendix, appendixId, "DEPT_HEAD:CRM", "SALE", $"/api/contracts/{contractId}/appendices/{appendixId}/reject",
            new { note = "Giá trị phụ lục chưa có biên bản xác nhận khối lượng." });
    }

    [Fact]
    public async Task ATenderStage_LeavesTheListOfAnApproverWhoNoLongerHoldsTheStageRole()
    {
        var waiting = await TenderStageAsync();
        await WithDbAsync(async db =>
        {
            var sale = await PendingApprovalFixture.UserIdAsync(db, "SALE");
            (await db.Tenders.SingleAsync(x => x.Id == waiting.RecordId)).StageApproverUserId = sale;
            await db.SaveChangesAsync();
        });

        (await SeesAsync("SALE", waiting)).Should().BeFalse("the approve action would refuse them");
    }

    [Fact]
    public async Task AVariationOrderAboveLimitB_IsForTheBoardOnly_NotTheProjectManager()
    {
        var waiting = await VariationOrderAsync(VariationOrderStatus.Checked, requiresBoard: true);

        (await SeesAsync("BGD", waiting with { ApproverRole = "BGD" })).Should().BeTrue("BGĐ decides above limit B");
        (await SeesAsync("PM", waiting)).Should().BeFalse("the PM decides only within limit B");
    }

    [Fact]
    public async Task AVariationOrderAboveLimitB_IsNotForThePmsDelegateEither()
    {
        var waiting = await VariationOrderAsync(VariationOrderStatus.Checked, requiresBoard: true);
        var (delegatorId, standIn) = await StandInAsync("PM");
        var delegationId = await DelegateAsync(delegatorId, standIn.Id, sources: null);
        try
        {
            await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsync(c, standIn.Phone, TestDataSeeder.DefaultPassword));
            (await CurrentListAsync()).Should().NotContain(entry => entry.Source == waiting.Source && entry.Id == waiting.RecordId,
                "the delegate decides only what the PM decides: within limit B");
            using (var refused = await SendCurrentAsync(HttpMethod.Post, waiting.DecideUrl, waiting.DecideBody))
                refused.StatusCode.Should().Be(HttpStatusCode.NotFound);
            (await WithDbAsync(db => db.VariationOrders.AsNoTracking().SingleAsync(order => order.Id == waiting.RecordId)))
                .Status.Should().Be(VariationOrderStatus.Checked);
        }
        finally
        {
            await RevokeAsync(delegationId);
        }
    }

    // ---- Material request and BOQ revision: the project's PM or BGĐ, never the person who made it ----

    private async Task<(HttpStatusCode Status, string Body)> TryDecideAsync(string role, string url, object body)
    {
        using var response = await SendAsync(role, HttpMethod.Post, url, body);
        return (response.StatusCode, await response.Content.ReadAsStringAsync());
    }

    /// <summary>The detail read tells the page whether to show Phê duyệt / Từ chối.</summary>
    private async Task<bool> DetailSaysCanDecideAsync(string role, string decisionUrl)
    {
        using var response = await SendAsync(role, HttpMethod.Get, decisionUrl[..^"/decision".Length], null);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return (await ReadJsonAsync(response)).GetProperty("canDecide").GetBoolean();
    }

    private static string MaterialRequestDecisionUrl(int projectId, int requestId) =>
        $"/api/operational-projects/{projectId}/procurement/material-requests/{requestId}/decision";

    private static string BoqDecisionUrl(int projectId, int revisionId) =>
        $"/api/operational-projects/{projectId}/procurement/boq-revisions/{revisionId}/decision";

    private Task<(int ProjectId, string RowVersion)> MaterialRequestStateAsync(int requestId) => WithDbAsync(async db =>
    {
        var request = await db.MaterialRequests.AsNoTracking().SingleAsync(x => x.Id == requestId);
        return (request.OperationalProjectId, Convert.ToBase64String(request.RowVersion));
    });

    private Task<(int ProjectId, string RowVersion)> BoqStateAsync(int revisionId) => WithDbAsync(async db =>
    {
        var revision = await db.ProjectBoqRevisions.AsNoTracking().SingleAsync(x => x.Id == revisionId);
        return (revision.OperationalProjectId, Convert.ToBase64String(revision.RowVersion));
    });

    [Fact]
    public async Task AMaterialRequest_IsRefusedWithoutTheRightAndForItsAuthor_AndBgdMayDecideIt()
    {
        var waiting = await MaterialRequestAsync();
        var (projectId, version) = await MaterialRequestStateAsync(waiting.RecordId);
        var reject = new { approved = false, reason = "Khối lượng vượt kế hoạch tuần.", rowVersion = version };

        var other = await TryDecideAsync("DEPT_HEAD:PROCUREMENT", MaterialRequestDecisionUrl(projectId, waiting.RecordId), reject);
        other.Status.Should().Be(HttpStatusCode.BadRequest, other.Body);
        other.Body.Should().Contain("PROJECT_RECORD_PM_OR_BOARD_ONLY", "they may approve requests, but not on this project");

        (await SeesAsync("BGD", waiting)).Should().BeTrue("BGĐ may decide a material request of any project");
        // Admin holds every permission, the board's right included (owner decision 2026-12-13).
        (await DetailSaysCanDecideAsync("ADMIN", MaterialRequestDecisionUrl(projectId, waiting.RecordId))).Should().BeTrue();
        (await DetailSaysCanDecideAsync("BGD", MaterialRequestDecisionUrl(projectId, waiting.RecordId))).Should().BeTrue();

        await SelfSendAsync(waiting);
        var author = await TryDecideAsync("PM", MaterialRequestDecisionUrl(projectId, waiting.RecordId), reject);
        author.Status.Should().Be(HttpStatusCode.BadRequest, author.Body);
        author.Body.Should().Contain("PROJECT_RECORD_AUTHOR_CANNOT_DECIDE", "the PM made this request themselves");
        (await DetailSaysCanDecideAsync("PM", MaterialRequestDecisionUrl(projectId, waiting.RecordId))).Should().BeFalse();

        (_, version) = await MaterialRequestStateAsync(waiting.RecordId);
        await DecideAsync("BGD", MaterialRequestDecisionUrl(projectId, waiting.RecordId), reject with { rowVersion = version });
        (await WithDbAsync(db => db.MaterialRequests.AsNoTracking().SingleAsync(x => x.Id == waiting.RecordId)))
            .Status.Should().Be(MaterialRequestStatus.Rejected);
    }

    [Fact]
    public async Task AProjectBoqRevision_IsRefusedWithoutTheRightAndForItsAuthor_AndBgdMayDecideIt()
    {
        var waiting = await BoqRevisionAsync();
        var (projectId, version) = await BoqStateAsync(waiting.RecordId);
        var reject = new { approved = false, reason = "Thiếu đơn giá hạng mục móng.", rowVersion = version };


        (await SeesAsync("BGD", waiting)).Should().BeTrue("BGĐ may decide a BOQ revision of any project");
        (await DetailSaysCanDecideAsync("ADMIN", BoqDecisionUrl(projectId, waiting.RecordId))).Should().BeTrue();
        (await DetailSaysCanDecideAsync("BGD", BoqDecisionUrl(projectId, waiting.RecordId))).Should().BeTrue();

        var outsider = await TryDecideAsync("HR", BoqDecisionUrl(projectId, waiting.RecordId), reject);
        outsider.Status.Should().Be(HttpStatusCode.Forbidden, outsider.Body);

        await SelfSendAsync(waiting);
        var author = await TryDecideAsync("PM", BoqDecisionUrl(projectId, waiting.RecordId), reject);
        author.Status.Should().Be(HttpStatusCode.BadRequest, author.Body);
        author.Body.Should().Contain("PROJECT_RECORD_AUTHOR_CANNOT_DECIDE", "the PM prepared this BOQ themselves");
        (await DetailSaysCanDecideAsync("PM", BoqDecisionUrl(projectId, waiting.RecordId))).Should().BeFalse();

        (_, version) = await BoqStateAsync(waiting.RecordId);
        await DecideAsync("BGD", BoqDecisionUrl(projectId, waiting.RecordId), reject with { rowVersion = version });
        (await WithDbAsync(db => db.ProjectBoqRevisions.AsNoTracking().SingleAsync(x => x.Id == waiting.RecordId)))
            .Status.Should().Be(ProjectBoqRevisionStatus.Rejected);
    }

    [Fact]
    public async Task AContractAppendix_CannotBeApprovedOrRejectedByThePersonWhoSubmittedIt()
    {
        var waiting = await ContractAppendixAsync();
        await SelfSendAsync(waiting);
        var contractId = await WithDbAsync(db => db.ContractAppendices.AsNoTracking()
            .Where(x => x.Id == waiting.RecordId).Select(x => x.ContractId).SingleAsync());

        foreach (var (action, body) in new (string, object)[]
                 {
                     ("approve", new { note = "Đồng ý." }),
                     ("reject", new { note = "Thiếu biên bản xác nhận khối lượng." }),
                 })
        {
            var result = await TryDecideAsync(waiting.ApproverRole, $"/api/contracts/{contractId}/appendices/{waiting.RecordId}/{action}", body);
            result.Status.Should().Be(HttpStatusCode.BadRequest, result.Body);
            result.Body.Should().Contain("CONTRACT_APPENDIX_SUBMITTER_CANNOT_DECIDE");
        }
        (await WithDbAsync(db => db.ContractAppendices.AsNoTracking().SingleAsync(x => x.Id == waiting.RecordId)))
            .Status.Should().Be(ContractAppendixStatus.Submitted);
    }


    [Fact]
    public async Task AProjectBoqRevision_IsRefusedForThePmWhoSentIt_EvenWhenSomeoneElsePreparedIt()
    {
        var waiting = await BoqRevisionAsync();
        await WithDbAsync(async db =>
        {
            var revision = await db.ProjectBoqRevisions.SingleAsync(x => x.Id == waiting.RecordId);
            revision.PreparedByUserId = await PendingApprovalFixture.UserIdAsync(db, "PROCUREMENT");
            revision.SubmittedByUserId = await PendingApprovalFixture.UserIdAsync(db, "PM");
            await db.SaveChangesAsync();
        });
        var (projectId, version) = await BoqStateAsync(waiting.RecordId);
        var reject = new { approved = false, reason = "Thiếu đơn giá hạng mục móng.", rowVersion = version };

        (await SeesAsync("PM", waiting)).Should().BeFalse("the PM sent this BOQ for approval");
        (await DetailSaysCanDecideAsync("PM", BoqDecisionUrl(projectId, waiting.RecordId))).Should().BeFalse();
        var sender = await TryDecideAsync("PM", BoqDecisionUrl(projectId, waiting.RecordId), reject);
        sender.Status.Should().Be(HttpStatusCode.BadRequest, sender.Body);
        sender.Body.Should().Contain("PROJECT_RECORD_AUTHOR_CANNOT_DECIDE");

        (await SeesAsync("BGD", waiting)).Should().BeTrue();
        await DecideAsync("BGD", BoqDecisionUrl(projectId, waiting.RecordId), reject);
        (await WithDbAsync(db => db.ProjectBoqRevisions.AsNoTracking().SingleAsync(x => x.Id == waiting.RecordId)))
            .Status.Should().Be(ProjectBoqRevisionStatus.Rejected);
    }

    private async Task<Waiting> BoqRevisionAsync()
    {
        var (projectId, revisionId, version) = await WithDbAsync(async db =>
        {
            var project = await PendingApprovalFixture.ProjectAsync(db, "PM");
            var author = await PendingApprovalFixture.UserIdAsync(db, "PROCUREMENT");
            var revision = new ProjectBoqRevision
            {
                OperationalProjectId = project.Id,
                RevisionNumber = 1,
                Status = ProjectBoqRevisionStatus.Submitted,
                PreparedByUserId = author,
                SubmittedByUserId = author,
                SubmittedAt = DateTime.UtcNow,
            };
            db.ProjectBoqRevisions.Add(revision);
            await db.SaveChangesAsync();
            return (project.Id, revision.Id, Convert.ToBase64String(revision.RowVersion));
        });
        return new(PendingApprovalSources.BoqRevision, revisionId, "PM", "PROCUREMENT", $"/api/operational-projects/{projectId}/procurement/boq-revisions/{revisionId}/decision",
            new { approved = false, reason = "Thiếu đơn giá hạng mục móng.", rowVersion = version });
    }

    private async Task<Waiting> MaterialRequestAsync()
    {
        var (projectId, requestId, version) = await WithDbAsync(async db =>
        {
            var project = await PendingApprovalFixture.ProjectAsync(db, "PM");
            var requester = await PendingApprovalFixture.UserIdAsync(db, "SITE_COMMANDER");
            var request = new MaterialRequest
            {
                OperationalProjectId = project.Id,
                Code = PendingApprovalFixture.Unique("MR-PA"),
                Status = MaterialRequestStatus.Submitted,
                SiteRequesterUserId = requester,
                ResponsibleSiteUserId = requester,
                AssignedProcurementUserId = await PendingApprovalFixture.UserIdAsync(db, "PROCUREMENT"),
                RequiredAt = DateTime.UtcNow.AddDays(7),
                SubmittedAt = DateTime.UtcNow,
            };
            db.MaterialRequests.Add(request);
            await db.SaveChangesAsync();
            return (project.Id, request.Id, Convert.ToBase64String(request.RowVersion));
        });
        return new(PendingApprovalSources.MaterialRequest, requestId, "PM", "SITE_COMMANDER", $"/api/operational-projects/{projectId}/procurement/material-requests/{requestId}/decision",
            new { approved = false, reason = "Khối lượng vượt kế hoạch tuần.", rowVersion = version });
    }

    private async Task<Waiting> QsBatchAsync()
    {
        const string checkerRole = "DEPT_HEAD:CONSTRUCTION";
        var batch = await SeedQsBatchAsync(checkerRole);
        return new(PendingApprovalSources.QsBatch, batch.Id, checkerRole, "SITE_QS", $"{QsBatchUrl(batch)}/cm-decision",
            new { approved = true, reason = "Verified the measured quantities", rowVersion = CrmConcurrency.Encode(batch.RowVersion) });
    }

    private Task<ConstructionQsBatch> SeedQsBatchAsync(string checkerRole, int? checkerId = null) => WithDbAsync(async db =>
    {
        var project = await PendingApprovalFixture.ProjectAsync(db);
        var pmId = project.ProjectManagerUserId!.Value;
        var authorId = await PendingApprovalFixture.UserIdAsync(db, "SITE_QS");
        var cmId = checkerId ?? await PendingApprovalFixture.UserIdAsync(db, checkerRole);
        var now = DateTime.UtcNow;
        var contract = new Contract
        {
            ContractNumber = PendingApprovalFixture.Unique("HD-PA"),
            CustomerId = project.CustomerId,
            OperationalProjectId = project.Id,
            Direction = ContractDirection.Upstream,
            Type = ContractType.Construction,
            Status = ContractStatus.Signed,
            Value = 1_000_000m,
        };
        db.Contracts.Add(contract);
        db.OperationalProjectMembers.AddRange(new[] { authorId, cmId }.Select(userId => new OperationalProjectMember
        {
            OperationalProjectId = project.Id,
            UserId = userId,
            Position = "Project team",
            StartedAt = now,
            CreatedByUserId = pmId,
            UpdatedByUserId = pmId,
        }));
        await db.SaveChangesAsync();
        var batch = new ConstructionQsBatch
        {
            OperationalProjectId = project.Id,
            ContractId = contract.Id,
            Code = PendingApprovalFixture.Unique("QS-PA"),
            Description = "Measured concrete quantities",
            Direction = ConstructionQsDirection.Upstream,
            Status = ConstructionReviewStatus.PendingCmReview,
            PeriodFrom = now.Date.AddDays(-7),
            PeriodTo = now.Date,
            CertifiedAmount = 10m,
            CreatedByUserId = authorId,
            LastEditedByUserId = authorId,
            SubmittedAt = now,
            Lines = [new() { ItemCode = "CONCRETE", Description = "Concrete", Unit = "m3", Quantity = 1m, UnitPrice = 10m, Amount = 10m }],
            ApprovalStepsJson = QuoteApprovalChain.Write([
                new(1, "Phòng CM kiểm tra", new ApproverRule([checkerRole], []).Key, 24, cmId, "CM reviewer", now, null),
                new(2, "PM duyệt", DefaultApproverRules.ProjectManager.Key, 48, pmId, "Project manager", null, null),
            ]),
        };
        db.ConstructionQsBatches.Add(batch);
        await db.SaveChangesAsync();
        return batch;
    });

    private static string QsBatchUrl(ConstructionQsBatch batch) =>
        $"/api/operational-projects/{batch.OperationalProjectId}/construction/qs-batches/{batch.Id}";

    // ---- Variation order: Phòng CM checks it, then the PM (within limit B) or BGĐ (above it) approves ----

    private async Task<Waiting> VariationOrderAsync(VariationOrderStatus status, bool requiresBoard)
    {
        var checkStep = status == VariationOrderStatus.Submitted;
        var (projectId, orderId, version) = await WithDbAsync(async db =>
        {
            var project = await PendingApprovalFixture.ProjectAsync(db, "PM");
            var preparer = await PendingApprovalFixture.UserIdAsync(db, "SITE_COMMANDER");
            var contract = new Contract
            {
                ContractNumber = PendingApprovalFixture.Unique("HD-PA"),
                CustomerId = project.CustomerId,
                Direction = ContractDirection.Upstream,
                Type = ContractType.DesignAndBuild,
                Status = ContractStatus.Signed,
                Value = 2_000_000_000m,
            };
            var boq = new ProjectBoqRevision
            {
                OperationalProjectId = project.Id,
                RevisionNumber = 1,
                Status = ProjectBoqRevisionStatus.Approved,
                PreparedByUserId = preparer,
            };
            db.Contracts.Add(contract);
            db.ProjectBoqRevisions.Add(boq);
            await db.SaveChangesAsync();
            var order = new VariationOrder
            {
                OperationalProjectId = project.Id,
                ContractId = contract.Id,
                SourceBoqRevisionId = boq.Id,
                Number = 1,
                Title = "Bổ sung móng cọc khu B",
                Reason = "Địa chất khác khảo sát",
                Status = status,
                TotalAmount = 120_000_000m,
                PreparedByUserId = preparer,
                SubmittedAt = DateTime.UtcNow,
                CheckedByUserId = checkStep ? null : await PendingApprovalFixture.UserIdAsync(db, "DEPT_HEAD:CONSTRUCTION"),
                CheckedAt = checkStep ? null : DateTime.UtcNow,
                RequiresBoardApproval = requiresBoard,
            };
            db.VariationOrders.Add(order);
            await db.SaveChangesAsync();
            return (project.Id, order.Id, Convert.ToBase64String(order.RowVersion));
        });
        var approver = checkStep ? "DEPT_HEAD:CONSTRUCTION" : requiresBoard ? "BGD" : "PM";
        var step = checkStep ? "cm-check" : "decision";
        return new(checkStep ? PendingApprovalSources.VariationOrderCheck : PendingApprovalSources.VariationOrder, orderId,
            approver, "SITE_COMMANDER", $"/api/operational-projects/{projectId}/construction/variation-orders/{orderId}/{step}",
            new { approved = false, reason = "Thiếu biên bản khảo sát địa chất.", rowVersion = version });
    }

    // ---- Schedules: the PM named on the CM baseline, the approver named on the master schedule revision ----

    private async Task<Waiting> ScheduleExtensionAsync()
    {
        var (projectId, requestId, version) = await WithDbAsync(async db =>
        {
            var project = await PendingApprovalFixture.ProjectAsync(db, "PM");
            var task = new ConstructionTask
            {
                OperationalProjectId = project.Id,
                TaskCode = PendingApprovalFixture.Unique("T-GH"),
                Name = "Đổ bê tông móng khu B",
                PlannedStart = new DateOnly(2027, 1, 1),
                PlannedEnd = new DateOnly(2027, 3, 1),
            };
            db.ConstructionTasks.Add(task);
            await db.SaveChangesAsync();
            var request = new ScheduleExtensionRequest
            {
                OperationalProjectId = project.Id,
                Number = 1,
                ConstructionTaskId = task.Id,
                ExtraDays = 5,
                Explanation = "Mưa kéo dài, không đổ bê tông được.",
                Status = ScheduleExtensionStatus.Submitted,
                RequestedByUserId = await PendingApprovalFixture.UserIdAsync(db, "SITE_COMMANDER"),
                ApproverUserId = await PendingApprovalFixture.UserIdAsync(db, "PM"),
                SubmittedAt = DateTime.UtcNow,
            };
            db.ScheduleExtensionRequests.Add(request);
            await db.SaveChangesAsync();
            return (project.Id, request.Id, Convert.ToBase64String(request.RowVersion));
        });
        return new(PendingApprovalSources.ScheduleExtension, requestId, "PM", "SITE_COMMANDER",
            $"/api/operational-projects/{projectId}/construction/schedule-extensions/{requestId}/decision",
            new { approved = false, note = "Thiếu biên bản hiện trường", rowVersion = version });
    }

    private async Task<Waiting> QuantityPlanAsync()
    {
        var (projectId, planId, version) = await WithDbAsync(async db =>
        {
            var project = await PendingApprovalFixture.ProjectAsync(db);
            var author = await PendingApprovalFixture.UserIdAsync(db, "DEPT_HEAD:CONSTRUCTION");
            var plan = new ConstructionQuantityPlan
            {
                OperationalProjectId = project.Id,
                Version = 1,
                Status = QuantityPlanStatus.PendingApproval,
                Reason = "Lập kế hoạch thi công",
                CreatedByUserId = author,
                EditorUserIds = author.ToString(),
                SubmittedByUserId = author,
                SubmittedAt = DateTime.UtcNow,
            };
            db.ConstructionQuantityPlans.Add(plan);
            await db.SaveChangesAsync();
            return (project.Id, plan.Id, CrmConcurrency.Encode(plan.RowVersion));
        });
        return new(PendingApprovalSources.QuantityPlan, planId, "PM", "DEPT_HEAD:CONSTRUCTION",
            $"/api/operational-projects/{projectId}/construction/quantity-plan/{planId}/decision",
            new { rowVersion = version, approve = false, note = "Bổ sung khối lượng móng." });
    }

    private async Task<Waiting> PreparationChangeAsync()
    {
        var change = await WithDbAsync(async db =>
        {
            var project = await PendingApprovalFixture.ProjectAsync(db);
            var row = new ConstructionPreparationChange
            {
                OperationalProjectId = project.Id,
                BasePreparation = new ConstructionPreparation
                {
                    OperationalProjectId = project.Id,
                    Status = ConstructionPreparationStatus.InConstruction
                },
                Reason = "Điều chỉnh hồ sơ BCH",
                RequestJson = "{}",
                ApproverUserId = project.ProjectManagerUserId!.Value,
                SubmittedByUserId = await PendingApprovalFixture.UserIdAsync(db, "DEPT_HEAD:CONSTRUCTION")
            };
            db.ConstructionPreparationChanges.Add(row);
            await db.SaveChangesAsync();
            return row;
        });
        var root = $"/api/operational-projects/{change.OperationalProjectId}/construction/preparation-changes";
        return new(PendingApprovalSources.CmPreparationChange, change.Id, "PM", "DEPT_HEAD:CONSTRUCTION",
            $"{root}/{change.Id}/decision",
            new { rowVersion = CrmConcurrency.Encode(change.RowVersion), approve = false, note = "Thiếu hồ sơ" });
    }

    private async Task<Waiting> CmScheduleAsync()
    {
        var (projectId, baselineId, version) = await WithDbAsync(async db =>
        {
            var project = await PendingApprovalFixture.ProjectAsync(db, "PM");
            var author = await PendingApprovalFixture.UserIdAsync(db, "DEPT_HEAD:CONSTRUCTION");
            var baseline = new CmScheduleBaseline
            {
                OperationalProjectId = project.Id,
                Version = 1,
                Status = "PendingApproval",
                ChangeReason = "Lập mốc tiến độ thi công ban đầu",
                SiteManagerUserId = await PendingApprovalFixture.UserIdAsync(db, "SITE_COMMANDER"),
                ApproverUserId = project.ProjectManagerUserId!.Value,
                CreatedByUserId = author,
            };
            db.CmScheduleBaselines.Add(baseline);
            await db.SaveChangesAsync();
            return (project.Id, baseline.Id, Convert.ToBase64String(baseline.RowVersion));
        });
        return new(PendingApprovalSources.CmSchedule, baselineId, "PM", "DEPT_HEAD:CONSTRUCTION", $"/api/operational-projects/{projectId}/construction/schedule/baselines/{baselineId}/decision",
            new { rowVersion = version, approve = false, note = "Thiếu hạng mục hoàn thiện khu B." });
    }

    private async Task<Waiting> ProjectScheduleAsync()
    {
        var (projectId, revisionId, version) = await WithDbAsync(async db =>
        {
            var project = await PendingApprovalFixture.ProjectAsync(db, "PM");
            var author = await PendingApprovalFixture.UserIdAsync(db, "SALE");
            var revision = new ProjectScheduleRevision
            {
                OperationalProjectId = project.Id,
                Version = 1,
                Status = ProjectScheduleRevisionStatus.PendingApproval,
                ApproverUserId = await PendingApprovalFixture.UserIdAsync(db, "DEPT_HEAD:CRM"),
                SubmittedAt = DateTime.UtcNow,
                SubmittedByUserId = author,
                CreatedByUserId = author,
            };
            db.ProjectScheduleRevisions.Add(revision);
            await db.SaveChangesAsync();
            return (project.Id, revision.Id, Convert.ToBase64String(revision.RowVersion));
        });
        return new(PendingApprovalSources.ProjectSchedule, revisionId, "DEPT_HEAD:CRM", "SALE", $"/api/operational-projects/{projectId}/master-schedule/revisions/{revisionId}/review",
            new { decision = "Reject", comment = "Mốc bàn giao mặt bằng chưa khớp hợp đồng.", rowVersion = version });
    }

    private async Task<Waiting> EquipmentTransferAsync()
    {
        var (transferId, version) = await WithDbAsync(async db =>
        {
            var sender = await PendingApprovalFixture.UserIdAsync(db, "WAREHOUSE");
            var project = await PendingApprovalFixture.ProjectAsync(db, "PM");
            var transfer = new EquipmentTransfer
            {
                Equipment = new Equipment
                {
                    Code = UniqueSlug("TB").ToUpperInvariant(),
                    Name = "Máy trộn bê tông",
                    HolderUserId = sender,
                    CreatedByUserId = sender,
                },
                ToProjectId = project.Id,
                ConfirmerUserId = await PendingApprovalFixture.UserIdAsync(db, "SITE_COMMANDER"),
                CreatedByUserId = sender,
            };
            db.EquipmentTransfers.Add(transfer);
            await db.SaveChangesAsync();
            return (transfer.Id, Convert.ToBase64String(transfer.RowVersion));
        });
        return new(PendingApprovalSources.EquipmentTransfer, transferId, "SITE_COMMANDER", "WAREHOUSE",
            $"/api/equipment/transfers/{transferId}/confirm", new { conditionOnReceipt = "Chạy tốt", rowVersion = version });
    }

    private async Task<Waiting> ProjectClosureAsync()
    {
        var (projectId, gateId, version) = await WithDbAsync(async db =>
        {
            var project = await PendingApprovalFixture.ProjectAsync(db, "PM");
            var gate = new ProjectClosureGate
            {
                OperationalProjectId = project.Id,
                Gate = ProjectClosureGateKind.HandoverSettlement,
                SubmittedByUserId = await PendingApprovalFixture.UserIdAsync(db, "PM"),
                ApproverUserId = await PendingApprovalFixture.UserIdAsync(db, "BGD"),
            };
            db.ProjectClosureGates.Add(gate);
            await db.SaveChangesAsync();
            return (project.Id, gate.Id, Convert.ToBase64String(gate.RowVersion));
        });
        return new(PendingApprovalSources.ProjectClosure, gateId, "BGD", "PM", $"/api/operational-projects/{projectId}/closure/{gateId}/decision",
            new { approve = false, note = "Thiếu biên bản nghiệm thu.", rowVersion = version });
    }

    private async Task<Waiting> HseFineAsync()
    {
        const string authorRole = "DEPT_HEAD:CONSTRUCTION";
        return await WithDbAsync(async db =>
        {
            var project = await PendingApprovalFixture.ProjectAsync(db);
            var author = await PendingApprovalFixture.UserIdAsync(db, authorRole);
            var reporter = await PendingApprovalFixture.UserIdAsync(db, "SITE_COMMANDER");
            var vendor = new Vendor
            {
                VendorCode = PendingApprovalFixture.Unique("NTP"),
                CompanyName = "Thầu phụ Hưng Phát",
                VendorType = VendorType.SubContractor,
                ApprovedAt = DateTime.UtcNow,
            };
            var document = new ProjectDocument
            {
                OperationalProjectId = project.Id,
                Category = ProjectDocumentCategory.Hse,
                OriginalFileName = "proof.pdf",
                LocalPath = $"/files/projects/{project.Id}/proof.pdf",
            };
            db.AddRange(vendor, document);
            await db.SaveChangesAsync();

            var violation = new HseViolation
            {
                OperationalProjectId = project.Id,
                Code = PendingApprovalFixture.Unique("HSE"),
                OfflineClientId = Guid.NewGuid().ToString(),
                RecordType = HseRecordType.Violation,
                Status = HseViolationStatus.Confirmed,
                OccurredAt = DateTime.UtcNow.AddDays(-1),
                Location = "Tower A",
                Category = "WorkingAtHeight",
                Description = "Missing edge protection",
                ResponsibleSiteUserId = reporter,
                CreatedByUserId = reporter,
                ReportedByUserId = reporter,
                ConfirmedByUserId = author,
                UpdatedByUserId = author,
                Evidences = [new HseViolationEvidence
                {
                    Kind = HseEvidenceKind.FineDocument,
                    ProjectDocumentId = document.Id,
                    Sha256 = new string('a', 64),
                    CreatedByUserId = author,
                }],
            };
            var contract = new Contract
            {
                ContractNumber = PendingApprovalFixture.Unique("HD"),
                OperationalProjectId = project.Id,
                CustomerId = project.CustomerId,
                VendorId = vendor.Id,
                Direction = ContractDirection.Downstream,
                Type = ContractType.Subcontract,
                Status = ContractStatus.Signed,
                SignedDate = DateTime.UtcNow.AddDays(-7),
                Value = 100_000m,
            };
            var fine = new HseFine
            {
                HseViolation = violation,
                Contract = contract,
                VendorId = vendor.Id,
                Currency = contract.Currency,
                PenaltyClause = "Điều 8",
                DeductionClause = "Điều 9",
                MaximumAmount = 500m,
                Amount = 300m,
                EvidenceDocumentId = document.Id,
                ProposedByUserId = author,
                Status = HseFineStatus.PendingApproval,
                ApproverUserId = project.ProjectManagerUserId,
                ApprovalRule = DefaultApproverRules.ProjectManager.Key,
                StepName = "Duyệt tiền phạt thầu phụ",
                SubmittedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow,
            };
            db.HseFines.Add(fine);
            await db.SaveChangesAsync();
            var url = $"/api/operational-projects/{project.Id}/hse-violations/{violation.Id}/fines";
            return new Waiting(PendingApprovalSources.HseFine, fine.Id, "PM", authorRole,
                $"{url}/{fine.Id}/decision",
                new { approved = true, rowVersion = Convert.ToBase64String(fine.RowVersion) });
        });
    }

    private async Task<Waiting> PaymentBatchAsync()
    {
        var (batchId, itemId, version) = await WithDbAsync(async db =>
        {
            var project = await PendingApprovalFixture.ProjectAsync(db, "PM");
            var accountant = await PendingApprovalFixture.UserIdAsync(db, "ACCOUNTANT");
            var customer = new Customer { Type = CustomerType.Company, Name = "Run Customer", SourceCode = "referral" };
            var vendor = new Vendor
            {
                ApprovedAt = DateTime.UtcNow,
                VendorCode = $"V-{Guid.NewGuid():N}"[..16],
                CompanyName = "Run Vendor",
                VendorType = VendorType.Supplier,
            };
            db.AddRange(customer, vendor);
            await db.SaveChangesAsync();
            var request = new PaymentRequest
            {
                Code = $"PAY-{Guid.NewGuid():N}"[..20],
                Contract = new Contract
                {
                    ContractNumber = $"HD-RUN-{Guid.NewGuid():N}"[..30],
                    CustomerId = customer.Id,
                    VendorId = vendor.Id,
                    OperationalProjectId = project.Id,
                    Direction = ContractDirection.Downstream,
                    Type = ContractType.Supply,
                    Status = ContractStatus.InProgress,
                    Value = 100_000m,
                },
                VendorId = vendor.Id,
                SupplierInvoiceNumber = $"INV-{Guid.NewGuid():N}"[..25],
                InvoiceDate = new DateOnly(2026, 8, 1),
                InvoiceAmount = 1000m,
                Status = PaymentRequestStatus.ReadyForApproval,
                ReceivedAt = DateTime.UtcNow,
                ValidatedAt = DateTime.UtcNow,
                ValidatedByUserId = accountant,
                AssignedAccountantUserId = accountant,
                CreatedByUserId = accountant,
            };
            db.PaymentRequests.Add(request);
            await db.SaveChangesAsync();
            var line = await PaymentRunFixture.LockAsync(db, request.Id,
                await PendingApprovalFixture.UserIdAsync(db, "BGD"));
            return (line.BatchId, line.ItemId, Convert.ToBase64String(request.RowVersion));
        });
        return new(PendingApprovalSources.PaymentBatch, batchId, "BGD", "ACCOUNTANT",
            $"/api/finance/payment-batches/{batchId}/items/{itemId}/decision",
            new { approved = false, reason = "Sai số tiền hóa đơn.", rowVersion = version });
    }

    // ---- Design: the approver of a submitted design task, and the people an internal review was sent to ----

    private static OperationalProjectMember DesignMember(int projectId, int designProjectId, int userId, int actorId, string position, ProjectTeamRoleCode role)
    {
        var member = new OperationalProjectMember
        {
            OperationalProjectId = projectId,
            DesignProjectId = designProjectId,
            UserId = userId,
            Position = position,
            StartedAt = DateTime.UtcNow.AddDays(-1),
            CreatedByUserId = actorId,
            UpdatedByUserId = actorId,
        };
        member.Roles.Add(new OperationalProjectMemberRole { RoleCode = role, Scope = ProjectRoleScope.Project, StartedAt = member.StartedAt });
        return member;
    }

    private async Task<Waiting> DesignTaskAsync()
    {
        var (projectId, taskId, version) = await WithDbAsync(async db =>
        {
            var manager = await PendingApprovalFixture.UserIdAsync(db, "DESIGN_MANAGER");
            var lead = await PendingApprovalFixture.UserIdAsync(db, "DEPT_HEAD:DESIGN");
            var architect = await PendingApprovalFixture.UserIdAsync(db, "ARCHITECT");
            var customer = await PendingApprovalFixture.CustomerAsync(db);
            var project = new OperationalProject
            {
                Code = PendingApprovalFixture.Unique("OP-PA"),
                Name = "Nhà máy Hưng Phát",
                CustomerId = customer.Id,
                ProjectManagerUserId = manager,
            };
            db.OperationalProjects.Add(project);
            await db.SaveChangesAsync();
            var design = new DesignProject
            {
                OperationalProjectId = project.Id,
                ProjectCode = PendingApprovalFixture.Unique("DP-PA"),
                Name = "Thiết kế nhà máy Hưng Phát",
                CustomerId = customer.Id,
                ProjectManagerUserId = manager,
                DesignLeadUserId = lead,
                CurrentStage = DesignProjectStage.Concept,
            };
            db.DesignProjects.Add(design);
            await db.SaveChangesAsync();
            var assignee = DesignMember(project.Id, design.Id, architect, manager, "Kiến trúc sư", ProjectTeamRoleCode.Architect);
            var approver = DesignMember(project.Id, design.Id, lead, manager, "Design Lead", ProjectTeamRoleCode.DesignLead);
            db.OperationalProjectMembers.AddRange(assignee, approver);
            await db.SaveChangesAsync();
            var phase = new DesignSchedulePhase
            {
                OperationalProjectId = project.Id,
                DesignProjectId = design.Id,
                Code = DesignSchedulePhaseCode.Concept,
                PlannedStart = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-7)),
                PlannedEnd = DateOnly.FromDateTime(DateTime.UtcNow),
                Status = DesignScheduleStatus.InProgress,
                ProgressPercent = 100,
                Weight = 100,
                CreatedByUserId = manager,
                UpdatedByUserId = manager,
            };
            db.DesignSchedulePhases.Add(phase);
            await db.SaveChangesAsync();
            var task = new DesignScheduleTask
            {
                OperationalProjectId = project.Id,
                DesignProjectId = design.Id,
                PhaseId = phase.Id,
                Code = "CON-ARC-001",
                Name = "Hoàn thiện Concept kiến trúc",
                DepartmentCode = "DESIGN",
                AssigneeMemberId = assignee.Id,
                ApproverMemberId = approver.Id,
                PlannedStart = phase.PlannedStart,
                PlannedEnd = phase.PlannedEnd,
                ActualEnd = phase.PlannedEnd,
                Status = DesignScheduleStatus.Completed,
                ApprovalStatus = DesignTaskApprovalStatus.Pending,
                SubmittedAt = DateTime.UtcNow,
                SubmittedByUserId = architect,
                ProgressPercent = 100,
                Weight = 100,
                CreatedByUserId = manager,
                UpdatedByUserId = manager,
            };
            db.DesignScheduleTasks.Add(task);
            await db.SaveChangesAsync();
            return (project.Id, task.Id, Convert.ToBase64String(task.RowVersion));
        });
        return new(PendingApprovalSources.DesignTask, taskId, "DEPT_HEAD:DESIGN", "ARCHITECT", $"/api/operational-projects/{projectId}/design-schedule/tasks/{taskId}/review",
            new { decision = "Reject", comment = "Cập nhật lại kích thước trục A-3.", rowVersion = version });
    }

    // ---- IFC release: the Chủ nhiệm or PM whose turn it is, never the person who made or sent it ----

    private async Task<Waiting> IfcReleaseAsync()
    {
        var releaseId = 0;
        var version = await WithDbAsync(async db =>
        {
            var chuNhiem = await PendingApprovalFixture.UserIdAsync(db, "DESIGN_MANAGER");
            var projectManager = await PendingApprovalFixture.UserIdAsync(db, "PM");
            var author = await PendingApprovalFixture.UserIdAsync(db, "DEPT_HEAD:DESIGN");
            var project = await PendingApprovalFixture.ProjectAsync(db);
            var design = new DesignProject
            {
                OperationalProjectId = project.Id,
                ProjectCode = PendingApprovalFixture.Unique("DP-PA"),
                Name = "Thiết kế nhà máy Hưng Phát",
                CustomerId = project.CustomerId,
                ProjectManagerUserId = chuNhiem,
                CurrentStage = DesignProjectStage.ShopDrawing,
            };
            db.DesignProjects.Add(design);
            await db.SaveChangesAsync();
            var now = DateTime.UtcNow;
            var steps = new[]
            {
                new QuoteApprovalStep(1, "Chủ nhiệm kiểm tra", NihomeBackend.Models.Rbac.DefaultApproverRules.DesignManager.Key, 24, chuNhiem, "Chủ nhiệm", now, null),
                new QuoteApprovalStep(2, "PM phê duyệt", NihomeBackend.Models.Rbac.DefaultApproverRules.ProjectManager.Key, 24, projectManager, "PM", null, null),
            };
            var release = new IfcRelease
            {
                DesignProjectId = design.Id,
                ReleaseNumber = PendingApprovalFixture.Unique("IFC-PA"),
                Title = "Phát hành bản vẽ IFC nhà xưởng Hưng Phát",
                Status = IfcReleaseStatus.PendingCheck,
                ApprovalStepsJson = QuoteApprovalChain.Write(steps),
                ApprovalStepIndex = 0,
                CreatedByUserId = author,
                SubmittedByUserId = author,
                SubmittedAt = now,
            };
            db.IfcReleases.Add(release);
            await db.SaveChangesAsync();
            releaseId = release.Id;
            return Convert.ToBase64String(release.RowVersion);
        });
        return new(PendingApprovalSources.IfcRelease, releaseId, "DESIGN_MANAGER", "DEPT_HEAD:DESIGN", $"/api/ifc-releases/{releaseId}/return",
            new { rowVersion = version, reason = "Thiếu bản vẽ chi tiết móng trục A-3." });
    }

    private async Task<Waiting> DesignReviewAsync()
    {
        var (designId, reviewId, version) = await WithDbAsync(async db =>
        {
            var manager = await PendingApprovalFixture.UserIdAsync(db, "DESIGN_MANAGER");
            var recipient = await PendingApprovalFixture.UserIdAsync(db, "DEPT_HEAD:DESIGN");
            var project = await PendingApprovalFixture.ProjectAsync(db, "DESIGN_MANAGER");
            var customer = await db.Customers.SingleAsync(item => item.Id == project.CustomerId);
            var design = new DesignProject
            {
                OperationalProjectId = project.Id,
                ProjectCode = PendingApprovalFixture.Unique("DP-PA"),
                Name = "Thiết kế nhà máy Hưng Phát",
                CustomerId = customer.Id,
                ProjectManagerUserId = manager,
                CurrentStage = DesignProjectStage.Concept,
            };
            db.DesignProjects.Add(design);
            await db.SaveChangesAsync();
            var review = new DesignReview
            {
                DesignProjectId = design.Id,
                Stage = DesignReviewStage.Concept,
                RevisionNumber = 1,
                Title = "Review nội bộ Concept R01",
                Status = DesignReviewStatus.InternalReview,
                DesignManagerUserId = manager,
                InternalSubmittedAt = DateTime.UtcNow,
                CreatedByUserId = manager,
                UpdatedByUserId = manager,
                Recipients = [new DesignReviewRecipient { UserId = recipient }],
            };
            db.DesignReviews.Add(review);
            await db.SaveChangesAsync();
            return (design.Id, review.Id, Convert.ToBase64String(review.RowVersion));
        });
        return new(PendingApprovalSources.DesignReview, reviewId, "DEPT_HEAD:DESIGN", "DESIGN_MANAGER", $"/api/design-projects/{designId}/reviews/{reviewId}/return-internal",
            new { reason = "Cần bổ sung mặt cắt A-A.", rowVersion = version }, DecideRole: "DESIGN_MANAGER");
    }

    // ---- Work package records: the approver the sender chose, never the person who made the record ----

    private static async Task<DepartmentWorkPackage> PackageAsync(AppDbContext db, WorkPackagePurpose purpose, string leadRole,
        string creatorRole, WorkPackageStatus status = WorkPackageStatus.Active)
    {
        var project = await PendingApprovalFixture.ProjectAsync(db);
        var lead = await PendingApprovalFixture.UserIdAsync(db, leadRole);
        var creator = await PendingApprovalFixture.UserIdAsync(db, creatorRole);
        var package = new DepartmentWorkPackage
        {
            Code = PendingApprovalFixture.Unique("WP-PA"),
            Kind = WorkPackageKind.Project,
            Purpose = purpose,
            Name = "Hồ sơ giá đầu vào nhà xưởng Hưng Phát",
            OperationalProjectId = project.Id,
            DepartmentRoleGroupId = await PendingApprovalFixture.DepartmentIdAsync(db, leadRole),
            LeadUserId = lead,
            Status = status,
            CreatedByUserId = creator,
            UpdatedByUserId = creator,
        };
        db.DepartmentWorkPackages.Add(package);
        await db.SaveChangesAsync();
        return package;
    }

    private async Task<Waiting> InputPriceOfferAsync()
    {
        var (packageId, offerId, version) = await WithDbAsync(async db =>
        {
            var package = await PackageAsync(db, WorkPackagePurpose.ProcurementInputPricing, "DEPT_HEAD:PROCUREMENT", "PROCUREMENT");
            var creator = await PendingApprovalFixture.UserIdAsync(db, "PROCUREMENT");
            var vendor = new Vendor { ApprovedAt = DateTime.UtcNow, VendorCode = PendingApprovalFixture.Unique("NCC"), CompanyName = "Thép Hòa Phát Dung Quất", CreatedByUserId = creator };
            db.Vendors.Add(vendor);
            await db.SaveChangesAsync();
            var offer = new ProcurementInputPriceOffer
            {
                WorkPackageId = package.Id,
                VendorId = vendor.Id,
                SupplierReference = "BG-2026-118",
                ValidUntil = DateTime.UtcNow.AddDays(30),
                Status = InputPriceOfferStatus.Submitted,
                SubmittedAt = DateTime.UtcNow,
                ApprovalApproverUserId = package.LeadUserId,
                CreatedByUserId = creator,
                UpdatedByUserId = creator,
            };
            db.ProcurementInputPriceOffers.Add(offer);
            await db.SaveChangesAsync();
            return (package.Id, offer.Id, Convert.ToBase64String(offer.RowVersion));
        });
        return new(PendingApprovalSources.InputPriceOffer, offerId, "DEPT_HEAD:PROCUREMENT", "PROCUREMENT", $"/api/work-packages/{packageId}/input-price-offers/{offerId}/decision",
            new { approved = false, reason = "Đơn giá thép cao hơn bảng giá quý này.", rowVersion = version });
    }

    private async Task<Waiting> FinanceReviewAsync()
    {
        var (packageId, reviewId, version) = await WithDbAsync(async db =>
        {
            var package = await PackageAsync(db, WorkPackagePurpose.FinanceCommercialReview, "DEPT_HEAD:CRM", "ACCOUNTANT");
            var creator = await PendingApprovalFixture.UserIdAsync(db, "ACCOUNTANT");
            var approver = await PendingApprovalFixture.UserIdAsync(db, "PM");
            var review = new DepartmentFinanceReview
            {
                WorkPackageId = package.Id,
                Status = FinanceReviewStatus.Submitted,
                SubmittedAt = DateTime.UtcNow,
                ApprovalApproverUserId = approver,
                CreatedByUserId = creator,
                UpdatedByUserId = creator,
            };
            db.DepartmentFinanceReviews.Add(review);
            await db.SaveChangesAsync();
            return (package.Id, review.Id, Convert.ToBase64String(review.RowVersion));
        });
        return new(PendingApprovalSources.FinanceReview, reviewId, "PM", "ACCOUNTANT", $"/api/work-packages/{packageId}/finance-review/decision",
            new { approved = false, reason = "Điều khoản thanh toán chưa khớp hợp đồng.", rowVersion = version });
    }

    private async Task<Waiting> WorkPackageBoqAsync()
    {
        var (packageId, revisionId, version) = await WithDbAsync(async db =>
        {
            var package = await PackageAsync(db, WorkPackagePurpose.ProcurementInputPricing, "DEPT_HEAD:PROCUREMENT", "PROCUREMENT");
            var creator = await PendingApprovalFixture.UserIdAsync(db, "PROCUREMENT");
            var revision = new ProjectBoqRevision
            {
                OperationalProjectId = package.OperationalProjectId!.Value,
                SourceWorkPackageId = package.Id,
                RevisionNumber = 1,
                Status = ProjectBoqRevisionStatus.Submitted,
                PreparedByUserId = creator,
                SubmittedByUserId = creator,
                SubmittedAt = DateTime.UtcNow,
                ApprovalApproverUserId = package.LeadUserId,
            };
            db.ProjectBoqRevisions.Add(revision);
            await db.SaveChangesAsync();
            return (package.Id, revision.Id, Convert.ToBase64String(revision.RowVersion));
        });
        return new(PendingApprovalSources.WorkPackageBoq, revisionId, "DEPT_HEAD:PROCUREMENT", "PROCUREMENT", $"/api/work-packages/{packageId}/boq-workbooks/{revisionId}/decision",
            new { approved = false, reason = "Thiếu khối lượng hạng mục móng.", rowVersion = version });
    }

    // ---- Task confirmation: the assigner confirms a completed task, never the assignee ----

    private async Task<Waiting> TaskConfirmationAsync()
    {
        var (packageId, taskId, version) = await WithDbAsync(async db =>
        {
            var package = await PackageAsync(db, WorkPackagePurpose.General, "DEPT_HEAD:DESIGN", "DEPT_HEAD:DESIGN");
            var assignee = await PendingApprovalFixture.UserIdAsync(db, "ARCHITECT");
            var task = new DepartmentWorkTask
            {
                WorkPackageId = package.Id,
                WbsCode = "1.1",
                Title = "Soát bản vẽ mặt bằng tầng 2",
                DepartmentRoleGroupId = package.DepartmentRoleGroupId,
                AssigneeUserId = assignee,
                Status = WorkTaskStatus.Completed,
                ProgressPercent = 100,
                PlannedStart = DateTime.UtcNow.AddDays(-5),
                PlannedEnd = DateTime.UtcNow.AddDays(-1),
                CompletedAt = DateTime.UtcNow,
                CreatedByUserId = package.LeadUserId,
                UpdatedByUserId = package.LeadUserId,
            };
            db.DepartmentWorkTasks.Add(task);
            await db.SaveChangesAsync();
            return (package.Id, task.Id, Convert.ToBase64String(task.RowVersion));
        });
        return new(PendingApprovalSources.TaskConfirmation, taskId, "DEPT_HEAD:DESIGN", "ARCHITECT", $"/api/work-packages/{packageId}/tasks/{taskId}/verify",
            new { confirm = false, reason = "Thiếu bản vẽ mặt đứng.", rowVersion = version });
    }
}
