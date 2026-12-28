using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Services;

namespace NihomeBackend.IntegrationTests.Controllers;

/// <summary>005-construction FR-025 and 007-finance FR-038 (#743) through the API, with the default role grants.</summary>
public sealed class QsBoqAllowanceTests(NihomeWebApplicationFactory factory) : IntegrationTestBase(factory)
{
    [Fact]
    public async Task UpstreamQs_BillsTheVoQuantityOnlyAfterTheClientConfirmationIsRecorded()
    {
        var fixture = await SeedAsync();
        var construction = $"/api/operational-projects/{fixture.ProjectId}/construction";
        var confirmation = $"{construction}/variation-orders/{fixture.VariationOrderId}/client-confirmation";

        await LoginAsync("SITE_QS");
        var created = await ReadOkAsync(await SendAsync(HttpMethod.Post, $"{construction}/qs-batches",
            QsBody(fixture)), HttpStatusCode.Created);
        var line = created.GetProperty("lines")[0];
        line.GetProperty("quantity").GetDecimal().Should().Be(10m);
        line.GetProperty("pendingVoQuantity").GetDecimal().Should().Be(2m);
        created.GetProperty("certifiedAmount").GetDecimal().Should().Be(10_000_000m);

        // Phòng CM reads VOs but holds no create right, so cannot record the confirmation.
        await LoginAsync("PM");
        using (var denied = await ConfirmAsync(confirmation, fixture.VariationRowVersion))
            denied.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        await LoginAsync("SITE_COMMANDER");
        var order = await ReadOkAsync(await ConfirmAsync(confirmation, fixture.VariationRowVersion));
        order.GetProperty("clientConfirmationFileName").GetString().Should().Be("xac-nhan.pdf");
        using (var file = await Client.GetAsync($"{confirmation}/file"))
            (await file.Content.ReadAsStringAsync()).Should().Be("chủ đầu tư đồng ý phát sinh");

        await LoginAsync("SITE_QS");
        var id = created.GetProperty("id").GetInt32();
        var updated = await ReadOkAsync(await SendAsync(HttpMethod.Put, $"{construction}/qs-batches/{id}",
            QsBody(fixture, created.GetProperty("rowVersion").GetString())));
        updated.GetProperty("lines")[0].GetProperty("quantity").GetDecimal().Should().Be(12m);
        updated.GetProperty("lines")[0].GetProperty("pendingVoQuantity").GetDecimal().Should().Be(0m);
        var submitted = await ReadOkAsync(await SendAsync(HttpMethod.Post, $"{construction}/qs-batches/{id}/submit",
            new { rowVersion = updated.GetProperty("rowVersion").GetString(), approverUserIds = new[] { fixture.CmId, fixture.PmId } }));
        submitted.GetProperty("status").GetString().Should().Be("PendingCmReview");

        // The QS author holds neither the CM review nor, for Phòng CM, the right to withdraw a confirmation.
        using (var decision = await SendAsync(HttpMethod.Post, $"{construction}/qs-batches/{id}/cm-decision",
            new { approved = true, reason = "Đạt", rowVersion = submitted.GetProperty("rowVersion").GetString() }))
            decision.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        await LoginAsync("PM");
        using (var withdrawal = await SendAsync(HttpMethod.Delete, confirmation,
            new { reason = "Ghi nhầm", rowVersion = order.GetProperty("rowVersion").GetString() }))
            withdrawal.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Only_the_assigned_CM_and_PM_advance_the_batch_and_unlock_owner_dispatch()
    {
        var fixture = await SeedAsync();
        var root = $"/api/operational-projects/{fixture.ProjectId}/construction/qs-batches";
        await LoginAsync("SITE_QS");
        var draft = await ReadOkAsync(await SendAsync(HttpMethod.Post, root, QsBody(fixture)), HttpStatusCode.Created);
        var url = $"{root}/{draft.GetProperty("id").GetInt32()}";
        using (var options = await Client.GetAsync($"{url}/approval-candidates"))
        {
            options.EnsureSuccessStatusCode();
            var steps = await ReadJsonAsync(options);
            steps[0].GetProperty("candidates").EnumerateArray().Select(p => p.GetProperty("id").GetInt32())
                .Should().Contain(fixture.CmId).And.NotContain(fixture.QsId);
            steps[1].GetProperty("candidates").EnumerateArray().Select(p => p.GetProperty("id").GetInt32())
                .Should().Equal(fixture.PmId);
        }

        using (var invalid = await SendAsync(HttpMethod.Post, $"{url}/submit",
            new { rowVersion = Version(draft), approverUserIds = new[] { fixture.CmId, fixture.CmId } }))
            await AssertErrorAsync(invalid, "QS_DISTINCT_APPROVERS_REQUIRED");
        var submitted = await ReadOkAsync(await SendAsync(HttpMethod.Post, $"{url}/submit",
            new { rowVersion = Version(draft), approverUserIds = new[] { fixture.CmId, fixture.PmId } }));

        await LoginAsync("PM");
        using (var outOfOrder = await DecisionAsync(url, "pm", submitted, "Early"))
            await AssertErrorAsync(outOfOrder, "QS_STEP_NOT_PENDING");
        using (var wrongPerson = await DecisionAsync(url, "cm", submitted, "Wrong person"))
            await AssertErrorAsync(wrongPerson, "QS_PM_CANNOT_CHECK");

        await LoginAsync("DEPT_HEAD:CONSTRUCTION");
        var checkedBatch = await ReadOkAsync(await DecisionAsync(url, "cm", submitted, "Measured on site"));
        checkedBatch.GetProperty("status").GetString().Should().Be("PendingQsPmApproval");
        checkedBatch.GetProperty("useBlock").GetString().Should().Be("QS_PM_APPROVAL_REQUIRED");

        await LoginAsync("SITE_QS");
        using (var blocked = await SendAsync(HttpMethod.Post, $"{url}/owner-dispatch",
            new { rowVersion = Version(checkedBatch), note = "Delivery reference 12" }))
            await AssertErrorAsync(blocked, "QS_PM_APPROVAL_REQUIRED");

        await LoginAsync("PM");
        var approved = await ReadOkAsync(await DecisionAsync(url, "pm", checkedBatch, "Approved for sending"));
        approved.GetProperty("status").GetString().Should().Be("CmApproved");
        approved.GetProperty("legacyApproval").GetBoolean().Should().BeFalse();
        var history = approved.GetProperty("approvalHistory").EnumerateArray().ToArray();
        history.Select(step => step.GetProperty("userId").GetInt32()).Should()
            .Equal(fixture.QsId, fixture.QsId, fixture.CmId, fixture.PmId);
        history[0].GetProperty("reason").GetString().Should().NotBeNullOrWhiteSpace();
        history[2].GetProperty("reason").GetString().Should().Be("Measured on site");
        history[3].GetProperty("reason").GetString().Should().Be("Approved for sending");
        history[3].GetProperty("at").GetDateTime().Should().BeOnOrAfter(history[2].GetProperty("at").GetDateTime());

        await LoginAsync("SITE_QS");
        var dispatched = await ReadOkAsync(await SendAsync(HttpMethod.Post, $"{url}/owner-dispatch",
            new { rowVersion = Version(approved), note = "Delivery reference 12" }));
        dispatched.GetProperty("ownerDispatchRecorded").GetBoolean().Should().BeTrue();
        dispatched.GetProperty("approvalHistory")[4].GetProperty("reason").GetString().Should().Be("Delivery reference 12");
    }

    [Fact]
    public async Task TheAuthorWithdrawsAWaitingBatch_AndASentBatchCannotBeArchived()
    {
        var fixture = await SeedAsync();
        var root = $"/api/operational-projects/{fixture.ProjectId}/construction/qs-batches";
        var picks = new[] { fixture.CmId, fixture.PmId };
        await LoginAsync("SITE_QS");
        var draft = await ReadOkAsync(await SendAsync(HttpMethod.Post, root, QsBody(fixture)), HttpStatusCode.Created);
        var url = $"{root}/{draft.GetProperty("id").GetInt32()}";
        var sent = await ReadOkAsync(await SendAsync(HttpMethod.Post, $"{url}/submit",
            new { rowVersion = Version(draft), approverUserIds = picks }));
        sent.GetProperty("canWithdraw").GetBoolean().Should().BeTrue();

        using (var stale = await SendAsync(HttpMethod.Post, $"{url}/withdraw",
            new { rowVersion = Version(draft), reason = "Sai khối lượng" }))
            stale.StatusCode.Should().Be(HttpStatusCode.Conflict);

        // The Phòng CM head may manage stuck batches, but nobody here is stuck yet.
        await LoginAsync("DEPT_HEAD:CONSTRUCTION");
        using (var early = await SendAsync(HttpMethod.Post, $"{url}/withdraw",
            new { rowVersion = Version(sent), reason = "Sai khối lượng" }))
            await AssertErrorAsync(early, "QS_WITHDRAW_NOT_ALLOWED");

        await LoginAsync("SITE_QS");
        var withdrawn = await ReadOkAsync(await SendAsync(HttpMethod.Post, $"{url}/withdraw",
            new { rowVersion = Version(sent), reason = "Sai khối lượng" }));
        withdrawn.GetProperty("status").GetString().Should().Be("Draft");
        using (var active = await SendAsync(HttpMethod.Post, $"{url}/take-over",
            new { rowVersion = Version(withdrawn), reason = "Nhận thay" }))
            await AssertErrorAsync(active, "QS_TAKEOVER_NOT_ALLOWED");

        var again = await ReadOkAsync(await SendAsync(HttpMethod.Post, $"{url}/submit",
            new { rowVersion = Version(withdrawn), approverUserIds = picks }));
        await LoginAsync("DEPT_HEAD:CONSTRUCTION");
        var checkedBatch = await ReadOkAsync(await DecisionAsync(url, "cm", again, "Đạt"));
        await LoginAsync("PM");
        var approved = await ReadOkAsync(await DecisionAsync(url, "pm", checkedBatch, "Đạt"));
        await LoginAsync("SITE_QS");
        await ReadOkAsync(await SendAsync(HttpMethod.Post, $"{url}/owner-dispatch",
            new { rowVersion = Version(approved), note = "Biên bản giao 12" }));

        await LoginAsync("SUPER_ADMIN");
        using (var archive = await SendAsync(HttpMethod.Post, $"{url}/archive", new { reason = "Ghi nhầm đợt này" }))
        {
            archive.StatusCode.Should().Be(HttpStatusCode.Conflict);
            (await ReadJsonAsync(archive)).GetProperty("code").GetString().Should().Be("RECORD_QS_BATCH_DISPATCHED");
        }
    }

    [Theory]
    [InlineData("cm")]
    [InlineData("pm")]
    [InlineData("legacy")]
    public async Task ResubmissionKeepsTheFirstBoqCutoffAndStartsANewAttempt(string previousStep)
    {
        var fixture = await SeedAsync();
        var root = $"/api/operational-projects/{fixture.ProjectId}/construction/qs-batches";
        await LoginAsync("SITE_QS");
        var draft = await ReadOkAsync(await SendAsync(HttpMethod.Post, root, QsBody(fixture)), HttpStatusCode.Created);
        var id = draft.GetProperty("id").GetInt32();
        var url = $"{root}/{id}";
        var picks = new[] { fixture.CmId, fixture.PmId };
        var submitted = await ReadOkAsync(await SendAsync(HttpMethod.Post, $"{url}/submit",
            new { rowVersion = Version(draft), approverUserIds = picks }));
        var firstSent = DateTime.UtcNow.Date.AddDays(-8);
        var (original, rowVersion) = await WithDbAsync(async db =>
        {
            var item = await db.ConstructionQsBatches.SingleAsync(x => x.Id == id);
            var original = await db.ProjectBoqRevisions.SingleAsync(x => x.OperationalProjectId == fixture.ProjectId);
            item.SubmittedAt = firstSent;
            if (previousStep == "legacy") item.ApprovalStepsJson = null;
            db.ProjectBoqRevisions.Add(new ProjectBoqRevision
            {
                OperationalProjectId = fixture.ProjectId,
                RevisionNumber = 2,
                Status = ProjectBoqRevisionStatus.Approved,
                PreparedByUserId = fixture.PmId,
                ApprovedByUserId = fixture.PmId,
                ApprovedAt = firstSent.AddDays(1),
                Lines = [new() { ItemCode = "CONCRETE", Description = "Bê tông", Unit = "m3", ApprovedQuantity = 30m }],
            });
            await db.SaveChangesAsync();
            return (original.Id, CrmConcurrency.Encode(item.RowVersion));
        });

        if (previousStep != "legacy")
        {
            await LoginAsync("DEPT_HEAD:CONSTRUCTION");
            if (previousStep == "pm")
            {
                submitted = await ReadOkAsync(await SendAsync(HttpMethod.Post, $"{url}/cm-decision",
                    new { approved = true, reason = "Measured on site", rowVersion }));
                rowVersion = Version(submitted)!;
                await LoginAsync("PM");
            }
            var returned = await ReadOkAsync(await SendAsync(HttpMethod.Post, $"{url}/{previousStep}-decision",
                new { approved = false, reason = "Check the drawing", rowVersion }));
            returned.GetProperty("status").GetString().Should().Be("CmRejected");
            returned.GetProperty("approvalHistory").EnumerateArray().Last().GetProperty("reason").GetString()
                .Should().Be("Check the drawing");
            rowVersion = Version(returned)!;
        }

        var started = DateTime.UtcNow;
        await LoginAsync("SITE_QS");
        await ReadOkAsync(await SendAsync(HttpMethod.Post, $"{url}/submit",
            new { rowVersion, approverUserIds = picks }));
        await WithDbAsync(async db =>
        {
            var item = await db.ConstructionQsBatches.SingleAsync(x => x.Id == id);
            item.SubmittedAt.Should().Be(firstSent);
            QuoteApprovalChain.Read(item.ApprovalStepsJson)[0].StartedAt.Should().BeOnOrAfter(started);
            (await QsBoqAllowance.BaselineIdAsync(db, fixture.ProjectId, fixture.ContractId, default)).Should().Be(original);
            return true;
        });
    }

    private Task<HttpResponseMessage> DecisionAsync(string url, string step, JsonElement current, string reason) =>
        SendAsync(HttpMethod.Post, $"{url}/{step}-decision", new { rowVersion = Version(current), approved = true, reason });

    private static string? Version(JsonElement row) => row.GetProperty("rowVersion").GetString();

    private async Task AssertErrorAsync(HttpResponseMessage response, string code)
    {
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(response)).GetProperty("code").GetString().Should().Be(code);
    }

    private static object QsBody(Fixture fixture, string? rowVersion = null) => new
    {
        direction = "Upstream",
        contractId = fixture.ContractId,
        projectScheduleNodeId = fixture.WbsNodeId,
        wbsCode = "WBS-01",
        periodFrom = "2026-08-01",
        periodTo = "2026-08-31",
        contractPaymentMilestoneId = fixture.MilestoneId,
        certifiedAmount = 12_000_000m,
        description = "Khối lượng bê tông đợt 1",
        lines = new[]
        {
            new { itemCode = "CONCRETE", description = "Bê tông", unit = "m3", quantity = 12m, unitPrice = 1_000_000m },
        },
        rowVersion,
    };

    private async Task<HttpResponseMessage> ConfirmAsync(string url, string rowVersion)
    {
        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(Encoding.UTF8.GetBytes("chủ đầu tư đồng ý phát sinh"));
        file.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        form.Add(file, "file", "xac-nhan.pdf");
        form.Add(new StringContent(DateTime.UtcNow.AddDays(-1).ToString("yyyy-MM-dd")), "confirmedOn");
        form.Add(new StringContent(rowVersion), "rowVersion");
        using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = form };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        return await Client.SendAsync(request);
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string url, object body)
    {
        using var request = new HttpRequestMessage(method, url) { Content = JsonContent.Create(body) };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        return await Client.SendAsync(request);
    }

    private async Task<JsonElement> ReadOkAsync(HttpResponseMessage response,
        HttpStatusCode expected = HttpStatusCode.OK)
    {
        using (response)
        {
            response.StatusCode.Should().Be(expected, await response.Content.ReadAsStringAsync());
            return await ReadJsonAsync(response);
        }
    }

    private async Task LoginAsync(string role)
    {
        Client.DefaultRequestHeaders.Authorization = null;
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, role));
    }

    private sealed record Fixture(int ProjectId, int ContractId, int MilestoneId, Guid WbsNodeId,
        int VariationOrderId, string VariationRowVersion, int QsId, int CmId, int PmId);

    private Task<Fixture> SeedAsync() => WithDbAsync(async db =>
    {
        WorkflowConfigSeeder.Seed(db);
        var roles = new[] { "SITE_QS", "SITE_COMMANDER", "DEPT_HEAD:CONSTRUCTION", "PM" };
        var userIds = new Dictionary<string, int>();
        foreach (var role in roles)
            userIds[role] = await PendingApprovalFixture.UserIdAsync(db, role);
        var pm = userIds["PM"];
        var customer = new Customer { Type = CustomerType.Company, Name = "QS customer", SourceCode = "referral" };
        var project = new OperationalProject
        {
            Code = UniqueSlug("PJ-QS").ToUpperInvariant(),
            Name = "Nhà xưởng nghiệm thu khối lượng",
            Customer = customer,
            ProjectManagerUserId = pm,
            Status = OperationalProjectStatus.Active,
        };
        db.OperationalProjects.Add(project);
        await db.SaveChangesAsync();
        var wbsNodeId = Guid.NewGuid();
        db.ProjectScheduleNodes.Add(new ProjectScheduleNode { Id = wbsNodeId, OperationalProjectId = project.Id });
        db.ProjectScheduleRevisions.Add(new ProjectScheduleRevision
        {
            OperationalProjectId = project.Id,
            Version = 1,
            Status = ProjectScheduleRevisionStatus.Published,
            CreatedByUserId = pm,
            Items =
            [
                new ProjectScheduleItem
                {
                    NodeId = wbsNodeId,
                    WbsCode = "WBS-01",
                    Title = "Kết cấu",
                    PlannedStart = new DateOnly(2026, 1, 1),
                    PlannedEnd = new DateOnly(2027, 1, 1),
                },
            ],
        });
        db.OperationalProjectMembers.AddRange(userIds.Values.Select(userId => new OperationalProjectMember
        {
            OperationalProjectId = project.Id,
            UserId = userId,
            Position = "Project team",
            StartedAt = DateTime.UtcNow.AddMinutes(-1),
            CreatedByUserId = pm,
            UpdatedByUserId = pm,
        }));
        var contract = new Contract
        {
            ContractNumber = UniqueSlug("HD-QS").ToUpperInvariant(),
            CustomerId = customer.Id,
            OperationalProjectId = project.Id,
            Direction = ContractDirection.Upstream,
            Type = ContractType.Construction,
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
            PreparedByUserId = pm,
            ApprovedByUserId = pm,
            ApprovedAt = DateTime.UtcNow.AddDays(-10),
            Lines = [new() { ItemCode = "CONCRETE", Description = "Bê tông", Unit = "m3", ApprovedQuantity = 10m, BudgetUnitPrice = 1_000_000m, Amount = 10_000_000m }],
        };
        db.ProjectBoqRevisions.Add(revision);
        await db.SaveChangesAsync();
        var milestone = new ContractPaymentMilestone { ContractId = contract.Id, Order = 1, Name = "Đợt 1", PercentValue = 30m };
        var order = new VariationOrder
        {
            OperationalProjectId = project.Id,
            ContractId = contract.Id,
            Number = 1,
            Title = "Mở rộng móng",
            Reason = "chủ đầu tư yêu cầu",
            Status = VariationOrderStatus.Approved,
            SourceBoqRevisionId = revision.Id,
            PreparedByUserId = userIds["SITE_COMMANDER"],
            ApprovedByUserId = pm,
            ApprovedAt = DateTime.UtcNow.AddDays(-5),
            Lines = [new() { ItemCode = "CONCRETE", Description = "Bê tông", Unit = "m3", QuantityDelta = 4m, UnitPrice = 1_000_000m, Amount = 4_000_000m }],
        };
        db.AddRange(milestone, order);
        await db.SaveChangesAsync();
        var rowVersion = await db.VariationOrders.AsNoTracking().Where(x => x.Id == order.Id)
            .Select(x => x.RowVersion).SingleAsync();
        return new Fixture(project.Id, contract.Id, milestone.Id, wbsNodeId, order.Id,
            NihomeBackend.Services.CrmConcurrency.Encode(rowVersion), userIds["SITE_QS"], userIds["DEPT_HEAD:CONSTRUCTION"], pm);
    });
}
