using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Models;

namespace NihomeBackend.IntegrationTests.Controllers;

/// <summary>
/// End-to-end coverage for <c>SiteDiariesController</c> (NIH-142):
/// RBAC gates (view / manage / confirm), CRUD lifecycle, one-per-day
/// guard, Draft → Submitted → Confirmed workflow, archive, restore and permanent delete.
/// </summary>
public class SiteDiariesControllerTests : IntegrationTestBase
{
    public SiteDiariesControllerTests(NihomeWebApplicationFactory factory) : base(factory) { }

    [Fact]
    public async Task List_WithoutAuth_ReturnsUnauthorized()
    {
        (await Client.GetAsync("/api/site-diaries")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task List_AsSale_IsForbidden()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        (await Client.GetAsync("/api/site-diaries")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task List_AsDesign_ReturnsOk()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "ARCHITECT"));
        (await Client.GetAsync("/api/site-diaries")).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Create_AsViewOnlyRole_IsForbidden()
    {
        // BGĐ only views site records. (The design roles can now write them: N-05 merged DESIGN into ARCHITECT.)
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "BGD"));
        var res = await Client.PostAsJsonAsync("/api/site-diaries", new
        {
            designProjectId = 1,
            diaryDate = "2026-07-01",
            weatherCode = "sunny",
            workPerformed = "x",
            headcountLabor = 0,
            headcountEngineers = 0,
            headcountSupervisors = 0,
            headcountSubcontractors = 0,
        });
        res.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Create_HappyPath_ReturnsDraft()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SITE_COMMANDER"));
        var projectId = await CreateProjectAsync();

        var res = await Client.PostAsJsonAsync("/api/site-diaries", new
        {
            designProjectId = projectId,
            diaryDate = "2026-07-01",
            weatherCode = "sunny",
            workPerformed = "Đổ móng trục A",
            headcountLabor = 20,
            headcountEngineers = 2,
            headcountSupervisors = 1,
            headcountSubcontractors = 3,
        });
        res.StatusCode.Should().Be(HttpStatusCode.Created);
        var body = await ReadJsonAsync(res);
        body.GetProperty("status").GetString().Should().Be("Draft");
        body.GetProperty("headcountTotal").GetInt32().Should().Be(26);
        body.GetProperty("weatherLabel").GetString().Should().NotBeNullOrEmpty();
    }

    [Fact]
    public async Task Create_WithoutSiteHandover_IsRejectedWithCodeUntilBb04IsAttached()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SITE_COMMANDER"));
        var projectId = await CreateProjectAsync(withHandover: false);
        var body = new
        {
            designProjectId = projectId,
            diaryDate = "2026-07-01",
            weatherCode = "sunny",
            workPerformed = "Đổ móng trục A",
            headcountLabor = 20,
            headcountEngineers = 2,
            headcountSupervisors = 1,
            headcountSubcontractors = 3,
        };

        var blocked = await Client.PostAsJsonAsync("/api/site-diaries", body);

        blocked.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(blocked)).GetProperty("code").GetString().Should().Be("SITE_DIARY_HANDOVER_REQUIRED");
        (await WithDbAsync(db => db.SiteDiaries.CountAsync(d => d.DesignProjectId == projectId))).Should().Be(0);

        await WithDbAsync(async db =>
        {
            var operationalProjectId = await db.DesignProjects.Where(p => p.Id == projectId)
                .Select(p => p.OperationalProjectId!.Value).SingleAsync();
            await AttachHandoverAsync(db, operationalProjectId);
            return 0;
        });

        (await Client.PostAsJsonAsync("/api/site-diaries", body)).StatusCode.Should().Be(HttpStatusCode.Created);
    }

    [Fact]
    public async Task DiaryPhoto_RetryKeepsOneLink_AndSubmittedDiaryRejectsRemoval()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SITE_COMMANDER"));
        var projectId = await CreateProjectAsync();
        var id = await CreateDiaryAsync(projectId, "2026-07-02");
        var key = Guid.NewGuid();
        var url = $"/api/site-diaries/{id}/photos";
        async Task<int> Upload()
        {
            var png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+XJ2kAAAAASUVORK5CYII=");
            using var form = new MultipartFormDataContent
            {
                { new ByteArrayContent(png), "file", "diary.png" },
                { new StringContent(key.ToString()), "retryKey" },
            };
            using var response = await Client.PostAsync(url, form);
            response.StatusCode.Should().Be(HttpStatusCode.OK);
            return (await response.Content.ReadFromJsonAsync<NihomeBackend.Models.DTOs.Responses.SiteDiaryPhotoResponse>())!.Id;
        }
        var photoId = await Upload();
        (await Upload()).Should().Be(photoId);
        (await Client.GetAsync($"{url}/{photoId}/content")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await Client.PostAsync($"/api/site-diaries/{id}/submit", null)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await Client.DeleteAsync($"{url}/{photoId}")).StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task WeeklyReport_CountsMissingDaysAndOmitsDraftContents()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SITE_COMMANDER"));
        var designId = await CreateProjectAsync();
        var id = await CreateDiaryAsync(designId, "2026-07-02");
        var projectId = await WithDbAsync(db => db.SiteDiaries.Where(x => x.Id == id)
            .Select(x => x.OperationalProjectId).SingleAsync());
        using var response = await Client.GetAsync(
            $"/api/site-diaries/report?operationalProjectId={projectId}&period=week&anchor=2026-07-02");
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var report = (await response.Content.ReadFromJsonAsync<NihomeBackend.Models.DTOs.Responses.SiteDiaryReportResponse>())!;
        report.Start.Should().Be(new DateOnly(2026, 6, 29));
        report.Missing.Should().Be(6);
        report.Unconfirmed.Should().Be(1);
        report.Confirmed.Should().Be(0);
        report.Days.Should().OnlyContain(day => day.Diary == null);
    }

    [Fact]
    public async Task Create_DuplicateDate_IsBadRequest()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SITE_COMMANDER"));
        var projectId = await CreateProjectAsync();
        await CreateDiaryAsync(projectId, "2026-07-02");

        var res = await Client.PostAsJsonAsync("/api/site-diaries", new
        {
            designProjectId = projectId,
            diaryDate = "2026-07-02",
            weatherCode = "sunny",
            workPerformed = "dup",
            headcountLabor = 1,
            headcountEngineers = 0,
            headcountSupervisors = 0,
            headcountSubcontractors = 0,
        });
        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task LifecycleFlow_Submit_Confirm_Reopen()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SITE_COMMANDER"));
        var projectId = await CreateProjectAsync();
        var id = await CreateDiaryAsync(projectId, "2026-07-03");

        (await Client.PostAsync($"/api/site-diaries/{id}/submit", null))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        // The site commander keeps the diary but does not confirm it.
        (await Client.PostAsync($"/api/site-diaries/{id}/confirm", null))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);

        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "PM"));
        var confirmed = await Client.PostAsync($"/api/site-diaries/{id}/confirm", null);
        confirmed.StatusCode.Should().Be(HttpStatusCode.OK);
        var pmId = await WithDbAsync(db => db.Users
            .Where(user => user.PhoneNumber == TestDataSeeder.BusinessRolePhonesByCode["PM"])
            .Select(user => user.Id).SingleAsync());
        (await ReadJsonAsync(confirmed)).GetProperty("confirmedByUserId").GetInt32().Should().Be(pmId);

        // Cannot re-confirm.
        (await Client.PostAsync($"/api/site-diaries/{id}/confirm", null))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);

        // Reopen wipes the submit/confirm stamps.
        (await Client.PostAsync($"/api/site-diaries/{id}/reopen", null))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        var get = await Client.GetAsync($"/api/site-diaries/{id}");
        (await ReadJsonAsync(get)).GetProperty("status").GetString().Should().Be("Draft");
    }

    [Fact]
    public async Task Confirm_AsSalesManager_IsForbidden()
    {
        // The head of Kinh doanh has no construction permissions at all.
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SITE_COMMANDER"));
        var projectId = await CreateProjectAsync();
        var id = await CreateDiaryAsync(projectId, "2026-07-04");
        (await Client.PostAsync($"/api/site-diaries/{id}/submit", null)).EnsureSuccessStatusCode();

        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "DEPT_HEAD:CRM"));
        (await Client.PostAsync($"/api/site-diaries/{id}/confirm", null))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Confirm_ByTheDiaryAuthor_IsRefused()
    {
        // User guide 4.4: the author of a site record does not approve it, even with a role
        // that may approve. A PM who wrote the diary has another PM or the CM confirm it.
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "PM"));
        var projectId = await CreateProjectAsync();
        var id = await CreateDiaryAsync(projectId, "2026-07-06");
        (await Client.PostAsync($"/api/site-diaries/{id}/submit", null)).EnsureSuccessStatusCode();

        var response = await Client.PostAsync($"/api/site-diaries/{id}/confirm", null);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(await Client.GetAsync($"/api/site-diaries/{id}")))
            .GetProperty("status").GetString().Should().Be("Submitted");
    }

    [Fact]
    public async Task Update_AfterSubmit_IsBadRequest()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SITE_COMMANDER"));
        var projectId = await CreateProjectAsync();
        var id = await CreateDiaryAsync(projectId, "2026-07-05");
        (await Client.PostAsync($"/api/site-diaries/{id}/submit", null)).EnsureSuccessStatusCode();

        var res = await Client.PutAsJsonAsync($"/api/site-diaries/{id}", new
        {
            diaryDate = "2026-07-05",
            weatherCode = "sunny",
            workPerformed = "no",
            headcountLabor = 1,
            headcountEngineers = 0,
            headcountSupervisors = 0,
            headcountSubcontractors = 0,
        });
        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task ArchiveAndRestore_KeepTheStatus_AndOnlyAdminDeletesPermanently()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SITE_COMMANDER"));
        var projectId = await CreateProjectAsync();
        var id = await CreateDiaryAsync(projectId, "2026-07-15");
        (await Client.PostAsync($"/api/site-diaries/{id}/submit", null)).EnsureSuccessStatusCode();

        // Submitting locks the diary: its author can no longer move it (MoM 19/11).
        var locked = await Client.PostAsJsonAsync($"/api/site-diaries/{id}/archive", new { reason = "Nhập nhầm ngày" });
        locked.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await ReadJsonAsync(locked)).GetProperty("code").GetString().Should().Be("SITE_DIARY_LOCKED_NEEDS_CONFIRM");

        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "PM"));
        (await Client.PostAsJsonAsync($"/api/site-diaries/{id}/archive", new { reason = "" }))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await Client.PostAsJsonAsync($"/api/site-diaries/{id}/archive", new { reason = "Nhập nhầm ngày" }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);
        var archived = await ReadJsonAsync(await Client.GetAsync($"/api/site-diaries/{id}"));
        archived.GetProperty("status").GetString().Should().Be("Submitted");
        archived.GetProperty("archiveReason").GetString().Should().Be("Nhập nhầm ngày");
        (await Client.PostAsync($"/api/site-diaries/{id}/submit", null)).IsSuccessStatusCode.Should().BeFalse();
        (await Client.DeleteAsync($"/api/site-diaries/{id}")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await Client.GetAsync($"/api/site-diaries/{id}/deletion-impact")).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        (await Client.PostAsync($"/api/site-diaries/{id}/restore", null)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await Client.PostAsJsonAsync($"/api/site-diaries/{id}/archive", new { reason = "Nhập nhầm ngày" }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "ADMIN"));
        var impact = await ReadJsonAsync(await Client.GetAsync($"/api/site-diaries/{id}/deletion-impact"));
        var request = new HttpRequestMessage(HttpMethod.Delete, $"/api/site-diaries/{id}")
        {
            Content = JsonContent.Create(new
            {
                planToken = impact.GetProperty("planToken").GetString(),
                confirmation = impact.GetProperty("requiredConfirmation").GetString(),
            }),
        };
        (await Client.SendAsync(request)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await Client.GetAsync($"/api/site-diaries/{id}")).StatusCode.Should().Be(HttpStatusCode.NotFound);

        // The audit log is written by a background worker.
        string[] actions = [];
        for (var attempt = 0; attempt < 50 && actions.Length < 4; attempt++)
        {
            await Task.Delay(100);
            actions = await WithDbAsync(db => db.AuditLogs
                .Where(log => log.ResourceId == id.ToString() && (log.Action == "site-diary.archive" ||
                    log.Action == "site-diary.restore" || log.Action == "site-diary.purge"))
                .OrderBy(log => log.Id).Select(log => log.Action).ToArrayAsync());
        }
        actions.Should().Equal("site-diary.archive", "site-diary.restore", "site-diary.archive", "site-diary.purge");
        var first = await WithDbAsync(db => db.AuditLogs
            .Where(log => log.ResourceId == id.ToString() && log.Action == "site-diary.archive")
            .OrderBy(log => log.Id).FirstAsync());
        var pmId = await WithDbAsync(db => db.Users
            .Where(user => user.PhoneNumber == TestDataSeeder.BusinessRolePhonesByCode["PM"])
            .Select(user => user.Id).SingleAsync());
        first.ActorUserId.Should().Be(pmId);
        first.NewValueJson.Should().ContainEquivalentOf("restoreUntil").And.Contain("Submitted");
    }

    [Fact]
    public async Task Restore_IsRefusedWhenTheDateIsTakenOrTheDeadlinePassed()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SITE_COMMANDER"));
        var projectId = await CreateProjectAsync();
        var id = await CreateDiaryAsync(projectId, "2026-07-20");
        (await Client.PostAsJsonAsync($"/api/site-diaries/{id}/archive", new { reason = "Nhập nhầm ngày" }))
            .EnsureSuccessStatusCode();
        var replacement = await CreateDiaryAsync(projectId, "2026-07-20");

        var taken = await Client.PostAsync($"/api/site-diaries/{id}/restore", null);
        taken.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await ReadJsonAsync(taken)).GetProperty("code").GetString().Should().Be("SITE_DIARY_RESTORE_DATE_TAKEN");

        (await Client.PostAsJsonAsync($"/api/site-diaries/{replacement}/archive", new { reason = "Trùng nội dung" }))
            .EnsureSuccessStatusCode();
        await WithDbAsync(async db =>
        {
            (await db.SiteDiaries.SingleAsync(diary => diary.Id == id)).RestoreUntil = DateTime.UtcNow.AddMinutes(-1);
            return await db.SaveChangesAsync();
        });
        var expired = await Client.PostAsync($"/api/site-diaries/{id}/restore", null);
        expired.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await ReadJsonAsync(expired)).GetProperty("code").GetString().Should().Be("SITE_DIARY_RESTORE_EXPIRED");
    }

    [Fact]
    public async Task Archive_AsViewOnlyRole_IsForbidden()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SITE_COMMANDER"));
        var id = await CreateDiaryAsync(await CreateProjectAsync(), "2026-07-18");
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "BGD"));

        (await Client.PostAsJsonAsync($"/api/site-diaries/{id}/archive", new { reason = "Không được phép" }))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await Client.PostAsync($"/api/site-diaries/{id}/restore", null)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task BulkArchive_ArchivesAllStatusesAndReportsMissingRows()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SITE_COMMANDER"));
        var projectId = await CreateProjectAsync();
        var a = await CreateDiaryAsync(projectId, "2026-07-06");
        var b = await CreateDiaryAsync(projectId, "2026-07-07");
        (await Client.PostAsync($"/api/site-diaries/{b}/submit", null)).EnsureSuccessStatusCode();
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "ADMIN"));

        var res = await Client.PostAsJsonAsync("/api/site-diaries/bulk-archive", new
        {
            ids = new[] { a, b, 999_999 },
            reason = "Dọn dữ liệu thử",
        });
        res.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await ReadJsonAsync(res);
        body.GetProperty("requested").GetInt32().Should().Be(3);
        body.GetProperty("archivedIds").GetArrayLength().Should().Be(2);
        body.GetProperty("failures").GetArrayLength().Should().Be(1);
    }

    [Fact]
    public async Task ArchiveRetention_IsAValidatedAdminSetting()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SITE_COMMANDER"));
        (await Client.PutAsJsonAsync("/api/site-settings/archive-retention", new { days = 10 }))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);

        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "ADMIN"));
        (await Client.PutAsJsonAsync("/api/site-settings/archive-retention", new { days = 0 }))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await Client.PutAsJsonAsync("/api/site-settings/archive-retention", new { days = 366 }))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
        foreach (var days in new[] { 1, 365 })
            (await Client.PutAsJsonAsync("/api/site-settings/archive-retention", new { days }))
                .StatusCode.Should().Be(HttpStatusCode.OK);
        (await Client.PutAsJsonAsync("/api/site-settings/archive-retention", new { days = 30 }))
            .StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Get_UnknownId_ReturnsNotFound()
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SUPER_ADMIN"));
        (await Client.GetAsync("/api/site-diaries/999999")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    // -------- helpers --------

    // The project is a fixture, not the flow under test: it is written straight to the database,
    // with the PM as its project manager.
    private async Task<int> CreateProjectAsync(bool withHandover = true)
    {
        var customerId = await FirstCustomerIdAsync();
        return await WithDbAsync<int>(async db =>
        {
            var pmId = await db.Users
                .Where(user => user.PhoneNumber == TestDataSeeder.BusinessRolePhonesByCode["PM"])
                .Select(user => user.Id).SingleAsync();
            var project = new OperationalProject
            {
                Code = $"PJ-DIARY-{Guid.NewGuid():N}"[..40],
                Name = "Site diary integration fixture",
                CustomerId = customerId,
                ProjectManagerUserId = pmId,
            };
            var design = new DesignProject
            {
                ProjectCode = $"DP-DIARY-{Guid.NewGuid():N}"[..30],
                Name = $"Diary fixture {Guid.NewGuid():N}",
                CustomerId = customerId,
                OperationalProject = project,
                ProjectManagerUserId = pmId,
            };
            db.DesignProjects.Add(design);
            // The site commander keeps the diary as a member of the Project team (Q-16: only the team sees diaries).
            var commanderId = await db.Users
                .Where(user => user.PhoneNumber == TestDataSeeder.BusinessRolePhonesByCode["SITE_COMMANDER"])
                .Select(user => user.Id).SingleAsync();
            db.OperationalProjectMembers.Add(new OperationalProjectMember
            {
                OperationalProject = project,
                UserId = commanderId,
                Position = "Chỉ huy trưởng",
                StartedAt = DateTime.UtcNow.AddDays(-1),
                // A team member always has a role (the team form requires one).
                Roles = { new OperationalProjectMemberRole { RoleCode = ProjectTeamRoleCode.SiteEngineer, StartedAt = DateTime.UtcNow.AddDays(-1) } },
            });
            await db.SaveChangesAsync();
            if (withHandover) await AttachHandoverAsync(db, project.Id);
            return design.Id;
        });
    }

    // BB-04 (site handover minutes) is what opens the diary.
    private static async Task AttachHandoverAsync(NihomeBackend.Data.AppDbContext db, int operationalProjectId)
    {
        var handover = new ProjectDocument
        {
            OperationalProjectId = operationalProjectId,
            Category = ProjectDocumentCategory.Handover,
            LocalPath = $"/files/project-documents/bb04-{Guid.NewGuid():N}.pdf",
            OriginalFileName = "bb04.pdf",
            Sha256 = new string('c', 64),
        };
        db.ProjectDocuments.Add(handover);
        await db.SaveChangesAsync();
        db.ConstructionPreparations.Add(new ConstructionPreparation
        {
            OperationalProjectId = operationalProjectId,
            Version = 1,
            SiteHandoverDocumentId = handover.Id,
        });
        await db.SaveChangesAsync();
    }

    private async Task<int> CreateDiaryAsync(int projectId, string diaryDate)
    {
        var res = await Client.PostAsJsonAsync("/api/site-diaries", new
        {
            designProjectId = projectId,
            diaryDate,
            weatherCode = "sunny",
            workPerformed = "Test work",
            headcountLabor = 10,
            headcountEngineers = 1,
            headcountSupervisors = 1,
            headcountSubcontractors = 0,
        });
        res.EnsureSuccessStatusCode();
        return (await ReadJsonAsync(res)).GetProperty("id").GetInt32();
    }

    private async Task<int> FirstCustomerIdAsync()
    {
        return await WithDbAsync<int>(async db =>
        {
            var existing = await db.Customers.OrderBy(c => c.Id).FirstOrDefaultAsync();
            if (existing != null) return existing.Id;
            var customer = new Customer
            {
                Name = "Diary Test Customer " + Guid.NewGuid().ToString("N")[..6],
                SourceCode = "referral",
                RelationshipStatus = CustomerRelationshipStatus.InProgress,
                Type = CustomerType.Company,
            };
            db.Customers.Add(customer);
            await db.SaveChangesAsync();
            return customer.Id;
        });
    }
}
