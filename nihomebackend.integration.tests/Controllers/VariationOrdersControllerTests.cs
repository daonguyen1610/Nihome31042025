using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Services;

namespace NihomeBackend.IntegrationTests.Controllers;

/// <summary>NICON PH-05 / M-10 through the API, with the default role grants.</summary>
public sealed class VariationOrdersControllerTests(NihomeWebApplicationFactory factory) : IntegrationTestBase(factory)
{
    [Theory]
    [InlineData(OperationalProjectStatus.Cancelled, HttpStatusCode.OK)]
    [InlineData(OperationalProjectStatus.Completed, HttpStatusCode.BadRequest)]
    public async Task ClosedProject_StopsVoChecks_AndOnlyCancelledAllowsAReturn(
        OperationalProjectStatus status, HttpStatusCode returnStatus)
    {
        var fixture = await SeedAsync();
        var path = $"/api/operational-projects/{fixture.ProjectId}/construction/variation-orders";
        await LoginAsync("SITE_COMMANDER");
        var created = await ReadJsonAsync(await PostAsync(path, new
        {
            contractId = fixture.ContractId,
            title = "Mở rộng móng M3",
            reason = "CĐT yêu cầu tăng kích thước móng",
            lines = new[] { new { projectBoqLineId = fixture.LineId, quantityDelta = 4m } },
        }, HttpStatusCode.Created));
        var id = created.GetProperty("id").GetInt32();
        var submitted = await ReadJsonAsync(await PostAsync($"{path}/{id}/submit", new { rowVersion = Version(created) }));
        await WithDbAsync(async db =>
        {
            var project = await db.OperationalProjects.SingleAsync(x => x.Id == fixture.ProjectId);
            project.Status = status;
            await db.SaveChangesAsync();
        });
        await LoginAsync("PM");

        using var check = await PostAsync($"{path}/{id}/cm-check",
            new { approved = true, rowVersion = Version(submitted) }, HttpStatusCode.BadRequest);
        if (status == OperationalProjectStatus.Cancelled)
            (await ReadJsonAsync(check)).GetProperty("code").GetString().Should().Be("PROJECT_CANCELLED_RECORD_ACTION");
        using var sendBack = await PostAsync($"{path}/{id}/cm-check",
            new { approved = false, reason = "Kiểm tra lại khối lượng", rowVersion = Version(submitted) }, returnStatus);
        (await WithDbAsync(db => db.VariationOrders.Where(x => x.Id == id).Select(x => x.Status).SingleAsync()))
            .Should().Be(status == OperationalProjectStatus.Cancelled ? VariationOrderStatus.Returned : VariationOrderStatus.Submitted);
    }

    [Fact]
    public async Task SiteDraftsVo_CmChecks_BoardApprovesOverLimit_AndMaterialRequestLimitRises()
    {
        var fixture = await SeedAsync();
        var path = $"/api/operational-projects/{fixture.ProjectId}/construction/variation-orders";

        await LoginAsync("SITE_COMMANDER");
        var created = await ReadJsonAsync(await PostAsync(path, new
        {
            contractId = fixture.ContractId,
            title = "Mở rộng móng M3",
            reason = "CĐT yêu cầu tăng kích thước móng",
            lines = new object[] { new { projectBoqLineId = fixture.LineId, quantityDelta = 4m } },
        }, HttpStatusCode.Created));
        var id = created.GetProperty("id").GetInt32();
        var submitted = await ReadJsonAsync(await PostAsync($"{path}/{id}/submit",
            new { rowVersion = created.GetProperty("rowVersion").GetString() }));
        // The preparer cannot check their own VO; Phòng CM needs the cm-review grant.
        (await PostAsync($"{path}/{id}/cm-check", new { approved = true, rowVersion = Version(submitted) }, HttpStatusCode.Forbidden))
            .Dispose();

        await LoginAsync("PM");
        var checkedVo = await ReadJsonAsync(await PostAsync($"{path}/{id}/cm-check",
            new { approved = true, rowVersion = Version(submitted) }));
        checkedVo.GetProperty("requiresBoardApproval").GetBoolean().Should().BeTrue("no limit B is configured");
        // The checker may not also approve, and the PM may not approve above limit B.
        (await PostAsync($"{path}/{id}/decision", new { approved = true, rowVersion = Version(checkedVo) }, HttpStatusCode.BadRequest))
            .Dispose();

        await LoginAsync("BGD");
        var approved = await ReadJsonAsync(await PostAsync($"{path}/{id}/decision",
            new { approved = true, rowVersion = Version(checkedVo) }));
        approved.GetProperty("status").GetString().Should().Be("Approved");

        var revisionId = approved.GetProperty("resultBoqRevisionId").GetInt32();
        var state = await WithDbAsync(async db => new
        {
            Appendix = await db.ContractAppendices.AsNoTracking()
                .SingleAsync(x => x.Id == approved.GetProperty("contractAppendixId").GetInt32()),
            Quantity = await db.ProjectBoqLines.AsNoTracking()
                .Where(x => x.ProjectBoqRevisionId == revisionId && x.ItemCode == "CONCRETE")
                .Select(x => x.ApprovedQuantity).SingleAsync(),
        });
        // The appendix follows the contract approval; it is not approved by the VO.
        state.Appendix.Status.Should().Be(ContractAppendixStatus.Submitted);
        state.Appendix.ValueDelta.Should().Be(4_000_000m);
        state.Quantity.Should().Be(14m);
        // Each step emailed the next actor and told the preparer the result (issue #571, FR-036).
        var emails = await WithDbAsync(db => db.ApprovalEmails.AsNoTracking()
            .Where(x => x.RefEntityType == VariationOrderEmails.RefType && x.RefEntityId == id)
            .ToListAsync());
        var (preparer, pm, bgd) = (created.GetProperty("preparedByUserId").GetInt32(), checkedVo.GetProperty("checkedByUserId").GetInt32(),
            approved.GetProperty("approvedByUserId").GetInt32());
        var checkRequest = emails.Should().ContainSingle(x => x.TemplateCode == VariationOrderEmails.CheckRequested).Subject;
        checkRequest.ToUserId.Should().NotBe(preparer, "one email goes to the checkers, copying the preparer");
        (await WithDbAsync(db => UsersReachedAsync(db, [checkRequest]))).Should().Contain([pm, preparer]);
        var decisionRequest = emails.Should().ContainSingle(x => x.TemplateCode == VariationOrderEmails.DecisionRequested).Subject;
        var decisionReached = await WithDbAsync(db => UsersReachedAsync(db, [decisionRequest]));
        // The preparer already has the check result, so the request does not copy them.
        decisionReached.Should().Contain(bgd).And.NotContain(pm).And.NotContain(preparer);
        emails.Where(x => x.TemplateCode is VariationOrderEmails.Checked or VariationOrderEmails.Approved)
            .Select(x => x.ToUserId).Should().Equal(preparer, preparer);
        (await WithDbAsync(db => db.ApprovalEmails.AsNoTracking().AnyAsync(x =>
            x.RefEntityType == "ContractAppendix" && x.RefEntityId == state.Appendix.Id && x.TemplateCode == ContractAppendixEmails.Requested)))
            .Should().BeTrue("the appendix the VO wrote asks its approvers by email");
        // The VO's author sends the appendix, so BGĐ, who approved the VO, can still approve the appendix.
        state.Appendix.SubmittedByUserId.Should().Be(created.GetProperty("preparedByUserId").GetInt32());
        using (var appendixApproved = await PostAsync(
            $"/api/contracts/{fixture.ContractId}/appendices/{state.Appendix.Id}/approve", new { note = "Đồng ý phát sinh" }))
            (await ReadJsonAsync(appendixApproved)).GetProperty("status").GetString().Should().Be("Approved");

        await LoginAsync("SITE_COMMANDER");
        var references = await ReadJsonAsync(await Client.GetAsync($"{path}/references"));
        references.GetProperty("boqRevisionId").GetInt32().Should().Be(revisionId);
        // The site requests materials against the same new BOQ, so the blocked item is open again.
        var site = await ReadJsonAsync(await Client.GetAsync(
            $"/api/operational-projects/{fixture.ProjectId}/construction/resource-references"));
        var concrete = site.GetProperty("boqLines").EnumerateArray().Single();
        concrete.GetProperty("approvedQuantity").GetDecimal().Should().Be(14m);
    }

    // 007 FR-017: B is compared with the sum of absolute line amounts, and the branch of the CM check holds until a return.
    [Fact]
    public async Task OppositeLines_GoToTheBoard_AndTheStoredBranchHoldsUntilTheVoIsReturned()
    {
        var fixture = await SeedAsync();
        var path = $"/api/operational-projects/{fixture.ProjectId}/construction/variation-orders";
        async Task<bool> IsWaitingForAsync(string role, int recordId)
        {
            await LoginAsync(role);
            using var response = await Client.GetAsync("/api/my-work/approvals");
            return (await ReadJsonAsync(response)).GetProperty("items").EnumerateArray().Any(item =>
                item.GetProperty("source").GetString() == PendingApprovalSources.VariationOrder &&
                item.GetProperty("id").GetInt32() == recordId);
        }
        static void AssertAmounts(JsonElement vo, decimal limit, bool board)
        {
            vo.GetProperty("grossAbsoluteAmount").GetDecimal().Should().Be(10_000_000m);
            vo.GetProperty("totalAmount").GetDecimal().Should().Be(2_000_000m);
            vo.GetProperty("approvalLimit").GetDecimal().Should().Be(limit);
            vo.GetProperty("requiresBoardApproval").GetBoolean().Should().Be(board);
        }

        try
        {
            await SetLimitAsync(5_000_000m);
            await LoginAsync("SITE_COMMANDER");
            var created = await ReadJsonAsync(await PostAsync(path, new
            {
                contractId = fixture.ContractId,
                title = "Đổi móng sang rãnh thoát nước",
                reason = "CĐT đổi thiết kế hạ tầng",
                lines = new object[]
                {
                    new { projectBoqLineId = fixture.LineId, quantityDelta = -4m },
                    new { itemCode = "DRAIN", description = "Rãnh thoát nước", unit = "m", quantityDelta = 6m, unitPrice = 1_000_000m },
                },
            }, HttpStatusCode.Created));
            var id = created.GetProperty("id").GetInt32();
            var submitted = await ReadJsonAsync(await PostAsync($"{path}/{id}/submit", new { rowVersion = Version(created) }));
            await LoginAsync("DEPT_HEAD:CONSTRUCTION");
            var checkedVo = await ReadJsonAsync(await PostAsync($"{path}/{id}/cm-check",
                new { approved = true, rowVersion = Version(submitted) }));
            AssertAmounts(checkedVo, limit: 5_000_000m, board: true);

            await SetLimitAsync(50_000_000m);
            (await IsWaitingForAsync("BGD", id)).Should().BeTrue();
            (await IsWaitingForAsync("PM", id)).Should().BeFalse("the stored branch is above B");
            using (var refused = await PostAsync($"{path}/{id}/decision",
                new { approved = true, rowVersion = Version(checkedVo) }, HttpStatusCode.BadRequest))
            {
                var error = await ReadJsonAsync(refused);
                error.GetProperty("code").GetString().Should().Be("BOARD_APPROVAL_LIMIT_EXCEEDED");
                error.GetProperty("params").GetProperty("limitName").GetString().Should().Be("B");
            }

            await LoginAsync("BGD");
            var returned = await ReadJsonAsync(await PostAsync($"{path}/{id}/decision",
                new { approved = false, reason = "Gửi lại theo hạn mức mới", rowVersion = Version(checkedVo) }));
            await LoginAsync("SITE_COMMANDER");
            var resubmitted = await ReadJsonAsync(await PostAsync($"{path}/{id}/submit", new { rowVersion = Version(returned) }));
            await LoginAsync("DEPT_HEAD:CONSTRUCTION");
            var rechecked = await ReadJsonAsync(await PostAsync($"{path}/{id}/cm-check",
                new { approved = true, rowVersion = Version(resubmitted) }));
            AssertAmounts(rechecked, limit: 50_000_000m, board: false);

            (await IsWaitingForAsync("PM", id)).Should().BeTrue();
            var approved = await ReadJsonAsync(await PostAsync($"{path}/{id}/decision",
                new { approved = true, rowVersion = Version(rechecked) }));
            var appendixId = approved.GetProperty("contractAppendixId").GetInt32();
            (await WithDbAsync(db => db.ContractAppendices.AsNoTracking().SingleAsync(x => x.Id == appendixId)))
                .ValueDelta.Should().Be(2_000_000m, "the appendix keeps the signed net");
        }
        finally
        {
            // The class shares one database, and the other tests expect a blank B.
            await SetLimitAsync(null);
        }
    }

    // 007 FR-054: a VO sent before the price rule holds a stored zero; Phòng CM can only send it back.
    [Fact]
    public async Task AStoredZeroPrice_CannotPassTheCmCheck()
    {
        var fixture = await SeedAsync();
        var path = $"/api/operational-projects/{fixture.ProjectId}/construction/variation-orders";
        object Draft(decimal unitPrice) => new
        {
            contractId = fixture.ContractId,
            title = "Thêm rãnh thoát nước",
            reason = "Chủ đầu tư yêu cầu",
            lines = new[] { new { itemCode = "DRAIN", description = "Rãnh thoát nước", unit = "m", quantityDelta = 6m, unitPrice } },
        };
        await LoginAsync("SITE_COMMANDER");
        using (var tooSmall = await PostAsync(path, Draft(0.00001m), HttpStatusCode.BadRequest))
            (await ReadJsonAsync(tooSmall)).GetProperty("code").GetString().Should().Be("VO_NEW_ITEM_PRICE_REQUIRED");
        var created = await ReadJsonAsync(await PostAsync(path, Draft(1_000_000m), HttpStatusCode.Created));
        var id = created.GetProperty("id").GetInt32();
        var submitted = await ReadJsonAsync(await PostAsync($"{path}/{id}/submit", new { rowVersion = Version(created) }));
        await WithDbAsync(async db =>
        {
            var line = await db.Set<VariationOrderLine>().SingleAsync(x => x.VariationOrderId == id);
            line.UnitPrice = 0m;
            line.Amount = 0m;
            return await db.SaveChangesAsync();
        });

        await LoginAsync("DEPT_HEAD:CONSTRUCTION");
        using (var refused = await PostAsync($"{path}/{id}/cm-check",
            new { approved = true, rowVersion = Version(submitted) }, HttpStatusCode.BadRequest))
            (await ReadJsonAsync(refused)).GetProperty("code").GetString().Should().Be("VO_NEW_ITEM_PRICE_REQUIRED");
        var returned = await ReadJsonAsync(await PostAsync($"{path}/{id}/cm-check",
            new { approved = false, reason = "Thiếu đơn giá", rowVersion = Version(submitted) }));
        returned.GetProperty("status").GetString().Should().Be("Returned");
    }

    // 007 FR-054: a zero client price leaves the BOQ value, so the PM cannot approve above B.
    [Fact]
    public async Task ZeroPriceOnABoqLine_StillGoesToTheBoardAboveB()
    {
        var fixture = await SeedAsync();
        var path = $"/api/operational-projects/{fixture.ProjectId}/construction/variation-orders";
        object Draft(bool changesContractPrice) => new
        {
            contractId = fixture.ContractId,
            title = "Tăng khối lượng móng",
            reason = "Địa chất khác hồ sơ khảo sát",
            changesContractPrice,
            lines = new[] { new { projectBoqLineId = fixture.LineId, quantityDelta = 8m, unitPrice = 0m } },
        };

        try
        {
            await SetLimitAsync(5_000_000m);
            await LoginAsync("SITE_COMMANDER");
            using (var locked = await PostAsync(path, Draft(changesContractPrice: false), HttpStatusCode.BadRequest))
            {
                var error = await ReadJsonAsync(locked);
                error.GetProperty("code").GetString().Should().Be("VO_BOQ_PRICE_LOCKED");
                error.GetProperty("params").GetProperty("itemCode").GetString().Should().Be("CONCRETE");
            }
            var created = await ReadJsonAsync(await PostAsync(path, Draft(changesContractPrice: true), HttpStatusCode.Created));
            var id = created.GetProperty("id").GetInt32();
            var submitted = await ReadJsonAsync(await PostAsync($"{path}/{id}/submit", new { rowVersion = Version(created) }));
            await LoginAsync("DEPT_HEAD:CONSTRUCTION");
            var checkedVo = await ReadJsonAsync(await PostAsync($"{path}/{id}/cm-check",
                new { approved = true, rowVersion = Version(submitted) }));

            checkedVo.GetProperty("totalAmount").GetDecimal().Should().Be(0m);
            checkedVo.GetProperty("grossAbsoluteAmount").GetDecimal().Should().Be(8_000_000m);
            checkedVo.GetProperty("lines")[0].GetProperty("boqAmount").GetDecimal().Should().Be(8_000_000m);
            checkedVo.GetProperty("requiresBoardApproval").GetBoolean().Should().BeTrue();
            await LoginAsync("PM");
            using var refused = await PostAsync($"{path}/{id}/decision",
                new { approved = true, rowVersion = Version(checkedVo) }, HttpStatusCode.BadRequest);
            (await ReadJsonAsync(refused)).GetProperty("code").GetString().Should().Be("BOARD_APPROVAL_LIMIT_EXCEEDED");
        }
        finally
        {
            // The class shares one database, and the other tests expect a blank B.
            await SetLimitAsync(null);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task MaterialOverTheBoq_WaitsForTheVo_AndGoesOnOnceItIsApproved(bool approveVo)
    {
        var fixture = await SeedAsync();
        var (buyer, commander, pm) = await PrepareProcurementAsync(fixture.ProjectId);
        var project = $"/api/operational-projects/{fixture.ProjectId}/construction";
        var path = $"{project}/variation-orders";
        await LoginAsync("SITE_COMMANDER");
        var created = await ReadJsonAsync(await PostAsync(path, new
        {
            contractId = fixture.ContractId,
            title = "Bổ sung bê tông móng",
            reason = "Điều chỉnh khối lượng tại công trường",
            lines = new[] { new { projectBoqLineId = fixture.LineId, quantityDelta = 2m } },
        }, HttpStatusCode.Created));
        var item = $"{path}/{created.GetProperty("id").GetInt32()}";
        var submitted = await ReadJsonAsync(await PostAsync($"{item}/submit", new { rowVersion = Version(created) }));

        await LoginAsync("PM");
        var checkedVo = await ReadJsonAsync(await PostAsync($"{item}/cm-check",
            new { approved = true, rowVersion = Version(submitted) }));

        var requests = $"/api/operational-projects/{fixture.ProjectId}/procurement/material-requests";
        async Task<JsonElement> DraftAsync(decimal quantity) =>
            await ReadJsonAsync(await PostAsync(requests, new
            {
                responsibleSiteUserId = commander,
                assignedProcurementUserId = buyer,
                requiredAt = DateTime.UtcNow.AddDays(30),
                lines = new[] { new { projectBoqLineId = fixture.LineId, requestedQuantity = quantity } }
            }, HttpStatusCode.Created));
        Task<HttpResponseMessage> SubmitAsync(JsonElement draft, HttpStatusCode expected) =>
            PostAsync($"{requests}/{draft.GetProperty("id").GetInt32()}/submit",
                new { rowVersion = Version(draft), approverUserIds = new[] { commander, pm } }, expected);

        async Task CheckDraftAsync(JsonElement draft)
        {
            using var response = await Client.GetAsync($"{requests}/{draft.GetProperty("id").GetInt32()}");
            response.StatusCode.Should().Be(HttpStatusCode.OK);
            var saved = await ReadJsonAsync(response);
            saved.GetProperty("status").GetString().Should().Be("Draft");
            Version(saved).Should().Be(Version(draft));
        }

        await LoginAsync("PROCUREMENT");
        var withinLimit = await DraftAsync(11m);
        // The VO adds two: one more than that has to be split a second time.
        var extra = await DraftAsync(approveVo ? 3m : 2m);
        await LoginAsync("SITE_COMMANDER");
        using var forbidden = await SubmitAsync(withinLimit, HttpStatusCode.Forbidden);
        using (var preview = await Client.GetAsync($"{requests}/{withinLimit.GetProperty("id").GetInt32()}/boq-excess"))
            preview.StatusCode.Should().BeOneOf(HttpStatusCode.Forbidden, HttpStatusCode.NotFound);
        // Holding every permission is not enough: the request belongs to the person who raised it.
        await LoginAsync("ADMIN");
        using (var preview = await Client.GetAsync($"{requests}/{withinLimit.GetProperty("id").GetInt32()}/boq-excess"))
            preview.StatusCode.Should().BeOneOf(HttpStatusCode.Forbidden, HttpStatusCode.NotFound);
        await LoginAsync("SITE_COMMANDER");

        await LoginAsync("PROCUREMENT");
        await CheckDraftAsync(withinLimit);
        using var accepted = await PostAsync($"{requests}/{withinLimit.GetProperty("id").GetInt32()}/submit", new
        {
            rowVersion = Version(withinLimit),
            approverUserIds = new[] { commander, pm },
            confirmedBoqSplit = new[] { new { boqLineId = fixture.LineId, sent = 10m } },
        });
        var pending = await ReadJsonAsync(accepted);
        pending.GetProperty("status").GetString().Should().Be("PendingSiteCheck");
        // Nothing is left of the line: the whole request waits, and stays a draft.
        using (var unconfirmed = await SubmitAsync(extra, HttpStatusCode.BadRequest))
            (await ReadJsonAsync(unconfirmed)).GetProperty("code").GetString().Should().Be(BoqExcess.ConfirmRequiredCode);
        await CheckDraftAsync(extra);
        var extraPath = $"{requests}/{extra.GetProperty("id").GetInt32()}";
        using (var held = await PostAsync($"{extraPath}/submit", new
        {
            rowVersion = Version(extra),
            confirmedBoqSplit = new[] { new { boqLineId = fixture.LineId, sent = 0m } },
        }))
        {
            extra = await ReadJsonAsync(held);
            extra.GetProperty("status").GetString().Should().Be("Draft");
            extra.GetProperty("waitingForVariation").GetBoolean().Should().BeTrue();
        }

        await LoginAsync("BGD");
        if (approveVo)
        {
            var approved = await ReadJsonAsync(await PostAsync($"{item}/decision",
                new { approved = true, rowVersion = Version(checkedVo) }));
            var revisionId = approved.GetProperty("resultBoqRevisionId").GetInt32();
            var newLine = await WithDbAsync(db => db.ProjectBoqLines.AsNoTracking()
                .Where(x => x.ProjectBoqRevisionId == revisionId && x.ItemCode == "CONCRETE").Select(x => x.Id).SingleAsync());
            (await WithDbAsync(db => db.Notifications.AsNoTracking().AnyAsync(x =>
                x.UserId == buyer && x.TemplateCode == BoqLimitNotices.ReleasedTemplate &&
                x.RefEntityId == extra.GetProperty("id").GetInt32()))).Should().BeTrue();

            // Both requests moved to the new BOQ: no line has to be picked again.
            await LoginAsync("SITE_COMMANDER");
            var original = await ReadJsonAsync(await Client.GetAsync($"{requests}/{pending.GetProperty("id").GetInt32()}"));
            original.GetProperty("lines")[0].GetProperty("projectBoqLineId").GetInt32().Should().Be(newLine);
            using (var sitePassed = await PostAsync($"{requests}/{pending.GetProperty("id").GetInt32()}/site-check",
                new { approved = true, rowVersion = Version(original) }))
                (await ReadJsonAsync(sitePassed)).GetProperty("status").GetString().Should().Be("Submitted");
            await LoginAsync("PROCUREMENT");
            var released = await ReadJsonAsync(await Client.GetAsync(extraPath));
            released.GetProperty("lines")[0].GetProperty("projectBoqLineId").GetInt32().Should().Be(newLine);
            using var resubmitted = await PostAsync($"{extraPath}/submit", new
            {
                rowVersion = Version(released),
                approverUserIds = new[] { commander, pm },
                confirmedBoqSplit = new[] { new { boqLineId = newLine, sent = 2m } },
            });
            var sent = await ReadJsonAsync(resubmitted);
            sent.GetProperty("lines")[0].GetProperty("requestedQuantity").GetDecimal().Should().Be(2m);
            // The second split left its own draft of one, apart from the draft of the first split.
            var second = (await WithDbAsync(db => db.MaterialRequests.AsNoTracking().Include(x => x.Lines)
                    .Where(x => x.OperationalProjectId == fixture.ProjectId).ToListAsync()))
                .Single(x => BoqExcess.WaitingSource(x.ApprovalHistoryJson) == sent.GetProperty("code").GetString());
            second.Status.Should().Be(MaterialRequestStatus.Draft);
            second.Lines.Should().ContainSingle().Which.Should().BeEquivalentTo(
                new { ProjectBoqLineId = newLine, RequestedQuantity = 1m }, x => x.ExcludingMissingMembers());
            sent.GetProperty("status").GetString().Should().Be("PendingSiteCheck");
            sent.GetProperty("waitingForVariation").GetBoolean().Should().BeFalse();
            return;
        }
        var returned = await ReadJsonAsync(await PostAsync($"{item}/decision",
            new { approved = false, reason = "Chưa chấp thuận phần phát sinh", rowVersion = Version(checkedVo) }));
        returned.GetProperty("status").GetString().Should().Be("Returned");

        await LoginAsync("PROCUREMENT");
        using (var stillWaiting = await SubmitAsync(extra, HttpStatusCode.BadRequest))
            (await ReadJsonAsync(stillWaiting)).GetProperty("code").GetString().Should().Be(BoqExcess.ConfirmRequiredCode);

        await LoginAsync("SITE_COMMANDER");
        var references = await ReadJsonAsync(await Client.GetAsync($"{project}/resource-references"));
        var line = references.GetProperty("boqLines").EnumerateArray().Single();
        line.GetProperty("id").GetInt32().Should().Be(fixture.LineId);
        line.GetProperty("approvedQuantity").GetDecimal().Should().Be(10m);
        line.GetProperty("remainingQuantity").GetDecimal().Should().Be(0m, "the first MR still reserves ten units");
        (await WithDbAsync(db => db.ProjectBoqRevisions.CountAsync(x => x.OperationalProjectId == fixture.ProjectId)))
            .Should().Be(1);
    }

    private Task<(int Buyer, int Commander, int Pm)> PrepareProcurementAsync(int projectId) => WithDbAsync(async db =>
    {
        // Limit A above every material request here, so the PM decides; a blank A sends them to BGĐ.
        (await db.SiteSettings.SingleAsync()).ProcurementApprovalLimit = 1_000_000_000m;
        var buyer = await PendingApprovalFixture.UserIdAsync(db, "PROCUREMENT");
        var commander = await PendingApprovalFixture.UserIdAsync(db, "SITE_COMMANDER");
        var pm = await PendingApprovalFixture.UserIdAsync(db, "PM");
        db.OperationalProjectMembers.Add(new OperationalProjectMember
        {
            OperationalProjectId = projectId,
            UserId = buyer,
            Position = "Project team",
            StartedAt = DateTime.UtcNow.AddMinutes(-1),
            CreatedByUserId = pm,
            UpdatedByUserId = pm
        });
        db.CmScheduleBaselines.Add(new CmScheduleBaseline
        {
            OperationalProjectId = projectId,
            SiteManagerUserId = commander,
            Status = "Published",
            Version = 1
        });
        WorkflowConfigSeeder.Seed(db);
        await db.SaveChangesAsync();
        return (buyer, commander, pm);
    });

    private static string Version(JsonElement json) => json.GetProperty("rowVersion").GetString()!;

    private async Task<HttpResponseMessage> PostAsync(string url, object body, HttpStatusCode expected = HttpStatusCode.OK)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(body) };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        var response = await Client.SendAsync(request);
        response.StatusCode.Should().Be(expected, await response.Content.ReadAsStringAsync());
        return response;
    }

    private async Task LoginAsync(string role)
    {
        Client.DefaultRequestHeaders.Authorization = null;
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, role));
    }

    private async Task SetLimitAsync(decimal? limit)
    {
        await LoginAsync("ADMIN");
        using var response = await Client.PutAsJsonAsync("/api/site-settings/variation-order-limit", new { limit });
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
    }

    private sealed record Fixture(int ProjectId, int ContractId, int LineId);

    private Task<Fixture> SeedAsync() => WithDbAsync(async db =>
    {
        var phones = new[] { "SITE_COMMANDER", "PM" }.Select(code => TestDataSeeder.BusinessRolePhonesByCode[code]).ToList();
        var users = await db.Users.Where(x => phones.Contains(x.PhoneNumber!)).ToListAsync();
        var pm = users.Single(x => x.PhoneNumber == TestDataSeeder.BusinessRolePhonesByCode["PM"]);
        var customer = new Customer
        {
            Name = "VO customer",
            Type = CustomerType.Company,
            SourceCode = "referral",
            Contacts = [new() { FullName = "VO contact", Phone = "0912345678", IsPrimary = true }],
        };
        var project = new OperationalProject
        {
            Code = UniqueSlug("PJ-VO").ToUpperInvariant(),
            Name = "Nhà xưởng phát sinh",
            Customer = customer,
            ProjectManagerUserId = pm.Id,
            Status = OperationalProjectStatus.Active,
        };
        db.OperationalProjects.Add(project);
        await db.SaveChangesAsync();
        foreach (var user in users)
            db.OperationalProjectMembers.Add(new OperationalProjectMember
            {
                OperationalProjectId = project.Id,
                UserId = user.Id,
                Position = user.Id == pm.Id ? "PM" : "SiteCommander",
                StartedAt = DateTime.UtcNow,
                CreatedByUserId = pm.Id,
                UpdatedByUserId = pm.Id,
            });
        var contract = new Contract
        {
            ContractNumber = UniqueSlug("HD-VO").ToUpperInvariant(),
            CustomerId = customer.Id,
            OperationalProjectId = project.Id,
            Direction = ContractDirection.Upstream,
            Status = ContractStatus.InProgress,
            SignedDate = DateTime.UtcNow.AddDays(-20),
            Value = 900_000_000m,
        };
        db.Contracts.Add(contract);
        var revision = new ProjectBoqRevision
        {
            OperationalProjectId = project.Id,
            RevisionNumber = 1,
            Currency = "VND",
            Status = ProjectBoqRevisionStatus.Approved,
            PreparedByUserId = pm.Id,
            ApprovedByUserId = pm.Id,
            ApprovedAt = DateTime.UtcNow.AddDays(-5),
            Lines = [new() { ItemCode = "CONCRETE", Description = "Bê tông", Unit = "m3", ApprovedQuantity = 10m, BudgetUnitPrice = 1_000_000m, Amount = 10_000_000m }],
        };
        db.ProjectBoqRevisions.Add(revision);
        await db.SaveChangesAsync();
        return new Fixture(project.Id, contract.Id, revision.Lines[0].Id);
    });
}
