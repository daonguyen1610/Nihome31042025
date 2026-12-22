using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NihomeBackend.Models;
using NihomeBackend.Services;

namespace NihomeBackend.IntegrationTests.Controllers;

/// <summary>BB-13 meeting minutes, their tasks and the weekly summary (QT-08 step 5), with the default role grants.</summary>
public sealed class ProjectMeetingsControllerTests(NihomeWebApplicationFactory factory) : IntegrationTestBase(factory)
{
    [Fact]
    public async Task PmRecordsMinutes_AssignsATask_LinkedBothWays_AndAResendMakesNoSecondTask()
    {
        var seed = await SeedAsync();
        await LoginAsync("PM");
        var minute = await CreateAsync(seed.ProjectId, "Chốt bản vẽ mặt bằng tầng 1", "Kiểm tra tiến độ cốp pha");
        var conclusion = minute.GetProperty("conclusions")[0];
        var url = TaskUrl(seed.ProjectId, minute.GetProperty("id").GetInt32(), conclusion.GetProperty("id").GetInt32());
        var body = new { assigneeUserId = seed.ArchitectId, confirmerUserId = seed.PmId, dueOn = Day(7) };

        var first = await ReadJsonAsync(await PostAsync(url, body));
        var second = await ReadJsonAsync(await PostAsync(url, body));

        var task = first.GetProperty("conclusions")[0].GetProperty("task");
        var taskId = task.GetProperty("taskId").GetInt32();
        var packageId = task.GetProperty("workPackageId").GetInt32();
        task.GetProperty("dueOn").GetString().Should().Be(Day(7));
        second.GetProperty("conclusions")[0].GetProperty("task").GetProperty("taskId").GetInt32().Should().Be(taskId);
        (await WithDbAsync(db => db.DepartmentWorkTasks.CountAsync(x => x.WorkPackage.OperationalProjectId == seed.ProjectId)))
            .Should().Be(1);
        (await WithDbAsync(db => db.Notifications.AnyAsync(x => x.UserId == seed.ArchitectId && x.RefEntityId == taskId)))
            .Should().BeTrue("the assignee is told about the new task");

        var package = await ReadJsonAsync(await Client.GetAsync($"/api/work-packages/{packageId}"));
        var source = package.GetProperty("tasks")[0].GetProperty("meetingSource");
        source.GetProperty("minuteId").GetInt32().Should().Be(minute.GetProperty("id").GetInt32());
        source.GetProperty("operationalProjectId").GetInt32().Should().Be(seed.ProjectId);
    }

    [Fact]
    public async Task EditingKeepsHistory_LocksAConclusionThatHasATask_AndRefusesAStaleVersion()
    {
        var seed = await SeedAsync();
        await LoginAsync("PM");
        var minute = await CreateAsync(seed.ProjectId, "Đặt vật tư đợt 2", "Nghiệm thu móng");
        var minuteId = minute.GetProperty("id").GetInt32();
        var first = minute.GetProperty("conclusions")[0].GetProperty("id").GetInt32();
        var second = minute.GetProperty("conclusions")[1].GetProperty("id").GetInt32();
        var withTask = await ReadJsonAsync(await PostAsync(TaskUrl(seed.ProjectId, minuteId, first),
            new { assigneeUserId = seed.ArchitectId, confirmerUserId = seed.PmId, dueOn = Day(3) }));
        var url = $"{Path(seed.ProjectId)}/{minuteId}";
        object Edit(string firstText, string secondText, string rowVersion) => new
        {
            meetingDate = Day(0),
            title = "Họp tuần đã sửa",
            conclusions = new[] { new { id = first, text = firstText }, new { id = second, text = secondText } },
            rowVersion,
        };

        using (var locked = await Client.PutAsJsonAsync(url, Edit("Đổi nội dung", "Nghiệm thu móng", Version(withTask))))
        {
            locked.StatusCode.Should().Be(HttpStatusCode.Conflict);
            (await locked.Content.ReadAsStringAsync()).Should().Contain("MEETING_CONCLUSION_LOCKED");
        }
        using var saved = await Client.PutAsJsonAsync(url, Edit("Đặt vật tư đợt 2", "Nghiệm thu móng và giằng", Version(withTask)));
        saved.StatusCode.Should().Be(HttpStatusCode.OK, await saved.Content.ReadAsStringAsync());
        var updated = await ReadJsonAsync(saved);
        updated.GetProperty("title").GetString().Should().Be("Họp tuần đã sửa");
        updated.GetProperty("history")[0].GetProperty("before").GetProperty("conclusions")[1].GetString()
            .Should().Be("Nghiệm thu móng");

        using var stale = await Client.PutAsJsonAsync(url, Edit("Đặt vật tư đợt 2", "Ghi đè", Version(withTask)));
        stale.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task PeopleOutsideTheProject_CannotReadOrWrite()
    {
        var seed = await SeedAsync();

        await LoginAsync("SITE_QS");
        using (var hidden = await Client.GetAsync(Path(seed.ProjectId))) hidden.StatusCode.Should().Be(HttpStatusCode.NotFound);
        using (var hidden = await Client.GetAsync($"{Path(seed.ProjectId)}/weekly-summary"))
            hidden.StatusCode.Should().Be(HttpStatusCode.NotFound);

        // A team member without the manage permission reads but does not write.
        await LoginAsync("ARCHITECT");
        (await ReadJsonAsync(await Client.GetAsync(Path(seed.ProjectId)))).GetProperty("canManage").GetBoolean().Should().BeFalse();
        (await PostAsync(Path(seed.ProjectId), Minutes("Không được ghi"), HttpStatusCode.Forbidden)).Dispose();

        // Holding the permission and seeing every Project is not enough without a place on the team.
        await LoginAsync("ADMIN");
        using var refused = await PostAsync(Path(seed.ProjectId), Minutes("Không được ghi"), HttpStatusCode.Forbidden);
        (await refused.Content.ReadAsStringAsync()).Should().Contain("MEETING_NOT_ON_TEAM");
    }

    [Fact]
    public async Task APersonOutsideTheTeam_CannotBeGivenATask()
    {
        var seed = await SeedAsync();
        await LoginAsync("PM");
        var minute = await CreateAsync(seed.ProjectId, "Chốt mẫu gạch");

        using var refused = await PostAsync(
            TaskUrl(seed.ProjectId, minute.GetProperty("id").GetInt32(), minute.GetProperty("conclusions")[0].GetProperty("id").GetInt32()),
            new { assigneeUserId = seed.OutsiderId, confirmerUserId = seed.PmId, dueOn = Day(3) }, HttpStatusCode.BadRequest);

        (await refused.Content.ReadAsStringAsync()).Should().Contain("MEETING_ASSIGNEE_INVALID");
    }

    [Fact]
    public async Task AWeekWithNothingSendsNoNotice_AndOverdueWorkIsReportedOncePerWeek()
    {
        var seed = await SeedAsync();
        await LoginAsync("PM");
        var empty = await ReadJsonAsync(await Client.GetAsync($"{Path(seed.ProjectId)}/weekly-summary"));
        empty.GetProperty("completed").GetArrayLength().Should().Be(0);
        empty.GetProperty("overdue").GetArrayLength().Should().Be(0);
        empty.GetProperty("pendingApprovals").GetArrayLength().Should().Be(0);

        var monday = WeeklySummaryService.MondayOf(DateOnly.FromDateTime(DateTime.UtcNow)).AddDays(7);
        // 03:00 UTC is 10:00 in the default Vietnam time zone, after the default 07:00.
        DateTime At(DateOnly day) => day.ToDateTime(new TimeOnly(3, 0), DateTimeKind.Utc);
        await SendAsync(At(monday));
        (await NoticesAsync(seed)).Should().Be(0);

        var minute = await CreateAsync(seed.ProjectId, "Nộp hồ sơ xin phép");
        await ReadJsonAsync(await PostAsync(
            TaskUrl(seed.ProjectId, minute.GetProperty("id").GetInt32(), minute.GetProperty("conclusions")[0].GetProperty("id").GetInt32()),
            new { assigneeUserId = seed.ArchitectId, confirmerUserId = seed.PmId, dueOn = Day(0) }));

        await SendAsync(At(monday));
        (await NoticesAsync(seed)).Should().Be(0, "this week was already judged");
        await SendAsync(At(monday.AddDays(7)));
        await SendAsync(At(monday.AddDays(8)));
        (await NoticesAsync(seed)).Should().Be(1);
    }

    private sealed record Seed(int ProjectId, int PmId, int ArchitectId, int OutsiderId);

    private Task<Seed> SeedAsync() => WithDbAsync(async db =>
    {
        Task<ApplicationUser> UserAsync(string role)
        {
            var phone = TestDataSeeder.BusinessRolePhonesByCode[role];
            return db.Users.SingleAsync(x => x.PhoneNumber == phone);
        }
        var pm = await UserAsync("PM");
        var architect = await UserAsync("ARCHITECT");
        var outsider = await UserAsync("SITE_QS");
        // A work task needs the department group of its people, which a business user has in the real data.
        var groupId = await db.RoleGroups.Select(x => x.Id).FirstAsync();
        pm.DepartmentRoleGroupId ??= groupId;
        architect.DepartmentRoleGroupId ??= groupId;
        var project = new OperationalProject
        {
            Code = UniqueSlug("PJ-BB").ToUpperInvariant(),
            Name = "Nhà xưởng họp tuần",
            Customer = new Customer
            {
                Name = "Meeting customer",
                Type = CustomerType.Company,
                SourceCode = "referral",
                Contacts = [new() { FullName = "Meeting contact", Phone = "0912345678", IsPrimary = true }],
            },
            ProjectManagerUserId = pm.Id,
            Status = OperationalProjectStatus.Active,
        };
        db.OperationalProjects.Add(project);
        await db.SaveChangesAsync();
        db.OperationalProjectMembers.Add(new OperationalProjectMember
        {
            OperationalProjectId = project.Id,
            UserId = architect.Id,
            Position = "Kiến trúc sư",
            StartedAt = DateTime.UtcNow.AddDays(-1),
            CreatedByUserId = pm.Id,
            UpdatedByUserId = pm.Id,
        });
        await db.SaveChangesAsync();
        return new Seed(project.Id, pm.Id, architect.Id, outsider.Id);
    });

    private async Task SendAsync(DateTime utcNow)
    {
        using var scope = Factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<IWeeklySummaryService>().SendDueAsync(utcNow);
    }

    private Task<int> NoticesAsync(Seed seed) => WithDbAsync(db => db.Notifications.CountAsync(x =>
        x.UserId == seed.PmId && x.TemplateCode == WeeklySummaryService.TemplateCode && x.RefEntityId == seed.ProjectId));

    private static string Path(int projectId) => $"/api/operational-projects/{projectId}/meetings";

    private static string TaskUrl(int projectId, int minuteId, int conclusionId) =>
        $"{Path(projectId)}/{minuteId}/conclusions/{conclusionId}/task";

    private static string Day(int offset) => DateTime.UtcNow.AddHours(7).AddDays(offset).ToString("yyyy-MM-dd");

    private static string Version(JsonElement json) => json.GetProperty("rowVersion").GetString()!;

    private static object Minutes(params string[] conclusions) => new
    {
        meetingDate = Day(0),
        title = "Họp tuần công trường",
        attendees = "PM, kiến trúc sư",
        conclusions = conclusions.Select(text => new { text }).ToArray(),
    };

    private async Task<JsonElement> CreateAsync(int projectId, params string[] conclusions) =>
        await ReadJsonAsync(await PostAsync(Path(projectId), Minutes(conclusions)));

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
}
