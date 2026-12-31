using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Models;

namespace NihomeBackend.IntegrationTests.Controllers;

/// <summary>
/// Q-16: construction records belong to a Project. A design dossier with no Project cannot start them,
/// and the API says why with a stable code the screen can translate.
/// </summary>
public class ConstructionProjectKeyControllerTests : IntegrationTestBase
{
    public ConstructionProjectKeyControllerTests(NihomeWebApplicationFactory factory) : base(factory) { }

    [Fact]
    public async Task Create_OnDossierWithoutProject_ReturnsStableCodeAndAttachingFixesIt()
    {
        var pmId = await UserIdOfAsync("PM");
        var commanderId = await UserIdOfAsync("SITE_COMMANDER");
        var (dossierId, customerId) = await CreateDossierAsync(pmId, commanderId);

        await LoginAsync("PM");
        foreach (var (url, body) in new (string, object)[]
                 {
                     ("/api/construction-tasks", new { designProjectId = dossierId, name = "Đổ bê tông móng", plannedStart = "2026-12-01", plannedEnd = "2026-12-10" }),
                     ("/api/acceptance-records", new { designProjectId = dossierId, title = "Nghiệm thu cốt thép", acceptanceDate = "2026-12-05" }),
                     ("/api/handover-records", new { designProjectId = dossierId, title = "Bàn giao công trình", plannedHandoverDate = "2026-12-20", responsibleUserId = pmId, checklistItems = Array.Empty<object>(), documents = Array.Empty<string>(), signatories = Array.Empty<string>() }),
                 })
            await AssertRefusedAsync(url, body);

        await LoginAsync("SITE_COMMANDER");
        await AssertRefusedAsync("/api/punch-items", new { designProjectId = dossierId, title = "Gạch ốp bị nứt", severity = "High" });

        // Attach the dossier to a Project (setup through the database; the PUT path has its own test); the same request now succeeds.
        var projectId = await WithDbAsync(async db =>
        {
            var project = new OperationalProject { Code = $"PJ-Q16-{Guid.NewGuid():N}"[..16], Name = "Dự án Q-16", CustomerId = customerId };
            db.OperationalProjects.Add(project);
            // The site commander raises punch items as a member of the Project team.
            db.OperationalProjectMembers.Add(new OperationalProjectMember
            {
                OperationalProject = project,
                UserId = commanderId,
                Position = "Chỉ huy trưởng",
                StartedAt = DateTime.UtcNow.AddDays(-1),
            });
            await db.SaveChangesAsync();
            (await db.DesignProjects.SingleAsync(item => item.Id == dossierId)).OperationalProjectId = project.Id;
            await db.SaveChangesAsync();
            return project.Id;
        });
        var created = await Client.PostAsJsonAsync("/api/punch-items", new { designProjectId = dossierId, title = "Gạch ốp bị nứt", severity = "High" });
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        (await WithDbAsync(db => db.PunchItems.Where(item => item.DesignProjectId == dossierId)
            .Select(item => item.OperationalProjectId).SingleAsync())).Should().Be(projectId);
    }

    [Fact]
    public async Task CreateHandover_SecondDossierOfTheSameProject_IsRefused()
    {
        var pmId = await UserIdOfAsync("PM");
        var (first, customerId) = await CreateDossierAsync(pmId, null);
        var projectId = await WithDbAsync(async db =>
        {
            var project = new OperationalProject { Code = $"PJ-Q16-{Guid.NewGuid():N}"[..16], Name = "Dự án một bàn giao", CustomerId = customerId, ProjectManagerUserId = pmId };
            db.OperationalProjects.Add(project);
            await db.SaveChangesAsync();
            (await db.DesignProjects.SingleAsync(item => item.Id == first)).OperationalProjectId = project.Id;
            await db.SaveChangesAsync();
            return project.Id;
        });
        var (second, _) = await CreateDossierAsync(pmId, null, customerId, projectId);

        await LoginAsync("PM");
        object Body(int dossier) => new
        {
            designProjectId = dossier,
            title = "Bàn giao công trình",
            plannedHandoverDate = "2026-12-20",
            responsibleUserId = pmId,
            checklistItems = Array.Empty<object>(),
            documents = Array.Empty<string>(),
            signatories = Array.Empty<string>(),
        };
        (await Client.PostAsJsonAsync("/api/handover-records", Body(first))).StatusCode.Should().Be(HttpStatusCode.Created);

        var refused = await Client.PostAsJsonAsync("/api/handover-records", Body(second));

        refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await WithDbAsync(db => db.HandoverRecords.CountAsync(item => item.OperationalProjectId == projectId))).Should().Be(1);
    }

    [Fact]
    public async Task AttachDossier_OnlyToAProjectTheUserSees_AndOnlyOnce()
    {
        var managerId = await UserIdOfAsync("DESIGN_MANAGER");
        var (dossierId, customerId) = await CreateDossierAsync(managerId, null);
        var (hidden, visible, other) = await WithDbAsync(async db =>
        {
            OperationalProject New(string name, int? pm) =>
                new() { Code = $"PJ-Q16-{Guid.NewGuid():N}"[..16], Name = name, CustomerId = customerId, ProjectManagerUserId = pm };
            var projects = new[] { New("Dự án người khác", null), New("Dự án của tôi", managerId), New("Dự án thứ hai", managerId) };
            db.OperationalProjects.AddRange(projects);
            await db.SaveChangesAsync();
            return (projects[0].Id, projects[1].Id, projects[2].Id);
        });
        object Body(int projectId) => new
        {
            name = "Hồ sơ Q-16 gắn Dự án",
            customerId,
            operationalProjectId = projectId,
            designManagerUserId = managerId,
        };
        Task<int?> ProjectOfDossier() =>
            WithDbAsync(db => db.DesignProjects.Where(item => item.Id == dossierId).Select(item => item.OperationalProjectId).SingleAsync());

        await LoginAsync("DESIGN_MANAGER");

        (await Client.PutAsJsonAsync($"/api/design-projects/{dossierId}", Body(hidden))).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await ProjectOfDossier()).Should().BeNull();

        (await Client.PutAsJsonAsync($"/api/design-projects/{dossierId}", Body(visible))).StatusCode.Should().Be(HttpStatusCode.OK);
        (await ProjectOfDossier()).Should().Be(visible);

        (await Client.PutAsJsonAsync($"/api/design-projects/{dossierId}", Body(other))).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ProjectOfDossier()).Should().Be(visible);
    }

    [Fact]
    public async Task Create_ByProject_TakesAnOptionalSourceDossierOfTheSameProjectOnly()
    {
        var pmId = await UserIdOfAsync("PM");
        var commanderId = await UserIdOfAsync("SITE_COMMANDER");
        var projectId = await CreateProjectAsync(pmId, commanderId);
        var (firstDossier, customerId) = await CreateDossierAsync(pmId, null, operationalProjectId: projectId);
        var (secondDossier, _) = await CreateDossierAsync(pmId, null, customerId, projectId);
        var otherProject = await CreateProjectAsync(pmId, commanderId);
        var (otherDossier, _) = await CreateDossierAsync(pmId, null, customerId, otherProject);

        // The PM plans work on the Project alone; the route by dossier still works.
        await LoginAsync("PM");
        var projectOnly = await Client.PostAsJsonAsync("/api/construction-tasks", new
        {
            operationalProjectId = projectId,
            name = "Đổ bê tông sàn tầng 2",
            plannedStart = "2026-12-01",
            plannedEnd = "2026-12-10",
        });
        projectOnly.StatusCode.Should().Be(HttpStatusCode.Created);
        var task = await ReadJsonAsync(projectOnly);
        task.GetProperty("designProjectId").ValueKind.Should().Be(System.Text.Json.JsonValueKind.Null);
        task.GetProperty("operationalProjectId").GetInt32().Should().Be(projectId);
        (await Client.PostAsJsonAsync("/api/construction-tasks", new
        {
            designProjectId = firstDossier,
            name = "Lắp cốt thép sàn tầng 2",
            plannedStart = "2026-12-01",
            plannedEnd = "2026-12-05",
        })).StatusCode.Should().Be(HttpStatusCode.Created);

        // The site commander cannot pin a punch item on a dossier of another Project.
        await LoginAsync("SITE_COMMANDER");
        var wrongDossier = await Client.PostAsJsonAsync("/api/punch-items", new
        {
            operationalProjectId = projectId,
            designProjectId = otherDossier,
            title = "Gạch ốp bị nứt",
            severity = "High",
        });
        wrongDossier.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(wrongDossier)).GetProperty("code").GetString().Should().Be("DESIGN_PROJECT_OTHER_PROJECT");
        (await WithDbAsync(db => db.PunchItems.CountAsync(item => item.OperationalProjectId == projectId))).Should().Be(0);

        // One diary a day per Project, whichever dossier it starts from.
        (await Client.PostAsJsonAsync("/api/site-diaries", Diary(firstDossier))).StatusCode.Should().Be(HttpStatusCode.Created);
        var secondDiary = await Client.PostAsJsonAsync("/api/site-diaries", Diary(secondDossier));
        secondDiary.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(secondDiary)).GetProperty("code").GetString().Should().Be("SITE_DIARY_DATE_TAKEN");
        (await WithDbAsync(db => db.SiteDiaries.CountAsync(item => item.OperationalProjectId == projectId))).Should().Be(1);

        // A punch item on the Project alone runs to the PM's verification.
        var punch = await Client.PostAsJsonAsync("/api/punch-items", new { operationalProjectId = projectId, title = "Sơn tường bị bong", severity = "Medium" });
        punch.StatusCode.Should().Be(HttpStatusCode.Created);
        var punchId = (await ReadJsonAsync(punch)).GetProperty("id").GetInt32();
        foreach (var status in new[] { "InProgress", "Fixed" })
            (await Client.PostAsJsonAsync($"/api/punch-items/{punchId}/status", new { status })).StatusCode.Should().Be(HttpStatusCode.OK);
        await LoginAsync("PM");
        (await Client.PostAsJsonAsync($"/api/punch-items/{punchId}/verify", new { rootCause = "Construction" })).StatusCode.Should().Be(HttpStatusCode.OK);
        (await WithDbAsync(db => db.PunchItems.Where(item => item.Id == punchId).Select(item => item.VerifiedByUserId).SingleAsync()))
            .Should().Be(pmId);
    }

    [Fact]
    public async Task ProjectOutsider_SeesNoConstructionRecords_AndChangesNothing()
    {
        // The Project is run by another manager; the seeded PM is not on its team.
        var otherManagerId = await UserIdOfAsync("SITE_QAQC");
        var commanderId = await UserIdOfAsync("SITE_COMMANDER");
        var projectId = await CreateProjectAsync(otherManagerId, commanderId);
        var (taskId, diaryId, punchId) = await WithDbAsync(async db =>
        {
            var task = new ConstructionTask
            {
                OperationalProjectId = projectId,
                TaskCode = "T-001",
                Name = "Đào móng",
                PlannedStart = new DateOnly(2026, 12, 1),
                PlannedEnd = new DateOnly(2026, 12, 3),
            };
            var diary = new SiteDiary
            {
                OperationalProjectId = projectId,
                DiaryDate = new DateOnly(2026, 12, 1),
                WeatherCode = "sunny",
                WorkPerformed = "Đào móng trục A",
                CreatedByUserId = commanderId,
            };
            var punch = new PunchItem { OperationalProjectId = projectId, PunchCode = "P-001", Title = "Thiếu lan can tạm" };
            db.AddRange(task, diary, punch);
            await db.SaveChangesAsync();
            return (task.Id, diary.Id, punch.Id);
        });

        await LoginAsync("PM");
        foreach (var (route, id) in new[] { ("construction-tasks", taskId), ("site-diaries", diaryId), ("punch-items", punchId) })
        {
            (await Client.GetAsync($"/api/{route}?operationalProjectId={projectId}")).StatusCode.Should().Be(HttpStatusCode.NotFound, route);
            (await Client.GetStringAsync($"/api/{route}?pageSize=200")).Should().NotContain($"\"id\":{id},", route);
            (await Client.GetAsync($"/api/{route}/{id}")).StatusCode.Should().Be(HttpStatusCode.NotFound, route);
            // These records are archived, not deleted, and the PM holds no permanent delete.
            (await Client.PostAsJsonAsync($"/api/{route}/{id}/archive", new { reason = "Ngoài dự án" })).StatusCode
                .Should().Be(HttpStatusCode.NotFound, route);
        }
        (await Client.PostAsync($"/api/site-diaries/{diaryId}/restore", null)).StatusCode
            .Should().Be(HttpStatusCode.NotFound);
        (await Client.PostAsJsonAsync($"/api/punch-items/{punchId}/status", new { status = "InProgress" })).StatusCode
            .Should().Be(HttpStatusCode.NotFound);
        (await Client.PostAsJsonAsync($"/api/punch-items/{punchId}/cancel", new { })).StatusCode
            .Should().Be(HttpStatusCode.NotFound);
        (await Client.PostAsJsonAsync($"/api/punch-items/{punchId}/verify", new { rootCause = "Construction" })).StatusCode
            .Should().Be(HttpStatusCode.NotFound);
        (await Client.PutAsJsonAsync($"/api/punch-items/{punchId}", new { title = "Đổi tiêu đề", severity = "Low" })).StatusCode
            .Should().Be(HttpStatusCode.NotFound);

        (await WithDbAsync(db => db.ConstructionTasks.CountAsync(item => item.Id == taskId))).Should().Be(1);
        (await WithDbAsync(db => db.SiteDiaries.CountAsync(item => item.Id == diaryId))).Should().Be(1);
        (await WithDbAsync(db => db.PunchItems.Where(item => item.Id == punchId).Select(item => item.Status).SingleAsync()))
            .Should().Be(PunchStatus.Open);
    }

    [Fact]
    public async Task TaskOwner_WithProjectAccessButNoTaskView_IsExcludedFromPickerAndRefusedOnCreateAndUpdate()
    {
        var project = await WithDbAsync(db => PendingApprovalFixture.ProjectAsync(db));
        var pmId = await UserIdOfAsync("PM");
        var withoutView = await UserIdOfAsync("DEPT_HEAD:CRM");
        await LoginAsync("DEPT_HEAD:CONSTRUCTION");
        const string url = "/api/construction-tasks";
        var picker = await Client.GetFromJsonAsync<int[]>($"{url}/assignable-users?operationalProjectId={project.Id}");
        picker.Should().Contain(pmId).And.NotContain(withoutView);

        object Body(int ownerUserId) => new
        {
            operationalProjectId = project.Id,
            name = "Lắp cốt thép",
            plannedStart = "2026-12-01",
            plannedEnd = "2026-12-10",
            ownerUserId,
        };
        async Task AssertNoViewAsync(HttpResponseMessage response)
        {
            response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            var error = await ReadJsonAsync(response);
            error.GetProperty("code").GetString().Should().Be("CONSTRUCTION_ASSIGNEE_NO_TASK_VIEW");
            error.GetProperty("field").GetString().Should().Be("ownerUserId");
            error.GetProperty("message").GetString().Should().Contain("construction.tasks.view");
        }

        await AssertNoViewAsync(await Client.PostAsJsonAsync(url, Body(withoutView)));
        var created = await Client.PostAsJsonAsync(url, Body(pmId));
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        var id = (await ReadJsonAsync(created)).GetProperty("id").GetInt32();
        await AssertNoViewAsync(await Client.PutAsJsonAsync($"{url}/{id}", Body(withoutView)));
        var saved = await WithDbAsync(db => db.ConstructionTasks.SingleAsync(x => x.OperationalProjectId == project.Id));
        saved.OwnerUserId.Should().Be(pmId);
    }

    [Fact]
    public async Task Create_RefusesAnAssigneeOutsideTheTeamAndADossierTheCallerCannotView()
    {
        var pmId = await UserIdOfAsync("PM");
        var qaqcId = await UserIdOfAsync("SITE_QAQC");
        var projectId = await CreateProjectAsync(pmId, await UserIdOfAsync("SITE_COMMANDER"));
        var (dossierId, _) = await CreateDossierAsync(pmId, null, operationalProjectId: projectId);

        await LoginAsync("PM");
        var outsider = await Client.PostAsJsonAsync("/api/construction-tasks", new
        {
            operationalProjectId = projectId,
            name = "Trát tường tầng 1",
            plannedStart = "2026-12-01",
            plannedEnd = "2026-12-10",
            ownerUserId = qaqcId,
        });
        outsider.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(outsider)).GetProperty("code").GetString().Should().Be("CONSTRUCTION_ASSIGNEE_OUTSIDE_PROJECT");
        // The picker offers the same people the server accepts.
        var offered = (await ReadJsonAsync(await Client.GetAsync($"/api/construction-tasks/assignable-users?operationalProjectId={projectId}")))
            .EnumerateArray().Select(id => id.GetInt32()).ToList();
        offered.Should().Contain(pmId).And.NotContain(qaqcId);

        // The QA/QC engineer joins for construction only: the Project is theirs to see, the design dossiers are not.
        await WithDbAsync(async db =>
        {
            db.OperationalProjectMembers.Add(new OperationalProjectMember
            {
                OperationalProjectId = projectId,
                UserId = qaqcId,
                Position = "Kỹ sư QA/QC",
                StartedAt = DateTime.UtcNow.AddDays(-1),
                Roles = { new OperationalProjectMemberRole { RoleCode = ProjectTeamRoleCode.SiteEngineer, Scope = ProjectRoleScope.Module, ScopeValue = "Construction", StartedAt = DateTime.UtcNow.AddDays(-1) } },
            });
            return await db.SaveChangesAsync();
        });
        await LoginAsync("SITE_QAQC");
        var hidden = await Client.PostAsJsonAsync("/api/punch-items", new
        {
            operationalProjectId = projectId,
            designProjectId = dossierId,
            title = "Cửa lệch cốt",
            severity = "Low",
        });
        hidden.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(hidden)).GetProperty("code").GetString().Should().Be("DESIGN_PROJECT_NOT_VIEWABLE");
        (await Client.PostAsJsonAsync("/api/punch-items", new { operationalProjectId = projectId, title = "Cửa lệch cốt", severity = "Low", assigneeUserId = qaqcId }))
            .StatusCode.Should().Be(HttpStatusCode.Created);
        (await WithDbAsync(db => db.PunchItems.CountAsync(item => item.OperationalProjectId == projectId))).Should().Be(1);
    }

    private static object Diary(int dossierId) => new
    {
        designProjectId = dossierId,
        diaryDate = "2026-12-02",
        weatherCode = "sunny",
        workPerformed = "Lắp cốt thép sàn tầng 2",
        headcountLabor = 6,
        headcountEngineers = 1,
        headcountSupervisors = 1,
    };

    /// <summary>A Project with its site commander on the team and BB-04 attached, so diaries can start.</summary>
    private Task<int> CreateProjectAsync(int projectManagerId, int commanderId) =>
        WithDbAsync(async db =>
        {
            var customer = await db.Customers.OrderBy(item => item.Id).FirstAsync();
            var project = new OperationalProject
            {
                Code = $"PJ-Q16-{Guid.NewGuid():N}"[..16],
                Name = "Nhà xưởng Q-16",
                CustomerId = customer.Id,
                ProjectManagerUserId = projectManagerId,
            };
            db.OperationalProjects.Add(project);
            db.OperationalProjectMembers.Add(new OperationalProjectMember
            {
                OperationalProject = project,
                UserId = commanderId,
                Position = "Chỉ huy trưởng",
                StartedAt = DateTime.UtcNow.AddDays(-1),
                // A team member always has a role; on the whole Project it also opens the design dossiers.
                Roles = { new OperationalProjectMemberRole { RoleCode = ProjectTeamRoleCode.SiteEngineer, StartedAt = DateTime.UtcNow.AddDays(-1) } },
            });
            var handover = new ProjectDocument
            {
                OperationalProject = project,
                Category = ProjectDocumentCategory.Handover,
                LocalPath = $"/files/project-documents/bb04-{Guid.NewGuid():N}.pdf",
                OriginalFileName = "bb04.pdf",
                Sha256 = new string('d', 64),
            };
            db.ProjectDocuments.Add(handover);
            await db.SaveChangesAsync();
            db.ConstructionPreparations.Add(new ConstructionPreparation
            {
                OperationalProjectId = project.Id,
                Version = 1,
                SiteHandoverDocumentId = handover.Id,
            });
            await db.SaveChangesAsync();
            return project.Id;
        });

    private async Task AssertRefusedAsync(string url, object body)
    {
        var response = await Client.PostAsJsonAsync(url, body);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest, url);
        var json = await ReadJsonAsync(response);
        json.GetProperty("code").GetString().Should().Be("DESIGN_PROJECT_WITHOUT_PROJECT", url);
        json.GetProperty("field").GetString().Should().Be("designProjectId", url);
    }

    private Task LoginAsync(string roleCode) =>
        AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, roleCode));

    private Task<int> UserIdOfAsync(string roleCode)
    {
        var phone = TestDataSeeder.BusinessRolePhonesByCode[roleCode];
        return WithDbAsync(db => db.Users.Where(user => user.PhoneNumber == phone).Select(user => user.Id).SingleAsync());
    }

    private Task<(int DossierId, int CustomerId)> CreateDossierAsync(
        int projectManagerId, int? designLeadId, int? customerId = null, int? operationalProjectId = null) =>
        WithDbAsync(async db =>
        {
            var customer = customerId is null
                ? await db.Customers.OrderBy(item => item.Id).FirstOrDefaultAsync()
                : await db.Customers.SingleAsync(item => item.Id == customerId);
            if (customer is null)
            {
                customer = new Customer
                {
                    Name = $"Khách hàng Q-16 {Guid.NewGuid():N}",
                    SourceCode = "referral",
                    RelationshipStatus = CustomerRelationshipStatus.InProgress,
                    Type = CustomerType.Company,
                };
                db.Customers.Add(customer);
                await db.SaveChangesAsync();
            }
            var suffix = Guid.NewGuid().ToString("N")[..10];
            var dossier = new DesignProject
            {
                ProjectCode = $"Q16-{suffix}",
                Name = $"Hồ sơ Q-16 {suffix}",
                CustomerId = customer.Id,
                OperationalProjectId = operationalProjectId,
                ProjectManagerUserId = projectManagerId,
                DesignLeadUserId = designLeadId,
            };
            db.DesignProjects.Add(dossier);
            await db.SaveChangesAsync();
            return (dossier.Id, customer.Id);
        });
}
