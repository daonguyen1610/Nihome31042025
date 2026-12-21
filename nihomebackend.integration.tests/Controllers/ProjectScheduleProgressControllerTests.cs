using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.IntegrationTests.Infrastructure;
using NihomeBackend.Models;

namespace NihomeBackend.IntegrationTests.Controllers;

/// <summary>Issue #644: plan against actual for the published master schedule.</summary>
public sealed class ProjectScheduleProgressControllerTests : IntegrationTestBase
{
    public ProjectScheduleProgressControllerTests(NihomeWebApplicationFactory factory) : base(factory) { }

    [Fact]
    public async Task Progress_says_not_published_while_no_schedule_is_published()
    {
        var (projectId, _) = await SeedAsync(publish: false);
        await AuthenticateAsync("PM");

        using var response = await Client.GetAsync($"/api/operational-projects/{projectId}/master-schedule/progress");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await ReadJsonAsync(response)).GetProperty("status").GetString().Should().Be("NotPublished");
    }

    [Fact]
    public async Task The_department_that_linked_work_reads_the_plan_against_actual_and_sees_no_quantity()
    {
        var (projectId, _) = await SeedAsync();
        await AuthenticateAsync(WorkTaskFixture.AssigneeRole);

        using var response = await Client.GetAsync($"/api/operational-projects/{projectId}/master-schedule/progress");

        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        var body = await ReadJsonAsync(response);
        body.GetProperty("planPercent").GetDecimal().Should().Be(100m);
        body.GetProperty("actualPercent").GetDecimal().Should().Be(40m);
        body.GetProperty("delayPercent").GetDecimal().Should().Be(60m);
        body.GetProperty("status").GetString().Should().Be("Delayed");
        body.GetProperty("thresholdPercent").GetDecimal().Should().Be(5m);
        body.GetProperty("quantity").GetProperty("state").GetString().Should().Be("Hidden");
        var row = body.GetProperty("rows").EnumerateArray().Single();
        row.GetProperty("wbsCode").GetString().Should().Be("1.1");
        row.GetProperty("status").GetString().Should().Be("Delayed");
    }

    [Fact]
    public async Task A_linked_person_whose_project_view_permission_was_revoked_is_refused()
    {
        var (projectId, _) = await SeedAsync();
        var grant = await WithDbAsync(async db =>
        {
            var role = await db.Roles.SingleAsync(item => item.Code == WorkTaskFixture.AssigneeRole);
            var permission = await db.RolePermissions.Include(item => item.Permission).SingleAsync(item =>
                item.RoleId == role.Id && item.Permission.Module == "operations.projects" && item.Permission.Action == "view");
            db.RolePermissions.Remove(permission);
            await db.SaveChangesAsync();
            return permission;
        });
        try
        {
            await AuthenticateAsync(WorkTaskFixture.AssigneeRole);

            using var response = await Client.GetAsync($"/api/operational-projects/{projectId}/master-schedule/progress");

            response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        }
        finally
        {
            await WithDbAsync(async db =>
            {
                if (!await db.RolePermissions.AnyAsync(item => item.RoleId == grant.RoleId && item.PermissionId == grant.PermissionId))
                    db.RolePermissions.Add(new NihomeBackend.Models.Rbac.RolePermission { RoleId = grant.RoleId, PermissionId = grant.PermissionId });
                await db.SaveChangesAsync();
            });
        }
    }

    [Fact]
    public async Task Someone_with_no_link_to_the_project_gets_not_found()
    {
        var (projectId, _) = await SeedAsync();
        await AuthenticateAsync("WAREHOUSE");

        using var response = await Client.GetAsync($"/api/operational-projects/{projectId}/master-schedule/progress");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Linked_work_opens_the_source_task_only_for_an_authorized_reader_of_the_published_leaf()
    {
        var (projectId, _) = await SeedAsync();
        var task = await WithDbAsync(db => db.DepartmentWorkTasks
            .Where(item => item.WorkPackage.OperationalProjectId == projectId)
            .Select(item => new { item.Id, item.WorkPackageId, item.ProjectScheduleNodeId, item.Title }).SingleAsync());
        var path = $"/api/operational-projects/{projectId}/master-schedule/progress";

        await AuthenticateAsync(WorkTaskFixture.AssigneeRole);
        using var response = await Client.GetAsync($"{path}/1/items/{task.ProjectScheduleNodeId}/work");
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        var work = (await ReadJsonAsync(response)).EnumerateArray().Single();
        work.GetProperty("title").GetString().Should().Be(task.Title);
        work.GetProperty("progressPercent").GetInt32().Should().Be(40);
        work.GetProperty("href").GetString().Should().Be($"/admin/work-packages/{task.WorkPackageId}?taskId={task.Id}");

        using var stale = await Client.GetAsync($"{path}/2/items/{task.ProjectScheduleNodeId}/work");
        stale.StatusCode.Should().Be(HttpStatusCode.NotFound);
        await AuthenticateAsync("WAREHOUSE");
        using var denied = await Client.GetAsync($"{path}/1/items/{task.ProjectScheduleNodeId}/work");
        denied.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Deleting_the_project_discloses_and_removes_the_daily_snapshots()
    {
        var (projectId, revisionId) = await SeedAsync();
        await WithDbAsync(async db =>
        {
            db.ProjectScheduleProgressSnapshots.Add(new ProjectScheduleProgressSnapshot
            {
                OperationalProjectId = projectId,
                RevisionId = revisionId,
                AsOfDate = new DateOnly(2026, 6, 15),
                PlanPercent = 100,
                ActualPercent = 40,
                DelayPercent = 60,
                ThresholdPercent = 5,
                IsDelayed = true,
            });
            db.ProjectScheduleOverruns.Add(new ProjectScheduleOverrun
            {
                OperationalProjectId = projectId,
                Source = "WorkTask",
                TaskId = 1,
                NodeId = Guid.NewGuid(),
                RevisionVersion = 1,
                WbsCode = "1.1",
                ItemEnd = new DateOnly(2026, 1, 11),
                TaskEnd = new DateOnly(2026, 1, 20),
                DaysOver = 9,
                Reason = "Chờ vật tư",
                RecordedByName = "Trưởng bộ phận",
            });
            await db.SaveChangesAsync();
        });
        await AuthenticateAsync("SUPER_ADMIN");
        var path = $"/api/operational-projects/{projectId}";

        var impact = await ReadJsonAsync(await Client.GetAsync(path + "/deletion-impact"));
        impact.GetProperty("items").EnumerateArray().Should().Contain(item =>
            item.GetProperty("key").GetString() == "operations.projectScheduleProgressSnapshots" &&
            item.GetProperty("count").GetInt32() == 1);
        impact.GetProperty("items").EnumerateArray().Should().Contain(item =>
            item.GetProperty("key").GetString() == "operations.projectScheduleOverruns");
        var rowVersion = await WithDbAsync(db => db.OperationalProjects.Where(item => item.Id == projectId)
            .Select(item => Convert.ToBase64String(item.RowVersion)).SingleAsync());
        using var deleted = await Client.SendAsync(new HttpRequestMessage(HttpMethod.Delete, path)
        {
            Content = JsonContent.Create(new
            {
                planToken = impact.GetProperty("planToken").GetString(),
                confirmation = impact.GetProperty("requiredConfirmation").GetString(),
                rowVersion,
            }),
        });

        deleted.StatusCode.Should().BeOneOf(new[] { HttpStatusCode.NoContent, HttpStatusCode.Accepted },
            await deleted.Content.ReadAsStringAsync());
        (await WithDbAsync(db => db.ProjectScheduleProgressSnapshots.AnyAsync(item => item.OperationalProjectId == projectId)))
            .Should().BeFalse();
    }

    private Task AuthenticateAsync(string roleCode) => AuthTestHelper.AuthenticateAsync(
        Client, client => AuthTestHelper.LoginAsRoleAsync(client, roleCode));

    private Task<int> UserIdAsync(string roleCode)
    {
        var phone = roleCode == "SUPER_ADMIN"
            ? TestDataSeeder.SuperAdminPhone
            : TestDataSeeder.BusinessRolePhonesByCode[roleCode];
        return WithDbAsync(db => db.Users.Where(user => user.PhoneNumber == phone).Select(user => user.Id).SingleAsync());
    }

    /// <summary>One leaf item that ended long ago and one linked task at 40%, so the plan is 100%.</summary>
    private async Task<(int ProjectId, int RevisionId)> SeedAsync(bool publish = true)
    {
        var managerId = await UserIdAsync("PM");
        var authorId = await UserIdAsync("SUPER_ADMIN");
        return await WithDbAsync(async db =>
        {
            var customer = new Customer { Name = $"Progress customer {Guid.NewGuid():N}", Type = CustomerType.Company, SourceCode = "referral" };
            db.Customers.Add(customer);
            await db.SaveChangesAsync();
            var project = new OperationalProject
            {
                Code = $"PJ-PG-{Guid.NewGuid():N}"[..24],
                Name = "Công trình tiến độ liên phòng",
                CustomerId = customer.Id,
                ProjectManagerUserId = managerId,
                Status = OperationalProjectStatus.Active,
            };
            db.OperationalProjects.Add(project);
            await db.SaveChangesAsync();
            var parent = Guid.NewGuid();
            var leaf = Guid.NewGuid();
            db.ProjectScheduleNodes.AddRange(
                new ProjectScheduleNode { Id = parent, OperationalProjectId = project.Id },
                new ProjectScheduleNode { Id = leaf, OperationalProjectId = project.Id });
            var revision = new ProjectScheduleRevision
            {
                OperationalProjectId = project.Id,
                Version = 1,
                CreatedByUserId = authorId,
                SubmittedByUserId = authorId,
                Status = publish ? ProjectScheduleRevisionStatus.Published : ProjectScheduleRevisionStatus.Draft,
                Items =
                [
                    new ProjectScheduleItem { NodeId = parent, WbsCode = "1", Title = "Phần móng", PlannedStart = new DateOnly(2026, 1, 1), PlannedEnd = new DateOnly(2026, 1, 31) },
                    new ProjectScheduleItem { NodeId = leaf, ParentNodeId = parent, WbsCode = "1.1", Title = "Ép cọc", PlannedStart = new DateOnly(2026, 1, 2), PlannedEnd = new DateOnly(2026, 1, 11) },
                ],
            };
            db.ProjectScheduleRevisions.Add(revision);
            await db.SaveChangesAsync();

            var (packageId, taskId) = await WorkTaskFixture.AddAsync(db, -10, 5, WorkTaskStatus.InProgress);
            (await db.DepartmentWorkPackages.SingleAsync(item => item.Id == packageId)).OperationalProjectId = project.Id;
            var task = await db.DepartmentWorkTasks.SingleAsync(item => item.Id == taskId);
            task.ProjectScheduleNodeId = leaf;
            task.ProgressPercent = 40;
            await db.SaveChangesAsync();
            return (project.Id, revision.Id);
        });
    }
}
