using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Services;
namespace NihomeBackend.IntegrationTests.Controllers;
/// <summary>The two-week look-ahead plan (spec 005, User Story 10), each step run by the role that does it on site.</summary>
public sealed class RollingPlansControllerTests(NihomeWebApplicationFactory factory) : IntegrationTestBase(factory)
{
    [Fact]
    public async Task SiteQs_CanReadAssignedWorkPlansButCannotWriteOrReadOutsideProject()
    {
        var fixture = await SeedAsync();
        var outside = await SeedAsync();
        await LoginAsync("SITE_COMMANDER");
        using var created = await SendAsync(HttpMethod.Post, Path(fixture.ProjectId),
            Plan(fixture, fixture.Monday, 60), HttpStatusCode.Created);
        var id = (await ReadJsonAsync(created)).GetProperty("id").GetInt32();
        await WithDbAsync(async db =>
        {
            var qs = await db.Users.SingleAsync(item => item.PhoneNumber == TestDataSeeder.BusinessRolePhonesByCode["SITE_QS"]);
            db.OperationalProjectMembers.Add(new OperationalProjectMember
            {
                OperationalProjectId = fixture.ProjectId,
                UserId = qs.Id,
                StartedAt = DateTime.UtcNow.AddDays(-1),
                CreatedByUserId = fixture.SiteCommanderId,
                UpdatedByUserId = fixture.SiteCommanderId,
            });
            await db.SaveChangesAsync();
        });

        await LoginAsync("SITE_QS");
        using var list = await Client.GetAsync(Path(fixture.ProjectId));
        list.StatusCode.Should().Be(HttpStatusCode.OK);
        var detailUrl = $"{Path(fixture.ProjectId)}/{id}";
        using var detail = await Client.GetAsync(detailUrl);
        detail.StatusCode.Should().Be(HttpStatusCode.OK);
        using var edit = await SendAsync(HttpMethod.Put, detailUrl,
            Plan(fixture, fixture.Monday, 70), HttpStatusCode.Forbidden);
        using var otherProject = await Client.GetAsync(Path(outside.ProjectId));
        otherProject.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task SiteCommander_PlansTheWeek_AndEveryReaderSeesTheDeviation()
    {
        var f = await SeedAsync();
        await LoginAsync("SITE_COMMANDER");
        var prefill = await ReadJsonAsync(await Client.GetAsync($"{Path(f.ProjectId)}/prefill?weekStart={f.Monday:yyyy-MM-dd}"));
        prefill.GetProperty("lines").EnumerateArray().Select(x => x.GetProperty("taskId").GetInt32()).Should().BeEquivalentTo([f.ConcreteId, f.SteelId]);
        prefill.GetProperty("members").GetArrayLength().Should().BeGreaterThan(0);
        var created = await ReadJsonAsync(await SendAsync(HttpMethod.Post, Path(f.ProjectId), Plan(f, f.Monday, 60), HttpStatusCode.Created));
        created.GetProperty("isClosed").GetBoolean().Should().BeFalse();
        // The site manager reports 45% where 60% was expected.
        await WithDbAsync(async db => { await ReportAsync(db, f.ConcreteId, 45, f.SiteCommanderId); await ReportAsync(db, f.SteelId, 58, f.SiteCommanderId); });
        var read = await ReadJsonAsync(await Client.GetAsync($"{Path(f.ProjectId)}/{created.GetProperty("id").GetInt32()}"));
        var concrete = read.GetProperty("lines").EnumerateArray().Single(x => x.GetProperty("taskId").GetInt32() == f.ConcreteId);
        concrete.GetProperty("deviation").GetDecimal().Should().Be(-15m);
        concrete.GetProperty("isLate").GetBoolean().Should().BeTrue();
        read.GetProperty("lines").EnumerateArray().Single(x => x.GetProperty("taskId").GetInt32() == f.SteelId).GetProperty("isLate").GetBoolean().Should().BeFalse();
        // Readers can open the plan; none of them can write to it.
        foreach (var role in new[] { "SITE_QAQC", "PM", "DEPT_HEAD:CONSTRUCTION", "BGD" })
        {
            await LoginAsync(role);
            (await Client.GetAsync(Path(f.ProjectId))).StatusCode.Should().Be(HttpStatusCode.OK, role);
            if (role == "SITE_QAQC") continue;
            (await SendAsync(HttpMethod.Post, Path(f.ProjectId), Plan(f, f.Monday.AddDays(7), 10), HttpStatusCode.Forbidden)).Dispose();
        }
        // The plan does not touch the dates or the progress of the task it points at.
        (await WithDbAsync(db => db.ConstructionTasks.AsNoTracking().SingleAsync(x => x.Id == f.ConcreteId)))
            .Should().Match<ConstructionTask>(x => x.PlannedStart == f.TaskStart && x.ProgressPercent == 45);
    }
    [Fact]
    public async Task SiteQaqc_CanPlanToo_AndOutsidersAndOtherRolesAreRefused()
    {
        var f = await SeedAsync();
        await LoginAsync("SITE_QAQC");
        (await SendAsync(HttpMethod.Post, Path(f.ProjectId), Plan(f, f.Monday, 60), HttpStatusCode.Created)).Dispose();
        // A role without the permission is refused before the Project is looked at.
        await LoginAsync("ARCHITECT");
        (await Client.GetAsync(Path(f.ProjectId))).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        // A site engineer who is not on the Project has the permission but cannot see the Project.
        await WithDbAsync(async db =>
        {
            db.OperationalProjectMembers.RemoveRange(db.OperationalProjectMembers.Where(x => x.OperationalProjectId == f.ProjectId && x.Position == "SITE_QAQC"));
            await db.SaveChangesAsync();
        });
        await LoginAsync("SITE_QAQC");
        (await Client.GetAsync(Path(f.ProjectId))).StatusCode.Should().Be(HttpStatusCode.NotFound);
        await LoginAsync("ACCOUNTANT");
        (await Client.GetAsync(Path(f.ProjectId))).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await WithDbAsync(db => db.RollingPlans.CountAsync(x => x.OperationalProjectId == f.ProjectId))).Should().Be(1);
    }
    [Fact]
    public async Task RuleErrors_ReturnACodeAndAField_AndSaveNothing()
    {
        var f = await SeedAsync();
        await LoginAsync("SITE_COMMANDER");
        await ExpectErrorAsync(await SendAsync(HttpMethod.Post, Path(f.ProjectId), Plan(f, f.Monday.AddDays(7), 60), HttpStatusCode.BadRequest), "ROLLING_PLAN_WEEK_INVALID");
        await ExpectErrorAsync(await SendAsync(HttpMethod.Post, Path(f.ProjectId), Plan(f, f.Monday, 140), HttpStatusCode.BadRequest), "ROLLING_PLAN_LINE_INVALID");
        await ExpectErrorAsync(await SendAsync(HttpMethod.Post, Path(f.ProjectId), new { weekStart = f.Monday, lines = new[] { new { taskId = f.ConcreteId, responsibleUserId = f.OutsiderId, expectedWeek1Percent = 10, expectedWeek2Percent = 20 } } }, HttpStatusCode.BadRequest),
            "CONSTRUCTION_ASSIGNEE_OUTSIDE_PROJECT");
        (await WithDbAsync(db => db.RollingPlans.AnyAsync(x => x.OperationalProjectId == f.ProjectId))).Should().BeFalse();
        (await SendAsync(HttpMethod.Post, Path(f.ProjectId), Plan(f, f.Monday, 60), HttpStatusCode.Created)).Dispose();
        await ExpectErrorAsync(await SendAsync(HttpMethod.Post, Path(f.ProjectId), Plan(f, f.Monday, 70), HttpStatusCode.Conflict), "ROLLING_PLAN_EXISTS");
    }
    [Fact]
    public async Task Edit_NeedsTheCurrentVersion_AndAMissedUpdateIsRefused()
    {
        var f = await SeedAsync();
        await LoginAsync("SITE_COMMANDER");
        var created = await ReadJsonAsync(await SendAsync(HttpMethod.Post, Path(f.ProjectId), Plan(f, f.Monday, 60), HttpStatusCode.Created));
        var url = $"{Path(f.ProjectId)}/{created.GetProperty("id").GetInt32()}";
        var edit = new { rowVersion = Version(created), lines = ((dynamic)Plan(f, f.Monday, 70)).lines };
        (await SendAsync(HttpMethod.Put, url, edit, HttpStatusCode.OK)).Dispose();
        // A second person still holds the old version and must reload first.
        (await SendAsync(HttpMethod.Put, url, edit, HttpStatusCode.Conflict)).Dispose();
        (await ReadJsonAsync(await Client.GetAsync(url))).GetProperty("lines")[0].GetProperty("expectedWeek1Percent").GetDecimal().Should().Be(70m);
    }
    [Fact]
    public async Task LateCause_CannotBeWrittenOnALineThatIsNotLate()
    {
        var f = await SeedAsync();
        await LoginAsync("SITE_COMMANDER");
        var created = await ReadJsonAsync(await SendAsync(HttpMethod.Post, Path(f.ProjectId), Plan(f, f.Monday, 60), HttpStatusCode.Created));
        var withCause = new { rowVersion = Version(created), lines = new[] { new { taskId = f.ConcreteId, responsibleUserId = f.SiteCommanderId, expectedWeek1Percent = 60, expectedWeek2Percent = 85, lateCause = "Không có lý do" } } };
        await ExpectErrorAsync(await SendAsync(HttpMethod.Put, $"{Path(f.ProjectId)}/{created.GetProperty("id").GetInt32()}", withCause, HttpStatusCode.Conflict), "ROLLING_PLAN_CAUSE_NOT_ALLOWED");
        (await WithDbAsync(db => db.RollingPlanLines.AsNoTracking().AnyAsync(x => x.LateCause != null))).Should().BeFalse();
    }
    [Fact]
    public async Task ChangesToTheExpectedPercentAndTheCause_AreLogged_AndALateLineCannotBeRemoved()
    {
        var f = await SeedAsync();
        await LoginAsync("SITE_COMMANDER");
        // The week starts with the server's own week, not the browser's.
        (await ReadJsonAsync(await Client.GetAsync($"{Path(f.ProjectId)}/prefill"))).GetProperty("weekStart").GetString().Should().Be($"{f.Monday:yyyy-MM-dd}");
        var created = await ReadJsonAsync(await SendAsync(HttpMethod.Post, Path(f.ProjectId), Plan(f, f.Monday, 60), HttpStatusCode.Created));
        var url = $"{Path(f.ProjectId)}/{created.GetProperty("id").GetInt32()}";
        await WithDbAsync(db => ReportAsync(db, f.ConcreteId, 45, f.SiteCommanderId));
        created = await ReadJsonAsync(await Client.GetAsync(url));
        created.GetProperty("lines").EnumerateArray().SelectMany(x => x.GetProperty("changes").EnumerateArray()).Should().BeEmpty();
        // The concrete line is 15 points late, so the plan keeps it.
        var steelOnly = new { rowVersion = Version(created), lines = new[] { new { taskId = f.SteelId, responsibleUserId = f.SiteCommanderId, expectedWeek1Percent = 60, expectedWeek2Percent = 85 } } };
        await ExpectErrorAsync(await SendAsync(HttpMethod.Put, url, steelOnly, HttpStatusCode.BadRequest), "ROLLING_PLAN_LINE_LOCKED");
        (await WithDbAsync(db => db.RollingPlanLines.AsNoTracking().CountAsync(x => x.RollingPlan.OperationalProjectId == f.ProjectId))).Should().Be(2);
        var lineId = created.GetProperty("lines").EnumerateArray().Single(x => x.GetProperty("taskId").GetInt32() == f.ConcreteId).GetProperty("id").GetInt32();
        var withCause = await ReadJsonAsync(await SendAsync(HttpMethod.Patch, $"{url}/lines/{lineId}/late-cause", new { rowVersion = Version(created), lateCause = "Mưa kéo dài" }, HttpStatusCode.OK));
        // Lowering the target to the actual figure is allowed, and both steps stay in the log.
        var lowered = new
        {
            rowVersion = Version(withCause),
            lines = new[]
            {
                new { taskId = f.ConcreteId, responsibleUserId = f.SiteCommanderId, expectedWeek1Percent = 45, expectedWeek2Percent = 85, lateCause = (string?)"Mưa kéo dài" },
                new { taskId = f.SteelId, responsibleUserId = f.SiteCommanderId, expectedWeek1Percent = 60, expectedWeek2Percent = 85, lateCause = (string?)null },
            },
        };
        var edited = await ReadJsonAsync(await SendAsync(HttpMethod.Put, url, lowered, HttpStatusCode.OK));
        var changes = edited.GetProperty("lines").EnumerateArray().Single(x => x.GetProperty("taskId").GetInt32() == f.ConcreteId).GetProperty("changes").EnumerateArray().ToList();
        changes.Select(x => x.GetProperty("field").GetString()).Should().BeEquivalentTo(["LateCause", "ExpectedWeek1Percent"]);
        changes.Single(x => x.GetProperty("field").GetString() == "ExpectedWeek1Percent").Should().Match<JsonElement>(x =>
            x.GetProperty("oldValue").GetString() == "60" && x.GetProperty("newValue").GetString() == "45" && x.GetProperty("changedByName").GetString() != null);
        changes.Single(x => x.GetProperty("field").GetString() == "LateCause").GetProperty("newValue").GetString().Should().Be("Mưa kéo dài");
        // The concrete line is no longer late, but its history keeps it in the plan.
        var withoutConcrete = new { rowVersion = Version(edited), lines = new[] { new { taskId = f.SteelId, responsibleUserId = f.SiteCommanderId, expectedWeek1Percent = 60, expectedWeek2Percent = 85 } } };
        await ExpectErrorAsync(await SendAsync(HttpMethod.Put, url, withoutConcrete, HttpStatusCode.BadRequest), "ROLLING_PLAN_LINE_LOCKED");
    }
    [Fact]
    public async Task ProjectWithoutAPublishedSchedule_CannotBePlanned()
    {
        var f = await SeedAsync(withBaseline: false);
        await LoginAsync("SITE_COMMANDER");
        await ExpectErrorAsync(await SendAsync(HttpMethod.Post, Path(f.ProjectId), Plan(f, f.Monday, 60), HttpStatusCode.BadRequest), "ROLLING_PLAN_NO_BASELINE");
    }
    [Fact]
    public async Task PastWeek_IsFrozen_SoOnlyItsCauseCanBeAdded_AndTheNextWeekNeedsIt()
    {
        var f = await SeedAsync();
        var pastId = await WithDbAsync(async db =>
        {
            await ReportAsync(db, f.ConcreteId, 45, f.SiteCommanderId);
            var plan = new RollingPlan { OperationalProjectId = f.ProjectId, WeekStart = f.Monday.AddDays(-14), BaselineId = f.BaselineId, CreatedByUserId = f.SiteCommanderId, UpdatedByUserId = f.SiteCommanderId };
            plan.Lines.Add(new RollingPlanLine { TaskId = f.ConcreteId, ResponsibleUserId = f.SiteCommanderId, ExpectedWeek1Percent = 60, ExpectedWeek2Percent = 85 });
            db.RollingPlans.Add(plan);
            await db.SaveChangesAsync();
            return plan.Id;
        });
        await LoginAsync("SITE_COMMANDER");
        var closed = await ReadJsonAsync(await Client.GetAsync($"{Path(f.ProjectId)}/{pastId}"));
        closed.GetProperty("isClosed").GetBoolean().Should().BeTrue();
        var line = closed.GetProperty("lines")[0];
        line.GetProperty("actualPercent").GetInt32().Should().Be(45);
        line.GetProperty("needsCause").GetBoolean().Should().BeTrue();
        // Progress moves on, the closed week does not.
        await WithDbAsync(db => ReportAsync(db, f.ConcreteId, 100, f.SiteCommanderId));
        (await ReadJsonAsync(await Client.GetAsync($"{Path(f.ProjectId)}/{pastId}"))).GetProperty("lines")[0].GetProperty("actualPercent").GetInt32().Should().Be(45);
        await ExpectErrorAsync(await SendAsync(HttpMethod.Put, $"{Path(f.ProjectId)}/{pastId}", new { rowVersion = Version(closed), lines = Array.Empty<object>() }, HttpStatusCode.Conflict), "ROLLING_PLAN_CLOSED");
        await ExpectErrorAsync(await SendAsync(HttpMethod.Post, Path(f.ProjectId), Plan(f, f.Monday, 60), HttpStatusCode.BadRequest), "ROLLING_PLAN_CAUSE_REQUIRED");
        var lineId = line.GetProperty("id").GetInt32();
        var withCause = await ReadJsonAsync(await SendAsync(HttpMethod.Patch, $"{Path(f.ProjectId)}/{pastId}/lines/{lineId}/late-cause", new { rowVersion = Version(closed), lateCause = "Mưa kéo dài, đổ bê tông bị hoãn" }, HttpStatusCode.OK));
        withCause.GetProperty("lines")[0].GetProperty("lateCause").GetString().Should().Be("Mưa kéo dài, đổ bê tông bị hoãn");
        (await SendAsync(HttpMethod.Post, Path(f.ProjectId), Plan(f, f.Monday, 60), HttpStatusCode.Created)).Dispose();
        // The next week now exists: the cause of the past week stays as it was written.
        await ExpectErrorAsync(await SendAsync(HttpMethod.Patch, $"{Path(f.ProjectId)}/{pastId}/lines/{lineId}/late-cause", new { rowVersion = Version(withCause), lateCause = "Đổi ý" }, HttpStatusCode.Conflict), "ROLLING_PLAN_CAUSE_NOT_ALLOWED");
        (await WithDbAsync(db => db.RollingPlanLines.AsNoTracking().SingleAsync(x => x.Id == lineId))).LateCause.Should().Be("Mưa kéo dài, đổ bê tông bị hoãn");
    }
    [Fact]
    public async Task TaskInAPlan_CannotBeArchived_AndProjectDeletionRemovesThePlans()
    {
        var f = await SeedAsync();
        await LoginAsync("SITE_COMMANDER");
        (await SendAsync(HttpMethod.Post, Path(f.ProjectId), Plan(f, f.Monday, 60), HttpStatusCode.Created)).Dispose();
        await LoginAsync("PM");
        using var single = await ArchiveAsync(Client, $"/api/construction-tasks/{f.ConcreteId}");
        single.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await ReadJsonAsync(single)).GetProperty("code").GetString().Should().Be("RECORD_SITE_ARCHIVE_BLOCKED");
        using var bulk = await Client.PostAsJsonAsync("/api/construction-tasks/bulk-archive",
            new { ids = new[] { f.ConcreteId, f.SteelId }, reason = "Nhập trùng" });
        var bulkResult = await ReadJsonAsync(bulk);
        bulkResult.GetProperty("archivedIds").GetArrayLength().Should().Be(0);
        bulkResult.GetProperty("failures").GetArrayLength().Should().Be(2);
        (await WithDbAsync(db => db.ConstructionTasks.CountAsync(x => x.OperationalProjectId == f.ProjectId))).Should().Be(2);
        await LoginAsync("SUPER_ADMIN");
        var path = $"/api/operational-projects/{f.ProjectId}";
        var impact = await ReadJsonAsync(await Client.GetAsync(path + "/deletion-impact"));
        impact.GetProperty("items").EnumerateArray().Should().Contain(x => x.GetProperty("key").GetString() == "operations.rollingPlans" && x.GetProperty("count").GetInt32() == 1);
        var rowVersion = await WithDbAsync(db => db.OperationalProjects.Where(x => x.Id == f.ProjectId).Select(x => Convert.ToBase64String(x.RowVersion)).SingleAsync());
        using var deleted = await Client.SendAsync(new HttpRequestMessage(HttpMethod.Delete, path)
        {
            Content = JsonContent.Create(new { planToken = impact.GetProperty("planToken").GetString(), confirmation = impact.GetProperty("requiredConfirmation").GetString(), rowVersion }),
        });
        deleted.StatusCode.Should().BeOneOf(HttpStatusCode.NoContent, HttpStatusCode.Accepted);
        (await WithDbAsync(db => db.RollingPlans.AnyAsync(x => x.OperationalProjectId == f.ProjectId))).Should().BeFalse();
        (await WithDbAsync(db => db.RollingPlanLines.AnyAsync(x => x.TaskId == f.ConcreteId))).Should().BeFalse();
    }
    private sealed record Fixture(int ProjectId, int BaselineId, int ConcreteId, int SteelId, int SiteCommanderId, int OutsiderId, DateOnly Monday, DateOnly TaskStart);
    private Task<Fixture> SeedAsync(bool withBaseline = true) => WithDbAsync(async db =>
    {
        string[] members = ["SITE_COMMANDER", "SITE_QAQC", "PM", "DEPT_HEAD:CONSTRUCTION"];
        var phones = members.Append("ARCHITECT").Select(code => TestDataSeeder.BusinessRolePhonesByCode[code]).ToList();
        var users = await db.Users.Where(x => phones.Contains(x.PhoneNumber!)).ToListAsync();
        int Id(string code) => users.Single(x => x.PhoneNumber == TestDataSeeder.BusinessRolePhonesByCode[code]).Id;
        if (!await db.SiteSettings.AnyAsync()) db.SiteSettings.Add(new SiteSettings());
        await db.SaveChangesAsync();
        db.SiteSettings.First().CmScheduleDelayThresholdPercent = 5m;
        var monday = RollingPlanMath.MondayOf(DateOnly.FromDateTime(DisplaySettings.TodayIn(await DisplaySettings.ZoneAsync(db, default))));
        var project = new OperationalProject
        {
            Code = UniqueSlug("PJ-RP").ToUpperInvariant(),
            Name = "Nhà máy Long An giai đoạn 2",
            ProjectManagerUserId = Id("PM"),
            Status = OperationalProjectStatus.Active,
            Customer = new Customer { Name = "Chủ đầu tư Long An", Type = CustomerType.Company, SourceCode = "referral", Contacts = [new() { FullName = "Liên hệ", Phone = "0912345678", IsPrimary = true }] },
        };
        db.OperationalProjects.Add(project);
        await db.SaveChangesAsync();
        foreach (var role in members)
            db.OperationalProjectMembers.Add(new OperationalProjectMember { OperationalProjectId = project.Id, UserId = Id(role), Position = role, StartedAt = DateTime.UtcNow.AddDays(-1), CreatedByUserId = Id("PM"), UpdatedByUserId = Id("PM") });
        var start = monday.AddDays(-2);
        ConstructionTask Task(string wbs, string name) => new() { OperationalProjectId = project.Id, TaskCode = "TC-" + wbs, Wbs = wbs, Name = name, PlannedStart = start, PlannedEnd = monday.AddDays(10) };
        var tasks = new[] { Task("1.1", "Đổ bê tông sàn tầng 2"), Task("1.2", "Lắp cốt thép tầng 3") };
        db.ConstructionTasks.AddRange(tasks);
        await db.SaveChangesAsync();
        var baselineId = 0;
        if (withBaseline)
        {
            var revision = new ProjectScheduleRevision { OperationalProjectId = project.Id, Version = 1, Status = ProjectScheduleRevisionStatus.Published, CreatedByUserId = Id("PM") };
            db.ProjectScheduleRevisions.Add(revision);
            await db.SaveChangesAsync();
            var lines = tasks.Select(task => new CmScheduleLine(task.Id, null, Guid.NewGuid(), task.Wbs!, task.Name, start, task.PlannedEnd, start, task.PlannedEnd, 50, true, [])).ToList();
            var baseline = new CmScheduleBaseline
            {
                OperationalProjectId = project.Id,
                Version = 1,
                Status = "Published",
                CrmRevisionId = revision.Id,
                SiteManagerUserId = Id("SITE_COMMANDER"),
                ApproverUserId = Id("PM"),
                CreatedByUserId = Id("PM"),
                ItemsJson = System.Text.Json.JsonSerializer.Serialize(lines),
            };
            db.CmScheduleBaselines.Add(baseline);
            await db.SaveChangesAsync();
            baselineId = baseline.Id;
        }
        return new Fixture(project.Id, baselineId, tasks[0].Id, tasks[1].Id, Id("SITE_COMMANDER"), Id("ARCHITECT"), monday, start);
    });
    private static async Task ReportAsync(AppDbContext db, int taskId, int percent, int reporter)
    {
        var task = await db.ConstructionTasks.SingleAsync(x => x.Id == taskId);
        task.ProgressPercent = percent; task.ProgressReportedAt = DateTime.UtcNow; task.ProgressReportedByUserId = reporter;
        await db.SaveChangesAsync();
    }
    private static object Plan(Fixture f, DateOnly week, decimal week1) => new
    {
        weekStart = week.ToString("yyyy-MM-dd"),
        lines = new[] { f.ConcreteId, f.SteelId }.Select(id => new { taskId = id, responsibleUserId = f.SiteCommanderId, expectedWeek1Percent = week1, expectedWeek2Percent = 85 }).ToArray(),
    };
    private static string Path(int projectId) => $"/api/operational-projects/{projectId}/construction/rolling-plans";
    private static string Version(JsonElement json) => json.GetProperty("rowVersion").GetString()!;
    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string url, object body, HttpStatusCode expected)
    {
        using var request = new HttpRequestMessage(method, url) { Content = JsonContent.Create(body) };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        var response = await Client.SendAsync(request);
        response.StatusCode.Should().Be(expected, await response.Content.ReadAsStringAsync());
        return response;
    }
    private static async Task ExpectErrorAsync(HttpResponseMessage response, string code)
    {
        using (response) (await ReadJsonAsync(response)).GetProperty("code").GetString().Should().Be(code);
    }
    private async Task LoginAsync(string role)
    {
        Client.DefaultRequestHeaders.Authorization = null;
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, role));
    }
}
