using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NihomeBackend.Models;
using NihomeBackend.Services.GoogleDrive;

namespace NihomeBackend.IntegrationTests.Controllers;

/// <summary>The documents fixture with the real Drive settings store, so ADMIN can save the switch.</summary>
public sealed class DriveFolderAccessWebApplicationFactory : OperationalProjectDocumentsWebApplicationFactory
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IGoogleDriveSettingsStore>();
            services.AddScoped<IGoogleDriveSettingsStore, GoogleDriveSettingsStore>();
        });
    }
}

public sealed class DriveFolderAccessTests(DriveFolderAccessWebApplicationFactory factory)
    : IntegrationTestBase(factory), IClassFixture<DriveFolderAccessWebApplicationFactory>
{
    private const string Settings = "/api/site-settings/google-drive";

    [Fact]
    public async Task Team_access_follows_membership_and_the_admin_switch()
    {
        // The connection is configured before any folder is bound, as on a real install.
        await SaveSwitchAsync(true);
        var project = await CreateProjectAsync();
        var architect = await UserAsync("ARCHITECT");
        var pm = await UserAsync("PM");

        await AuthenticateAsync("PM");
        using var added = await SendAsync(HttpMethod.Post, $"{Team(project.Id)}/members", Member(architect.Id));
        added.StatusCode.Should().Be(HttpStatusCode.Created, await added.Content.ReadAsStringAsync());
        var member = await added.Content.ReadFromJsonAsync<JsonElement>();
        await RunPassAsync();

        var granted = project.Folders.Where(folder => factory.DriveViewers(folder.Value).Contains(architect.Email))
            .Select(folder => folder.Key).ToList();
        granted.Should().NotBeEmpty().And.NotContain(ProjectDocumentCategory.Finance);
        factory.DriveViewers(project.Folders[ProjectDocumentCategory.Finance]).Should().Equal(pm.Email);

        // Drive never shows more than the web: every file of a granted folder is listed for that person.
        await AuthenticateAsync("ARCHITECT");
        var listed = await Client.GetFromJsonAsync<JsonElement>($"/api/operational-projects/{project.Id}/documents");
        var readable = listed.EnumerateArray().Select(item => item.GetProperty("originalFileName").GetString()).ToList();
        readable.Should().Contain(granted.Select(FileName)).And.NotContain(FileName(ProjectDocumentCategory.Finance));

        // Permanent deletion is a supervision task, not a step of the flow under test.
        await AuthenticateAsync("SUPER_ADMIN");
        foreach (var url in new[] { $"/api/operational-projects/{project.Id}", $"/api/users/{architect.Id}" })
        {
            var impact = await Client.GetStringAsync($"{url}/deletion-impact");
            impact.Should().Contain(".driveAccess");
        }

        await AuthenticateAsync("PM");
        using var ended = await SendAsync(HttpMethod.Put,
            $"{Team(project.Id)}/members/{member.GetProperty("id").GetInt32()}",
            Member(architect.Id, DateTime.UtcNow, member.GetProperty("rowVersion").GetString()));
        ended.StatusCode.Should().Be(HttpStatusCode.OK, await ended.Content.ReadAsStringAsync());
        await RunPassAsync();
        project.Folders.Values.SelectMany(factory.DriveViewers).Should().NotContain(architect.Email);
        factory.DriveViewers(project.Folders[ProjectDocumentCategory.Finance]).Should().Equal(pm.Email);

        await SaveSwitchAsync(false);
        await RunPassAsync();
        project.Folders.Values.SelectMany(factory.DriveViewers).Should().BeEmpty();
    }

    [Fact]
    public async Task Folder_access_list_and_retry_need_the_settings_permissions()
    {
        await AuthenticateAsync("PM");
        (await Client.GetAsync($"{Settings}/folder-access")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await Client.PostAsync($"{Settings}/folder-access/1/retry", null)).StatusCode
            .Should().Be(HttpStatusCode.Forbidden);

        await AuthenticateAsync("ADMIN");
        (await Client.GetAsync($"{Settings}/folder-access")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await Client.PostAsync($"{Settings}/folder-access/999999/retry", null)).StatusCode
            .Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task A_stored_secret_that_cannot_be_read_can_still_be_replaced()
    {
        await SaveSwitchAsync(false);
        await WithDbAsync(async db =>
        {
            (await db.GoogleDriveCredentials.SingleAsync()).ProtectedClientSecret = "written-with-a-lost-key";
            return await db.SaveChangesAsync();
        });

        await SaveSwitchAsync(false);

        (await Client.GetAsync($"{Settings}/folder-access")).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    private sealed record Fixture(int Id, Dictionary<ProjectDocumentCategory, string> Folders);

    private static string Team(int projectId) => $"/api/operational-projects/{projectId}/team";

    private static string FileName(ProjectDocumentCategory category) => $"{category}.pdf";

    private static object Member(int userId, DateTime? endedAt = null, string? rowVersion = null) => new
    {
        userId,
        position = "Project Architect",
        startedAt = DateTime.UtcNow.AddDays(-1),
        endedAt,
        roles = new[] { new { roleCode = "Architect", scope = "Project" } },
        rowVersion,
    };

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string url, object body)
    {
        using var request = new HttpRequestMessage(method, url) { Content = JsonContent.Create(body) };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));
        return await Client.SendAsync(request);
    }

    private Task AuthenticateAsync(string roleCode) => AuthTestHelper.AuthenticateAsync(
        Client, client => AuthTestHelper.LoginAsRoleAsync(client, roleCode));

    private Task<ApplicationUser> UserAsync(string roleCode) => WithDbAsync(db => db.Users.AsNoTracking()
        .SingleAsync(user => user.Email == TestDataSeeder.BusinessRoleEmail(roleCode)));

    private async Task SaveSwitchAsync(bool on)
    {
        await AuthenticateAsync("ADMIN");
        var current = await Client.GetFromJsonAsync<JsonElement>($"{Settings}/configuration");
        using var response = await Client.PutAsJsonAsync($"{Settings}/configuration", new
        {
            enabled = true,
            clientId = "123456-nicon.apps.googleusercontent.com",
            clientSecret = "integration-secret",
            oAuthRedirectUri = "http://localhost:5043/api/site-settings/google-drive/oauth/callback",
            frontendReturnUrl = "/admin/settings?tab=drive",
            rootFolderId = "integration-root-folder",
            instanceId = "integration-tests",
            applicationName = "Nicon integration tests",
            folders = new GoogleDriveFolderOptions(),
            syncFolderAccess = on,
            rowVersion = current.GetProperty("rowVersion").GetString(),
        });
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
    }

    private async Task RunPassAsync()
    {
        using var scope = factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<IProjectDriveAccessSync>()
            .RunAsync(new DriveAccessPosition(0, 0), TimeSpan.FromMinutes(1));
    }

    private async Task<Fixture> CreateProjectAsync()
    {
        var pm = await UserAsync("PM");
        return await WithDbAsync(async db =>
        {
            (await db.SiteSettings.SingleAsync()).CompanyEmailDomain = "nihome.test";
            var customer = new Customer { Name = "Drive access customer", Type = CustomerType.Company, SourceCode = "referral" };
            db.Customers.Add(customer);
            await db.SaveChangesAsync();
            var project = new OperationalProject
            {
                Code = $"PJ-ACL-{Guid.NewGuid():N}"[..20],
                Name = "Drive access project",
                CustomerId = customer.Id,
                ProjectManagerUserId = pm.Id,
            };
            db.OperationalProjects.Add(project);
            await db.SaveChangesAsync();
            var folders = new[]
            {
                ProjectDocumentCategory.DesignBasic,
                ProjectDocumentCategory.ConstructionDiary,
                ProjectDocumentCategory.Finance,
            }.ToDictionary(category => category, category => $"{category}-{project.Id}");
            foreach (var (category, folderId) in folders)
            {
                db.ProjectDriveFolders.Add(new ProjectDriveFolder
                {
                    OperationalProjectId = project.Id,
                    Category = category,
                    DriveFolderId = folderId,
                });
                db.ProjectDocuments.Add(new ProjectDocument
                {
                    OperationalProjectId = project.Id,
                    Category = category,
                    SourceModule = ProjectDocumentSourceModule.General,
                    OriginalFileName = FileName(category),
                    ContentType = "application/pdf",
                });
            }
            await db.SaveChangesAsync();
            return new Fixture(project.Id, folders);
        });
    }
}
