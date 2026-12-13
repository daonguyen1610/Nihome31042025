using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Services;

namespace NihomeBackend.IntegrationTests.Controllers;

/// <summary>
/// "Liên quan" in Việc của tôi: a work task shows for the people copied on it and for the people who do
/// the tasks before or after it, and they hear when its status changes. Also checks that an internal
/// work package outside any project works for a department other than Thiết kế (row 7, item b).
/// </summary>
public sealed class MyWorkRelatedTests(NihomeWebApplicationFactory factory) : IntegrationTestBase(factory)
{
    [Fact]
    public async Task RelatedTask_ShowsForCcAndLinkedAssignees_TheyCannotMoveIt_AndHearWhenItsStatusChanges()
    {
        var (packageId, drawing, coordination) = await SeedLinkedTasksAsync();
        var (architect, mep, siteQs) = await WithDbAsync(async db => (
            await PendingApprovalFixture.UserIdAsync(db, "ARCHITECT"),
            await PendingApprovalFixture.UserIdAsync(db, "MEP_ENGINEER"),
            await PendingApprovalFixture.UserIdAsync(db, "SITE_QS")));

        // KTS does the drawing; it is copied to the QS công trường; the MEP coordination task follows it.
        (await RelationAsync("SITE_QS", drawing)).Should().Be("Related");
        (await RelationAsync("MEP_ENGINEER", drawing)).Should().Be("Related", "MEP does the task that follows it");
        (await RelationAsync("ARCHITECT", coordination)).Should().Be("Related", "the KTS does the task before it");
        (await RelationAsync("ARCHITECT", drawing)).Should().Be("Assigned", "its own assignee sees it as assigned, not related");
        (await RelationAsync("SITE_QS", coordination)).Should().BeNull("being copied on one task does not reach the next one");

        await LoginAsync("SITE_QS");
        var rowVersion = await RowVersionAsync(drawing);
        using (var moved = await SendAsync(HttpMethod.Put, $"/api/work-packages/{packageId}/tasks/{drawing}/progress",
                   new { status = "InProgress", progressPercent = 10, rowVersion }))
            moved.IsSuccessStatusCode.Should().BeFalse("a related person follows the task but does not work on it");

        await LoginAsync("ARCHITECT");
        using (var started = await SendAsync(HttpMethod.Put, $"/api/work-packages/{packageId}/tasks/{drawing}/progress",
                   new { status = "InProgress", progressPercent = 20, rowVersion }))
            started.StatusCode.Should().Be(HttpStatusCode.OK, await started.Content.ReadAsStringAsync());

        var notified = await WithDbAsync(db => db.Notifications.AsNoTracking()
            .Where(item => item.RefEntityId == drawing && item.TemplateCode == DepartmentWorkPackageService.RelatedStatusChangedTemplate)
            .Select(item => item.UserId).ToListAsync());
        notified.Should().BeEquivalentTo(new[] { siteQs, mep });
        notified.Should().NotContain(architect);

        // A progress update that keeps the status sends nothing new.
        using (var again = await SendAsync(HttpMethod.Put, $"/api/work-packages/{packageId}/tasks/{drawing}/progress",
                   new { status = "InProgress", progressPercent = 40, rowVersion = await RowVersionAsync(drawing) }))
            again.StatusCode.Should().Be(HttpStatusCode.OK);
        (await WithDbAsync(db => db.Notifications.AsNoTracking().CountAsync(item => item.RefEntityId == drawing
            && item.TemplateCode == DepartmentWorkPackageService.RelatedStatusChangedTemplate))).Should().Be(2);
    }

    [Fact]
    public async Task InternalPackageOutsideProjects_WorksForAnotherDepartment_FromAssignmentToConfirmation()
    {
        var (head, procurementGroup, constructionGroup, engineer, confirmer) = await WithDbAsync(async db => (
            await PendingApprovalFixture.UserIdAsync(db, "DEPT_HEAD:PROCUREMENT"),
            await PendingApprovalFixture.DepartmentIdAsync(db, "DEPT_HEAD:PROCUREMENT"),
            await db.RoleGroups.Where(group => group.Code == "CONSTRUCTION").Select(group => group.Id).SingleAsync(),
            await PendingApprovalFixture.UserIdAsync(db, "TENDER_QS"),
            await PendingApprovalFixture.UserIdAsync(db, "DEPT_HEAD:CONSTRUCTION")));

        await LoginAsync("DEPT_HEAD:PROCUREMENT");
        using var created = await SendAsync(HttpMethod.Post, "/api/work-packages", new
        {
            kind = "Internal",
            purpose = "General",
            name = "Đào tạo an toàn lao động quý IV",
            departmentRoleGroupId = procurementGroup,
            leadUserId = head,
            participantDepartmentRoleGroupIds = new[] { constructionGroup },
        });
        created.StatusCode.Should().Be(HttpStatusCode.Created, await created.Content.ReadAsStringAsync());
        var package = await ReadJsonAsync(created);
        var packageId = package.GetProperty("id").GetInt32();
        using var added = await SendAsync(HttpMethod.Post, $"/api/work-packages/{packageId}/tasks", new
        {
            wbsCode = "AT-01",
            title = "Tổ chức buổi huấn luyện an toàn cho đội thi công",
            assigneeUserId = engineer,
            approverUserId = confirmer,
            departmentRoleGroupId = constructionGroup,
            plannedStart = DateTime.UtcNow.Date,
            plannedEnd = DateTime.UtcNow.Date.AddDays(3),
        });
        added.StatusCode.Should().Be(HttpStatusCode.Created, await added.Content.ReadAsStringAsync());
        var taskId = (await ReadJsonAsync(added)).GetProperty("id").GetInt32();
        package = await ReadJsonAsync(await Client.GetAsync($"/api/work-packages/{packageId}"));
        using (var active = await SendAsync(HttpMethod.Put, $"/api/work-packages/{packageId}", new
        {
            name = package.GetProperty("name").GetString(),
            status = "Active",
            rowVersion = package.GetProperty("rowVersion").GetString(),
        }))
            active.StatusCode.Should().Be(HttpStatusCode.OK, await active.Content.ReadAsStringAsync());

        await LoginAsync("TENDER_QS");
        using (var started = await SendAsync(HttpMethod.Put, $"/api/work-packages/{packageId}/tasks/{taskId}/progress",
                   new { status = "InProgress", progressPercent = 50, rowVersion = await RowVersionAsync(taskId) }))
            started.StatusCode.Should().Be(HttpStatusCode.OK, await started.Content.ReadAsStringAsync());
        using (var done = await SendAsync(HttpMethod.Put, $"/api/work-packages/{packageId}/tasks/{taskId}/progress",
                   new { status = "Completed", progressPercent = 100, rowVersion = await RowVersionAsync(taskId) }))
        {
            done.StatusCode.Should().Be(HttpStatusCode.OK, await done.Content.ReadAsStringAsync());
            (await ReadJsonAsync(done)).GetProperty("status").GetString().Should().Be("Completed");
        }

        await LoginAsync("DEPT_HEAD:CONSTRUCTION");
        var waiting = (await ReadJsonAsync(await Client.GetAsync("/api/my-work/approvals"))).GetProperty("items").EnumerateArray();
        waiting.Should().Contain(item => item.GetProperty("source").GetString() == "TaskConfirmation"
            && item.GetProperty("id").GetInt32() == taskId, "the task waits for the confirmer the assigner picked (Chờ xác nhận)");
        using var verified = await SendAsync(HttpMethod.Post, $"/api/work-packages/{packageId}/tasks/{taskId}/verify",
            new { confirm = true, rowVersion = await WithDbAsync(db => db.DepartmentWorkTasks.AsNoTracking().Where(item => item.Id == taskId).Select(item => item.RowVersion).SingleAsync()) });
        verified.StatusCode.Should().Be(HttpStatusCode.OK, await verified.Content.ReadAsStringAsync());
        (await ReadJsonAsync(verified)).GetProperty("status").GetString().Should().Be("Verified");
    }

    /// <summary>A Thiết kế package: the drawing (KTS, copied to the QS công trường), then MEP coordination after it.</summary>
    private Task<(int PackageId, int Drawing, int Coordination)> SeedLinkedTasksAsync() => WithDbAsync(async db =>
    {
        var head = await UserAsync(db, "DEPT_HEAD:DESIGN");
        var today = await DisplaySettings.TodayAsync(db, CancellationToken.None);
        var start = today.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var package = new DepartmentWorkPackage
        {
            Code = PendingApprovalFixture.Unique("WP-LQ"),
            Kind = WorkPackageKind.Internal,
            Name = "Hồ sơ thiết kế văn phòng điều hành",
            Status = WorkPackageStatus.Active,
            DepartmentRoleGroupId = head.DepartmentRoleGroupId!.Value,
            LeadUserId = head.Id,
            CreatedByUserId = head.Id,
            UpdatedByUserId = head.Id,
        };
        DepartmentWorkTask Task(string wbs, string title, int assignee) => new()
        {
            WbsCode = wbs,
            Title = title,
            DepartmentRoleGroupId = head.DepartmentRoleGroupId!.Value,
            AssigneeUserId = assignee,
            PlannedStart = start,
            PlannedEnd = start.AddDays(5),
            CreatedByUserId = head.Id,
            UpdatedByUserId = head.Id,
        };
        var drawing = Task("TK-01", "Bản vẽ mặt bằng tầng 1", (await UserAsync(db, "ARCHITECT")).Id);
        drawing.CcUsers.Add(new DepartmentWorkTaskCc { UserId = (await UserAsync(db, "SITE_QS")).Id });
        var coordination = Task("TK-02", "Phối hợp MEP theo mặt bằng tầng 1", (await UserAsync(db, "MEP_ENGINEER")).Id);
        package.Tasks.Add(drawing);
        package.Tasks.Add(coordination);
        db.DepartmentWorkPackages.Add(package);
        await db.SaveChangesAsync();
        db.DepartmentWorkTaskDependencies.Add(new DepartmentWorkTaskDependency
        {
            WorkTaskId = coordination.Id,
            PredecessorTaskId = drawing.Id,
        });
        await db.SaveChangesAsync();
        return (package.Id, drawing.Id, coordination.Id);
    });

    private static Task<ApplicationUser> UserAsync(AppDbContext db, string role)
    {
        var phone = TestDataSeeder.BusinessRolePhonesByCode[role];
        return db.Users.AsNoTracking().SingleAsync(user => user.PhoneNumber == phone);
    }

    private async Task<string?> RelationAsync(string role, int taskId)
    {
        await LoginAsync(role);
        var items = (await ReadJsonAsync(await Client.GetAsync("/api/my-work"))).GetProperty("items").EnumerateArray();
        return items.Where(item => item.GetProperty("source").GetString() == "WorkTask" && item.GetProperty("id").GetInt32() == taskId)
            .Select(item => item.GetProperty("relation").GetString()).SingleOrDefault();
    }

    /// <summary>The task's row version as the signed-in person's Việc của tôi gives it.</summary>
    private async Task<string> RowVersionAsync(int taskId)
    {
        var from = DateTime.UtcNow.Date.AddDays(-7).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        var to = DateTime.UtcNow.Date.AddDays(14).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        var items = (await ReadJsonAsync(await Client.GetAsync($"/api/my-work?from={from}&to={to}"))).GetProperty("items").EnumerateArray();
        return items.Single(item => item.GetProperty("source").GetString() == "WorkTask" && item.GetProperty("id").GetInt32() == taskId)
            .GetProperty("rowVersion").GetString()!;
    }

    private async Task LoginAsync(string role)
    {
        Client.DefaultRequestHeaders.Authorization = null;
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, role));
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, object body)
    {
        using var request = new HttpRequestMessage(method, path) { Content = JsonContent.Create(body) };
        request.Headers.TryAddWithoutValidation("Idempotency-Key", Guid.NewGuid().ToString("N"));
        return await Client.SendAsync(request);
    }
}
