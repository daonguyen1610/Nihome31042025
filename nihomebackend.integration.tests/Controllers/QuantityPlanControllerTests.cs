using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Models;
using NihomeBackend.Services;
using static NihomeBackend.IntegrationTests.Controllers.BoqComparisonControllerTests;

namespace NihomeBackend.IntegrationTests.Controllers;

public sealed class QuantityPlanControllerTests(NihomeWebApplicationFactory factory) : IntegrationTestBase(factory)
{
    private const string Author = "DEPT_HEAD:CONSTRUCTION";
    private const string Manager = "PM";
    private sealed record Fixture(int ProjectId, int ContractId, DateOnly Current)
    {
        public string Project => $"/api/operational-projects/{ProjectId}";
        public string Plan => $"{Project}/construction/quantity-plan";
        public string Compare => $"{Project}/construction/boq-comparison";
        public string Month(int offset = 0) => QuantityPlanRules.Month(Current.AddMonths(offset));
        public object Entry(decimal? quantity, int offset = 0, string code = "A") =>
            new { itemCode = code, unit = "m3", month = Month(offset), quantity };
    }

    private Task<Fixture> SeedAsync(bool members = true, bool work = false) => WithDbAsync(async db =>
    {
        var project = await PendingApprovalFixture.ProjectAsync(db);
        var pm = project.ProjectManagerUserId!.Value;
        project.Status = OperationalProjectStatus.Active;
        if (members)
        {
            foreach (var role in new[] { Author, "SITE_QS", "SITE_COMMANDER" })
                db.OperationalProjectMembers.Add(new OperationalProjectMember
                {
                    OperationalProjectId = project.Id,
                    UserId = await PendingApprovalFixture.UserIdAsync(db, role),
                    Position = "Project team",
                    StartedAt = DateTime.UtcNow.AddDays(-1),
                    CreatedByUserId = pm,
                    UpdatedByUserId = pm,
                });
        }
        var today = await DisplaySettings.TodayAsync(db, CancellationToken.None);
        var current = new DateOnly(today.Year, today.Month, 1);
        var seed = new SeedContext(db, project.Id, project.CustomerId, pm);
        var contract = await seed.ContractAsync("HD-A");
        await seed.BoqAsync(contract.Id, 10, Line("A", 1000, 10), Line("B", 1000, 10));
        if (work)
            await seed.BatchAsync(contract, ("A", 500, 0, 7000), batch =>
            {
                batch.PeriodFrom = current.ToDateTime(TimeOnly.MinValue);
                batch.PeriodTo = batch.PeriodFrom.AddDays(1);
            });
        return new Fixture(project.Id, contract.Id, current);
    });

    private async Task<JsonElement> SendAsync(string role, HttpMethod method, string url, object? body = null,
        HttpStatusCode expected = HttpStatusCode.OK, string? error = null)
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, role));
        using var request = new HttpRequestMessage(method, url);
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));
        if (body != null) request.Content = JsonContent.Create(body);
        using var response = await Client.SendAsync(request);
        var json = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().Be(expected, json);
        if (error == null && expected != HttpStatusCode.OK) return default;
        using var document = JsonDocument.Parse(json);
        var result = document.RootElement.Clone();
        if (error != null) result.GetProperty("code").GetString().Should().Be(error);
        return result;
    }

    private static int Id(JsonElement plan) => plan.GetProperty("id").GetInt32();
    private static string Token(JsonElement plan) => plan.GetProperty("rowVersion").GetString()!;

    private Task<JsonElement> SaveAsync(Fixture f, decimal quantity, int offset = 0, string? token = null) =>
        SendAsync(Author, HttpMethod.Put, f.Plan, new { rowVersion = token, entries = new[] { f.Entry(quantity, offset) } });

    private async Task<JsonElement> SubmitAsync(Fixture f, JsonElement draft, string? error = null)
    {
        var preview = await SendAsync(Author, HttpMethod.Get, $"{f.Plan}/{Id(draft)}/email-preview");
        var previewToken = preview.GetProperty("previewToken").GetString();
        return await SendAsync(Author, HttpMethod.Post, $"{f.Plan}/{Id(draft)}/submit",
            new { rowVersion = Token(draft), reason = "  Chốt khối lượng tháng  ", previewToken },
            error == null ? HttpStatusCode.OK : HttpStatusCode.BadRequest, error);
    }

    private Task<JsonElement> DecideAsync(Fixture f, JsonElement pending, bool approve = true, string? note = null, string? error = null) =>
        SendAsync(Manager, HttpMethod.Post, $"{f.Plan}/{Id(pending)}/decision",
            new { rowVersion = Token(pending), approve, note },
            error == null ? HttpStatusCode.OK : HttpStatusCode.BadRequest, error);

    private Task<List<ApprovalEmail>> EmailsAsync(int id) => WithDbAsync(db => db.ApprovalEmails
        .Where(x => x.RefEntityType == nameof(ConstructionQuantityPlan) && x.RefEntityId == id)
        .OrderBy(x => x.Id).ToListAsync());

    [Fact]
    public async Task Submission_RequiresAFreshPreviewAndAReachableApprover()
    {
        var f = await SeedAsync();
        var draft = await SaveAsync(f, 100);
        var root = $"{f.Plan}/{Id(draft)}";
        var preview = await SendAsync(Author, HttpMethod.Get, $"{root}/email-preview");
        var updated = await SaveAsync(f, 200, token: Token(draft));
        var body = new { rowVersion = Token(updated), reason = "Thi công móng", previewToken = preview.GetProperty("previewToken").GetString() };
        await SendAsync(Author, HttpMethod.Post, $"{root}/submit", body, HttpStatusCode.BadRequest, "QUANTITY_PLAN_EMAIL_PREVIEW_REQUIRED");
        (await EmailsAsync(Id(draft))).Should().BeEmpty();
        var fresh = await SendAsync(Author, HttpMethod.Get, $"{root}/email-preview");
        var pending = await SendAsync(Author, HttpMethod.Post, $"{root}/submit",
            new { body.rowVersion, body.reason, previewToken = fresh.GetProperty("previewToken").GetString() });
        var email = (await EmailsAsync(Id(draft))).Single();
        email.TemplateCode.Should().Be(QuantityPlanNotifier.Requested);
        email.ToEmail.Should().Be(TestDataSeeder.BusinessRoleEmail(Manager));
        email.Body.Should().Be(fresh.GetProperty("emails")[0].GetProperty("body").GetString());
        var returned = await DecideAsync(f, pending, false, "Điều chỉnh khối lượng");
        (await EmailsAsync(Id(draft))).Last().TemplateCode.Should().Be(QuantityPlanNotifier.Rejected);

        await WithDbAsync(async db =>
        {
            var replacement = await PendingApprovalFixture.StandInAsync(db, Manager);
            (await db.Users.SingleAsync(x => x.Id == replacement.Id)).Email = "invalid";
            (await db.OperationalProjects.SingleAsync(x => x.Id == f.ProjectId)).ProjectManagerUserId = replacement.Id;
            await db.SaveChangesAsync();
        });
        await SendAsync(Author, HttpMethod.Get, $"{root}/email-preview", expected: HttpStatusCode.BadRequest, error: "APPROVAL_EMAIL_MISSING");
        await SendAsync(Author, HttpMethod.Post, $"{root}/submit", new { rowVersion = Token(returned), body.reason, body.previewToken },
            HttpStatusCode.BadRequest, "APPROVAL_EMAIL_MISSING");
    }

    [Fact]
    public async Task Publish_UsesPlannedLinesForVarianceAndBoqPricesForMoney_AndFillsMissingMonths()
    {
        var f = await SeedAsync(work: true);
        var draft = await SendAsync(Author, HttpMethod.Put, f.Plan,
            new { entries = new[] { f.Entry(100, -2), f.Entry(500), f.Entry(200, 1) } });
        draft.GetProperty("status").GetString().Should().Be("Draft");
        var pending = await SubmitAsync(f, draft);
        pending.GetProperty("reason").GetString().Should().Be("Chốt khối lượng tháng");
        var before = await SendAsync("SITE_QS", HttpMethod.Get, f.Compare);
        before.GetProperty("planPercent").ValueKind.Should().Be(JsonValueKind.Null);
        before.GetProperty("lines")[0].GetProperty("planInMonth").ValueKind.Should().Be(JsonValueKind.Null);
        (await SendAsync(Manager, HttpMethod.Get, f.Plan)).GetProperty("open").GetProperty("canDecide").GetBoolean().Should().BeTrue();
        var published = await DecideAsync(f, pending);
        published.GetProperty("status").GetString().Should().Be("Published");
        (await EmailsAsync(Id(draft))).Last().TemplateCode.Should().Be(QuantityPlanNotifier.Approved);

        var comparison = await SendAsync("SITE_QS", HttpMethod.Get, f.Compare);
        comparison.GetProperty("planVersion").GetInt32().Should().Be(1);
        comparison.GetProperty("percent").GetDecimal().Should().Be(25);
        comparison.GetProperty("planPercent").GetDecimal().Should().Be(60);
        comparison.GetProperty("planDonePercent").GetDecimal().Should().Be(50);
        comparison.GetProperty("planVariance").GetDecimal().Should().Be(-10);
        comparison.GetProperty("unplannedLineCount").GetInt32().Should().Be(1);
        comparison.GetProperty("lines")[0].GetProperty("variance").GetDecimal().Should().Be(-10);
        comparison.GetProperty("lines")[1].GetProperty("variance").ValueKind.Should().Be(JsonValueKind.Null);
        comparison.GetProperty("originalValue").GetDecimal().Should().Be(20000);
        comparison.GetProperty("certifiedValue").GetDecimal().Should().Be(7000);
        var months = comparison.GetProperty("months");
        months.GetArrayLength().Should().Be(4);
        months[1].GetProperty("month").GetString().Should().Be(f.Month(-1));
        months[1].GetProperty("backdated").GetBoolean().Should().BeTrue();
        months[1].GetProperty("planPercent").GetDecimal().Should().Be(10);
        months[1].GetProperty("donePercent").ValueKind.Should().Be(JsonValueKind.Null);
        months[2].GetProperty("backdated").GetBoolean().Should().BeFalse();
        months[2].GetProperty("variance").GetDecimal().Should().Be(-10);
        months[2].GetProperty("allPercent").GetDecimal().Should().Be(25);
        months[2].GetProperty("planValue").GetDecimal().Should().Be(6000);
        months[2].GetProperty("doneValue").GetDecimal().Should().Be(5000);
        months[3].GetProperty("planPercent").GetDecimal().Should().Be(80);
        foreach (var field in new[] { "doneValue", "allPercent", "donePercent", "variance" })
            months[3].GetProperty(field).ValueKind.Should().Be(JsonValueKind.Null);
        var future = await SendAsync("SITE_QS", HttpMethod.Get, $"{f.Compare}?month={f.Month(1)}");
        future.GetProperty("planVariance").ValueKind.Should().Be(JsonValueKind.Null);
        future.GetProperty("lines")[0].GetProperty("variance").ValueKind.Should().Be(JsonValueKind.Null);

        var hidden = await SendAsync("SITE_COMMANDER", HttpMethod.Get, f.Compare);
        hidden.GetProperty("originalValue").ValueKind.Should().Be(JsonValueKind.Null);
        hidden.GetProperty("months")[2].GetProperty("planValue").ValueKind.Should().Be(JsonValueKind.Null);
        hidden.GetProperty("months")[2].GetProperty("doneValue").ValueKind.Should().Be(JsonValueKind.Null);
        var notices = await WithDbAsync(db => db.Notifications.Where(x => x.RefEntityId == f.ProjectId && x.Module == "construction.qs")
            .Select(x => x.Title).ToListAsync());
        notices.Should().Contain("construction.qs.plan.notice.approval").And.Contain("construction.qs.plan.notice.published");
    }

    [Fact]
    public async Task NewVersion_CopiesPublishedCells_LocksPast_AndKeepsHistoryReadable()
    {
        var f = await SeedAsync(work: true);
        var first = await DecideAsync(f, await SubmitAsync(f, await SaveAsync(f, 300, -1)));
        await SendAsync(Author, HttpMethod.Put, f.Plan, new { entries = new[] { f.Entry(301, -1) } },
            HttpStatusCode.BadRequest, "QUANTITY_PLAN_MONTH_LOCKED");
        var second = await SendAsync(Author, HttpMethod.Put, f.Plan, new { entries = new[] { f.Entry(200, 0, "B") } });
        second.GetProperty("cells").GetArrayLength().Should().Be(2);
        var pending = await SubmitAsync(f, second);
        var before = await SendAsync("SITE_QS", HttpMethod.Get, f.Compare);
        before.GetProperty("planVersion").GetInt32().Should().Be(1);
        before.GetProperty("planPercent").GetDecimal().Should().Be(30);
        await DecideAsync(f, pending);
        var after = await SendAsync("SITE_QS", HttpMethod.Get, f.Compare);
        after.GetProperty("planVersion").GetInt32().Should().Be(2);
        after.GetProperty("lines")[1].GetProperty("variance").GetDecimal().Should().Be(-20);
        var history = await SendAsync("SITE_QS", HttpMethod.Get, $"{f.Plan}?versionId={Id(first)}");
        history.GetProperty("history")[0].GetProperty("version").GetInt32().Should().Be(2);
        history.GetProperty("history")[1].GetProperty("cells").GetArrayLength().Should().Be(0);
        history.GetProperty("published").GetProperty("cells").GetArrayLength().Should().Be(1);
        history.GetProperty("published").GetProperty("approverName").GetString().Should().NotBeNullOrEmpty();
        await SubmitAsync(f, await SaveAsync(f, 0), "QUANTITY_PLAN_UNCHANGED");
    }

    [Fact]
    public async Task Permissions_HideDraftAndOtherProjects_AndSeparateAuthorFromApprover()
    {
        var f = await SeedAsync();
        var other = await SeedAsync(members: false);
        var body = new { entries = new[] { f.Entry(100) } };
        await SendAsync(Manager, HttpMethod.Put, f.Plan, body, HttpStatusCode.BadRequest, "QUANTITY_PLAN_PM_CANNOT_AUTHOR");
        await SendAsync("SITE_QS", HttpMethod.Put, f.Plan, body, HttpStatusCode.Forbidden);
        await SendAsync("SITE_QS", HttpMethod.Get, other.Plan, expected: HttpStatusCode.NotFound);
        var draft = await SaveAsync(f, 100);
        var reader = await SendAsync("SITE_QS", HttpMethod.Get, f.Plan);
        reader.GetProperty("open").ValueKind.Should().Be(JsonValueKind.Null);
        reader.GetProperty("canManage").GetBoolean().Should().BeFalse();
        await SendAsync(Author, HttpMethod.Post, $"{other.Plan}/{Id(draft)}/submit",
            new { rowVersion = Token(draft), reason = "Gửi duyệt" }, HttpStatusCode.NotFound);
        var pending = await SubmitAsync(f, draft);
        await SendAsync(Author, HttpMethod.Post, $"{f.Plan}/{Id(pending)}/decision",
            new { rowVersion = Token(pending), approve = true }, HttpStatusCode.Forbidden);
        await SendAsync(Manager, HttpMethod.Post, $"{f.Plan}/{Id(pending)}/withdraw",
            new { rowVersion = Token(pending) }, HttpStatusCode.BadRequest, "QUANTITY_PLAN_PM_CANNOT_AUTHOR");
    }

    [Fact]
    public async Task Draft_CanExceedBoq_ButSubmitAndApprovalRecheckTheCurrentQuantity()
    {
        var f = await SeedAsync();
        var draft = await SaveAsync(f, 1100);
        var error = await SubmitAsync(f, draft, "QUANTITY_PLAN_OVER_BOQ");
        error.GetProperty("params").GetProperty("itemCode").GetString().Should().Be("A");
        var smaller = await SaveAsync(f, 900, token: Token(draft));
        var pending = await SubmitAsync(f, smaller);
        await WithDbAsync(async db =>
        {
            var contract = await db.Contracts.SingleAsync(x => x.Id == f.ContractId);
            var revision = await db.ProjectBoqRevisions.SingleAsync(x => x.OperationalProjectId == f.ProjectId);
            var seed = new SeedContext(db, f.ProjectId, contract.CustomerId, revision.PreparedByUserId);
            db.VariationOrders.Add(seed.Variation(contract, revision, ("A", -200m)));
            await db.SaveChangesAsync();
        });
        var refused = await DecideAsync(f, pending, error: "QUANTITY_PLAN_OVER_BOQ");
        refused.GetProperty("params").GetProperty("current").GetString().Should().Be("800");
        await DecideAsync(f, pending, false, "  ", "QUANTITY_PLAN_NOTE_REQUIRED");
        var returned = await DecideAsync(f, pending, false, "  Điều chỉnh theo VO  ");
        returned.GetProperty("status").GetString().Should().Be("Draft");
        returned.GetProperty("decisionNote").GetString().Should().Be("Điều chỉnh theo VO");
    }

    [Fact]
    public async Task StaleOrMissingToken_CannotOverwriteDraftOrCreateANewOneAfterPublication()
    {
        var f = await SeedAsync();
        var draft = await SaveAsync(f, 200);
        var updated = await SaveAsync(f, 300, token: Token(draft));
        var stale = new { rowVersion = Token(draft), entries = new[] { f.Entry(400) } };
        await SendAsync(Author, HttpMethod.Put, f.Plan, stale, HttpStatusCode.Conflict);
        await SendAsync(Author, HttpMethod.Put, f.Plan, new { stale.entries }, HttpStatusCode.Conflict);
        await DecideAsync(f, await SubmitAsync(f, updated));
        await SendAsync(Author, HttpMethod.Put, f.Plan, stale, HttpStatusCode.Conflict);
        (await SendAsync(Author, HttpMethod.Get, f.Plan)).GetProperty("open").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Fact]
    public async Task MonthRollover_RestoresNewlyLockedDraftCellsButHonoursTheSubmissionMonthForApproval()
    {
        var f = await SeedAsync();
        await DecideAsync(f, await SubmitAsync(f, await SaveAsync(f, 100, -1)));
        var draft = await SaveAsync(f, 300);
        // Simulate an edit made while last month was still open.
        await WithDbAsync(async db =>
        {
            var plan = await db.ConstructionQuantityPlans.Include(x => x.Lines).SingleAsync(x => x.Id == Id(draft));
            plan.Lines.Single(x => x.Month < f.Current).Quantity = 200;
            await db.SaveChangesAsync();
        });
        var pending = await SubmitAsync(f, draft);
        pending.GetProperty("cells").EnumerateArray().Single(x => x.GetProperty("month").GetString() == f.Month(-1))
            .GetProperty("quantity").GetDecimal().Should().Be(100);
        // Move submission and its edit back one month to exercise a delayed decision.
        var token = await WithDbAsync(async db =>
        {
            var plan = await db.ConstructionQuantityPlans.Include(x => x.Lines).SingleAsync(x => x.Id == Id(draft));
            plan.LockedBeforeMonth.Should().Be(f.Current);
            plan.LockedBeforeMonth = f.Current.AddMonths(-1);
            plan.SubmittedAt = DateTime.UtcNow.AddMonths(-1);
            plan.Lines.Single(x => x.Month < f.Current).Quantity = 200;
            await db.SaveChangesAsync();
            return CrmConcurrency.Encode(plan.RowVersion);
        });
        var published = await SendAsync(Manager, HttpMethod.Post, $"{f.Plan}/{Id(pending)}/decision",
            new { rowVersion = token, approve = true });
        published.GetProperty("cells").EnumerateArray().Single(x => x.GetProperty("month").GetString() == f.Month(-1))
            .GetProperty("quantity").GetDecimal().Should().Be(200);
    }

    [Fact]
    public async Task ClosedProject_RefusesApprovalSaveAndSubmit_ButAllowsWithdrawalAndDiscard()
    {
        var f = await SeedAsync();
        var pending = await SubmitAsync(f, await SaveAsync(f, 500));
        await WithDbAsync(async db =>
        {
            (await db.OperationalProjects.SingleAsync(x => x.Id == f.ProjectId)).Status = OperationalProjectStatus.Completed;
            await db.SaveChangesAsync();
        });
        await DecideAsync(f, pending, error: "QUANTITY_PLAN_PROJECT_CLOSED");
        var draft = await SendAsync(Author, HttpMethod.Post, $"{f.Plan}/{Id(pending)}/withdraw", new { rowVersion = Token(pending) });
        draft.GetProperty("status").GetString().Should().Be("Draft");
        (await EmailsAsync(Id(draft))).Last().TemplateCode.Should().Be(QuantityPlanNotifier.Withdrawn);
        await SubmitAsync(f, draft, "QUANTITY_PLAN_PROJECT_CLOSED");
        await SendAsync(Author, HttpMethod.Put, f.Plan, new { rowVersion = Token(draft), entries = new[] { f.Entry(300) } },
            HttpStatusCode.BadRequest, "QUANTITY_PLAN_PROJECT_CLOSED");
        var discarded = await SendAsync(Author, HttpMethod.Post, $"{f.Plan}/{Id(draft)}/discard", new { rowVersion = Token(draft) });
        discarded.GetProperty("status").GetString().Should().Be("Discarded");
        (await SendAsync(Author, HttpMethod.Get, f.Plan)).GetProperty("open").ValueKind.Should().Be(JsonValueKind.Null);
        (await WithDbAsync(db => db.ConstructionQuantityPlans.AnyAsync(x => x.Id == Id(draft)
            && x.Status == QuantityPlanStatus.Discarded))).Should().BeTrue();
    }

    [Fact]
    public async Task PendingApproval_FollowsTheNewProjectManager()
    {
        var f = await SeedAsync();
        var pending = await SubmitAsync(f, await SaveAsync(f, 300));
        var replacement = await WithDbAsync(async db =>
        {
            var standIn = await PendingApprovalFixture.StandInAsync(db, Manager);
            var project = await db.OperationalProjects.SingleAsync(x => x.Id == f.ProjectId);
            db.OperationalProjectMembers.Add(new OperationalProjectMember
            {
                OperationalProjectId = project.Id,
                UserId = project.ProjectManagerUserId!.Value,
                Position = "Project team",
                StartedAt = DateTime.UtcNow.AddDays(-1),
                CreatedByUserId = standIn.Id,
                UpdatedByUserId = standIn.Id,
            });
            project.ProjectManagerUserId = standIn.Id;
            await db.SaveChangesAsync();
            return standIn;
        });
        await DecideAsync(f, pending, error: "QUANTITY_PLAN_SELF_APPROVAL");
        var previous = await SendAsync(Manager, HttpMethod.Get, "/api/my-work/approvals");
        previous.GetProperty("items").EnumerateArray().Any(x => x.GetProperty("source").GetString() == "QuantityPlan"
            && Id(x) == Id(pending)).Should().BeFalse();
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsync(c, replacement.Phone, TestDataSeeder.DefaultPassword));
        var inbox = await ReadJsonAsync(await Client.GetAsync("/api/my-work/approvals"));
        inbox.GetProperty("items").EnumerateArray().Any(x => x.GetProperty("source").GetString() == "QuantityPlan"
            && Id(x) == Id(pending)).Should().BeTrue();
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{f.Plan}/{Id(pending)}/decision")
        {
            Content = JsonContent.Create(new { rowVersion = Token(pending), approve = true }),
        };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));
        using var response = await Client.SendAsync(request);
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        (await WithDbAsync(db => db.ConstructionQuantityPlans.SingleAsync(x => x.Id == Id(pending))))
            .DecidedByUserId.Should().Be(replacement.Id);
    }

    [Fact]
    public async Task SplitAfterASecondBoq_KeepsTheOriginalPlanWithItsContract()
    {
        var f = await SeedAsync();
        var draft = await SaveAsync(f, 300);
        var other = await WithDbAsync(async db =>
        {
            var project = await db.OperationalProjects.SingleAsync(x => x.Id == f.ProjectId);
            var seed = new SeedContext(db, project.Id, project.CustomerId, project.ProjectManagerUserId!.Value);
            var contract = await seed.ContractAsync("HD-B");
            var boq = await seed.BoqAsync(contract.Id, 1, Line("A", 100, 10));
            boq.RevisionNumber = 2;
            await db.SaveChangesAsync();
            return contract.Id;
        });
        await DecideAsync(f, await SubmitAsync(f, draft));
        var original = await SendAsync(Author, HttpMethod.Get, $"{f.Compare}?contractId={f.ContractId}");
        original.GetProperty("planVersion").GetInt32().Should().Be(1);
        var separate = await SendAsync(Author, HttpMethod.Get, $"{f.Plan}?contractId={other}");
        separate.GetProperty("published").ValueKind.Should().Be(JsonValueKind.Null);
        separate.GetProperty("history").GetArrayLength().Should().Be(0);
        await SendAsync(Author, HttpMethod.Get, $"{f.Plan}?contractId={other}&versionId={Id(draft)}",
            expected: HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task DeleteProject_ListsVersionsAndDeletesTheirLines()
    {
        var f = await SeedAsync();
        var draft = await SaveAsync(f, 300);
        var detail = await SendAsync("SUPER_ADMIN", HttpMethod.Get, f.Project);
        var impact = await SendAsync("SUPER_ADMIN", HttpMethod.Get, $"{f.Project}/deletion-impact");
        var item = impact.GetProperty("items").EnumerateArray().Single(x => x.GetProperty("key").GetString() == "operations.quantityPlans");
        item.GetProperty("count").GetInt32().Should().Be(1);
        item.GetProperty("action").GetString().Should().Be("Delete");
        await SendAsync("SUPER_ADMIN", HttpMethod.Delete, f.Project, new
        {
            planToken = impact.GetProperty("planToken").GetString(),
            confirmation = impact.GetProperty("requiredConfirmation").GetString(),
            rowVersion = Token(detail),
        }, HttpStatusCode.NoContent);
        (await WithDbAsync(db => db.ConstructionQuantityPlans.AnyAsync(x => x.OperationalProjectId == f.ProjectId))).Should().BeFalse();
        (await WithDbAsync(db => db.ConstructionQuantityPlanLines.AnyAsync(x => x.ConstructionQuantityPlanId == Id(draft)))).Should().BeFalse();
    }
}
