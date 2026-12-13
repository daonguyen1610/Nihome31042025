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
    public async Task TaskWithAnExtensionRequest_CannotBeDeleted_AndKeepsItsRequest()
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
        using var response = await Client.DeleteAsync($"/api/construction-tasks/{fixture.TaskId}");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync()).Should().Contain("phiếu gia hạn tiến độ");
        (await WithDbAsync(db => db.ConstructionTasks.AnyAsync(x => x.Id == fixture.TaskId))).Should().BeTrue();
        (await WithDbAsync(db => db.ScheduleExtensionRequests.AnyAsync(x => x.ConstructionTaskId == fixture.TaskId))).Should().BeTrue();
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
