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

        // The project manager attaches the dossier to a Project; the same request now succeeds.
        var projectId = await WithDbAsync(async db =>
        {
            var project = new OperationalProject { Code = $"PJ-Q16-{Guid.NewGuid():N}"[..16], Name = "Dự án Q-16", CustomerId = customerId };
            db.OperationalProjects.Add(project);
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
            var project = new OperationalProject { Code = $"PJ-Q16-{Guid.NewGuid():N}"[..16], Name = "Dự án một bàn giao", CustomerId = customerId };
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
