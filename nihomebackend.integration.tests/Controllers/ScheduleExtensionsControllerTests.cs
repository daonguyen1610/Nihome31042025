using NihomeBackend.Models.DTOs.Responses;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Models;
using NihomeBackend.Services;

namespace NihomeBackend.IntegrationTests.Controllers;

/// <summary>NICON PH-09 / M-08 through the API, with the default role grants.</summary>
public sealed class ScheduleExtensionsControllerTests(NihomeWebApplicationFactory factory) : IntegrationTestBase(factory)
{
    [Fact]
    public async Task SiteAsksSevenDays_PmOfTheProjectApproves_BaselineStaysAndOthersCannotDecide()
    {
        var fixture = await SeedAsync();
        var path = $"/api/operational-projects/{fixture.ProjectId}/construction/schedule-extensions";

        await LoginAsync("SITE_COMMANDER");
        var created = await ReadJsonAsync(await PostAsync(path, new
        {
            constructionTaskId = fixture.TaskId,
            extraDays = 7,
            cause = "Weather",
            explanation = "Mưa kéo dài, không đổ bê tông móng được.",
            evidenceDocumentIds = Array.Empty<long>(),
        }, HttpStatusCode.Created));
        var id = created.GetProperty("id").GetInt32();
        var submitted = await ReadJsonAsync(await PostAsync($"{path}/{id}/submit", new { rowVersion = Version(created) }));
        submitted.GetProperty("status").GetString().Should().Be("Submitted");
        submitted.GetProperty("approverUserId").GetInt32().Should().Be(fixture.PmUserId);
        // The preparer never decides, even though the request now waits.
        (await PostAsync($"{path}/{id}/decision", new { approved = true, rowVersion = Version(submitted) }, HttpStatusCode.Forbidden)).Dispose();

        (await WithDbAsync(db => db.Notifications.AsNoTracking().AnyAsync(x =>
            x.UserId == fixture.PmUserId && x.RefEntityType == nameof(ScheduleExtensionRequest) && x.RefEntityId == id)))
            .Should().BeTrue("the PM is told a request waits");

        // Someone who holds the right but is not the PM of this project is refused by the server.
        await LoginAsync("BGD");
        using (var other = await Client.PostAsJsonAsync($"{path}/{id}/decision", new { approved = true, rowVersion = Version(submitted) }))
            other.IsSuccessStatusCode.Should().BeFalse();

        await LoginAsync("PM");
        var approved = await ReadJsonAsync(await PostAsync($"{path}/{id}/decision", new { approved = true, rowVersion = Version(submitted) }));
        approved.GetProperty("status").GetString().Should().Be("Approved");
        approved.GetProperty("exceedsContractEnd").GetBoolean().Should().BeFalse();

        var plannedEnd = await WithDbAsync(db => db.ConstructionTasks.AsNoTracking()
            .Where(x => x.Id == fixture.TaskId).Select(x => x.PlannedEnd).SingleAsync());
        plannedEnd.Should().Be(new DateOnly(2027, 3, 1), "approval never changes the baseline by itself");
    }

    [Fact]
    public async Task TaskWithAnExtensionRequest_CannotBeArchived_AndKeepsItsRequest()
    {
        var fixture = await SeedAsync();
        await LoginAsync("SITE_COMMANDER");
        (await PostAsync($"/api/operational-projects/{fixture.ProjectId}/construction/schedule-extensions", new
        {
            constructionTaskId = fixture.TaskId,
            extraDays = 3,
            cause = "Material",
            explanation = "Vật tư về muộn ba ngày so với kế hoạch.",
            evidenceDocumentIds = Array.Empty<long>(),
        }, HttpStatusCode.Created)).Dispose();

        await LoginAsync("SUPER_ADMIN");
        using var response = await ArchiveAsync(Client, $"/api/construction-tasks/{fixture.TaskId}");

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await response.Content.ReadAsStringAsync()).Should().Contain("RECORD_SITE_ARCHIVE_BLOCKED").And.Contain("GH-01");
        (await WithDbAsync(db => db.ConstructionTasks.AnyAsync(x => x.Id == fixture.TaskId))).Should().BeTrue();
        (await WithDbAsync(db => db.ScheduleExtensionRequests.AnyAsync(x => x.ConstructionTaskId == fixture.TaskId))).Should().BeTrue();
    }

    [Fact]
    public async Task ThePmsDelegate_ApprovesForTheAwayPm()
    {
        var fixture = await SeedAsync();
        var path = $"/api/operational-projects/{fixture.ProjectId}/construction/schedule-extensions";
        var documentId = await UploadAsync(fixture.ProjectId, "bien-ban.pdf");
        var (id, _) = await SubmitRequestAsync(fixture, path, documentId);
        // A delegate must hold the delegator's approval rights, so another PM stands in.
        var (standInId, standInPhone) = await NewPmAsync();
        var today = await WithDbAsync(db => DisplaySettings.TodayAsync(db, CancellationToken.None));

        await LoginAsync("PM");
        var delegation = await ReadJsonAsync(await PostAsync("/api/approval-delegations", new
        {
            delegateUserId = standInId,
            startDate = today,
            endDate = today.AddDays(2),
            sources = new[] { PendingApprovalSources.ScheduleExtension },
            reason = "Nghỉ phép năm",
        }));
        try
        {
            Client.DefaultRequestHeaders.Authorization = null;
            await AuthTestHelper.AuthenticateAsync(Client,
                client => AuthTestHelper.LoginAsync(client, standInPhone, TestDataSeeder.DefaultPassword));
            var queue = await ReadJsonAsync(await Client.GetAsync("/api/my-work/approvals"));
            queue.GetProperty("items").EnumerateArray().Should().ContainSingle(item =>
                item.GetProperty("source").GetString() == PendingApprovalSources.ScheduleExtension
                && item.GetProperty("id").GetInt32() == id);
            var waiting = await ReadJsonAsync(await Client.GetAsync($"{path}/{id}"));
            waiting.GetProperty("evidenceFiles")[0].GetProperty("fileName").GetString().Should().Be("bien-ban.pdf");
            using (var file = await Client.GetAsync($"{path}/{id}/evidence/{documentId}"))
                (await file.Content.ReadAsStringAsync()).Should().Be(EvidenceContent, "the delegate reads what they approve");
            (await Client.GetAsync($"{path}/{id}/evidence/{documentId + 1}")).StatusCode
                .Should().Be(HttpStatusCode.NotFound, "only the files of this request are served");
            var approved = await ReadJsonAsync(await PostAsync($"{path}/{id}/decision", new { approved = true, rowVersion = Version(waiting) }));

            approved.GetProperty("status").GetString().Should().Be("Approved");
            approved.GetProperty("approverUserId").GetInt32().Should().Be(fixture.PmUserId, "the decision runs as the away PM");
            (await WithDbAsync(db => db.ApprovalDelegationUses.AsNoTracking()
                    .AnyAsync(x => x.Source == PendingApprovalSources.ScheduleExtension && x.RecordId == id)))
                .Should().BeTrue("the history shows who decided on behalf");
        }
        finally
        {
            await LoginAsync("PM");
            (await PostAsync($"/api/approval-delegations/{delegation.GetProperty("id").GetInt32()}/revoke", new { })).Dispose();
        }
    }

    [Fact]
    public async Task ARequestOfAClosedProject_LeavesTheApprovalQueue()
    {
        var fixture = await SeedAsync();
        var path = $"/api/operational-projects/{fixture.ProjectId}/construction/schedule-extensions";
        var (id, _) = await SubmitRequestAsync(fixture, path);
        await WithDbAsync(async db =>
        {
            (await db.OperationalProjects.SingleAsync(x => x.Id == fixture.ProjectId)).Status = OperationalProjectStatus.Cancelled;
            return await db.SaveChangesAsync();
        });

        await LoginAsync("PM");
        var queue = await ReadJsonAsync(await Client.GetAsync("/api/my-work/approvals"));

        queue.GetProperty("items").EnumerateArray().Should().NotContain(item =>
            item.GetProperty("source").GetString() == PendingApprovalSources.ScheduleExtension
            && item.GetProperty("id").GetInt32() == id, "nobody can decide it any more");
    }

    [Fact]
    public async Task EvidenceTheRequesterCannotRead_IsRefused()
    {
        var fixture = await SeedAsync();
        // The site commander holds no CRM right, so a pre-design file stays closed to them.
        var documentId = await UploadAsync(fixture.ProjectId, "bao-gia.pdf", "CrmPreDesign");
        await LoginAsync("SITE_COMMANDER");

        using var refused = await PostAsync($"/api/operational-projects/{fixture.ProjectId}/construction/schedule-extensions", new
        {
            constructionTaskId = fixture.TaskId,
            extraDays = 3,
            cause = "Material",
            explanation = "Vật tư về muộn ba ngày so với kế hoạch.",
            evidenceDocumentIds = new[] { documentId },
        }, HttpStatusCode.BadRequest);
        (await refused.Content.ReadAsStringAsync()).Should().Contain("PROJECT_DOCUMENT_NOT_READABLE");

        (await WithDbAsync(db => db.ScheduleExtensionRequests.AnyAsync(x => x.OperationalProjectId == fixture.ProjectId)))
            .Should().BeFalse();
    }

    private const string EvidenceContent = "%PDF-1.4 bien ban hien truong";

    private async Task<long> UploadAsync(int projectId, string fileName, string category = "ConstructionDiary")
    {
        await LoginAsync("PM");
        var file = new ByteArrayContent(System.Text.Encoding.UTF8.GetBytes(EvidenceContent));
        file.Headers.ContentType = new("application/pdf");
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/operational-projects/{projectId}/documents")
        {
            Content = new MultipartFormDataContent { { file, "file", fileName }, { new StringContent(category), "category" } },
        };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));
        var response = await Client.SendAsync(request);
        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        return (await ReadJsonAsync(response)).GetProperty("id").GetInt64();
    }

    private async Task<(int Id, JsonElement Submitted)> SubmitRequestAsync(Fixture fixture, string path, params long[] evidence)
    {
        await LoginAsync("SITE_COMMANDER");
        var created = await ReadJsonAsync(await PostAsync(path, new
        {
            constructionTaskId = fixture.TaskId,
            extraDays = 5,
            cause = "Weather",
            explanation = "Mưa kéo dài, không đổ bê tông móng được.",
            evidenceDocumentIds = evidence,
        }, HttpStatusCode.Created));
        var id = created.GetProperty("id").GetInt32();
        return (id, await ReadJsonAsync(await PostAsync($"{path}/{id}/submit", new { rowVersion = Version(created) })));
    }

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

    private Task<(int Id, string Phone)> NewPmAsync() => WithDbAsync(async db =>
    {
        var role = await db.Roles.SingleAsync(x => x.Code == "PM");
        var user = new ApplicationUser
        {
            PhoneNumber = "09" + Random.Shared.Next(10_000_000, 99_999_999).ToString(System.Globalization.CultureInfo.InvariantCulture),
            FullName = "PM trực thay",
            Email = $"pm.{Guid.NewGuid():N}@nihome.test",
            RoleEntityId = role.Id,
            DepartmentRoleGroupId = role.RoleGroupId,
            IsActive = true,
        };
        user.PasswordHash = new PasswordService().Hash(user, TestDataSeeder.DefaultPassword);
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return (user.Id, user.PhoneNumber);
    });

    private sealed record Fixture(int ProjectId, int TaskId, int PmUserId);

    private Task<Fixture> SeedAsync() => WithDbAsync(async db =>
    {
        var phones = new[] { "SITE_COMMANDER", "PM" }.Select(code => TestDataSeeder.BusinessRolePhonesByCode[code]).ToList();
        var users = await db.Users.Where(x => phones.Contains(x.PhoneNumber!)).ToListAsync();
        var pm = users.Single(x => x.PhoneNumber == TestDataSeeder.BusinessRolePhonesByCode["PM"]);
        var customer = new Customer
        {
            Name = "Extension customer",
            Type = CustomerType.Company,
            SourceCode = "referral",
            Contacts = [new() { FullName = "Extension contact", Phone = "0912345678", IsPrimary = true }],
        };
        var project = new OperationalProject
        {
            Code = UniqueSlug("PJ-GH").ToUpperInvariant(),
            Name = "Nhà xưởng gia hạn",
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
        var task = new ConstructionTask
        {
            OperationalProjectId = project.Id,
            TaskCode = "T-01",
            Name = "Đổ bê tông móng",
            PlannedStart = new DateOnly(2027, 1, 1),
            PlannedEnd = new DateOnly(2027, 3, 1),
        };
        db.ConstructionTasks.Add(task);
        await db.SaveChangesAsync();
        return new Fixture(project.Id, task.Id, pm.Id);
    });
}
