using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;

namespace NihomeBackend.IntegrationTests.Controllers;

public sealed class QaQcTemplateSeedTests : IntegrationTestBase
{
    public QaQcTemplateSeedTests(NihomeWebApplicationFactory factory) : base(factory) { }

    [Fact]
    public async Task SiteQaQc_SeesNineteenReleasedBb07TemplatesOnAFreshDatabase()
    {
        var projectId = await CreateProjectWithSiteQaQcAsync();
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "SITE_QAQC"));

        var bb07 = await ListBb07Async(projectId);

        var byCode = bb07.GroupBy(item => item.GetProperty("code").GetString()).ToList();
        byCode.Should().HaveCount(19);
        byCode.Should().OnlyContain(group => group.Any(item =>
            item.GetProperty("version").GetInt32() == 1 && item.GetProperty("isPublished").GetBoolean()));
        var concrete = bb07.Single(item => item.GetProperty("code").GetString() == "BB07-I010-02"
            && item.GetProperty("version").GetInt32() == 1);
        JsonDocument.Parse(concrete.GetProperty("schemaJson").GetString()!).RootElement
            .GetProperty("items").GetArrayLength().Should().Be(10);
        new[] { "nameVi", "name", "nameZh", "nameJa" }
            .Should().OnlyContain(field => !string.IsNullOrWhiteSpace(concrete.GetProperty(field).GetString()));
    }

    [Fact]
    public async Task PhongCmVersion_SurvivesASeederRerun()
    {
        var projectId = await CreateProjectWithSiteQaQcAsync();
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "PM"));
        var templates = $"/api/operational-projects/{projectId}/construction/qa-qc/templates";

        using var created = await Send(HttpMethod.Post, templates, new
        {
            code = "BB07-I010-03",
            nameVi = "Biên bản nghiệm thu cốp pha (CM sửa)",
            name = "Formwork acceptance record (CM edit)",
            nameZh = "模板验收记录（CM修改）",
            nameJa = "型枠検収記録（CM修正）",
            schemaJson = """{"schemaVersion":1,"items":[{"code":"X1","title":"Do CM sửa","acceptanceCriteria":"Đạt"}]}""",
        });
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        var version2 = await ReadJsonAsync(created);
        version2.GetProperty("version").GetInt32().Should().BeGreaterThan(1);
        using var published = await Send(HttpMethod.Post, $"{templates}/{version2.GetProperty("id").GetInt32()}/publish",
            new { rowVersion = version2.GetProperty("rowVersion").GetString() });
        published.StatusCode.Should().Be(HttpStatusCode.OK);

        await WithDbAsync(db =>
        {
            QaQcTemplateSeeder.Seed(db);
            return Task.CompletedTask;
        });

        var formwork = (await ListBb07Async(projectId))
            .Where(item => item.GetProperty("code").GetString() == "BB07-I010-03").ToList();
        formwork.Select(item => item.GetProperty("version").GetInt32())
            .Should().BeEquivalentTo([1, version2.GetProperty("version").GetInt32()]);
        var edited = formwork.Single(item => item.GetProperty("version").GetInt32() == version2.GetProperty("version").GetInt32());
        edited.GetProperty("isPublished").GetBoolean().Should().BeTrue();
        edited.GetProperty("schemaJson").GetString().Should().Contain("Do CM sửa");
        (await ListBb07Async(projectId)).Select(item => item.GetProperty("code").GetString()).Distinct()
            .Should().HaveCount(19);
    }

    private async Task<List<JsonElement>> ListBb07Async(int projectId)
    {
        using var response = await Client.GetAsync($"/api/operational-projects/{projectId}/construction/qa-qc/templates");
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return (await ReadJsonAsync(response)).EnumerateArray()
            .Where(item => item.GetProperty("code").GetString()!.StartsWith("BB07-", StringComparison.Ordinal))
            .ToList();
    }

    private async Task<HttpResponseMessage> Send(HttpMethod method, string path, object payload)
    {
        var request = new HttpRequestMessage(method, path) { Content = JsonContent.Create(payload) };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));
        return await Client.SendAsync(request);
    }

    private Task<int> CreateProjectWithSiteQaQcAsync() => WithDbAsync(async db =>
    {
        var pm = await db.Users.SingleAsync(item => item.PhoneNumber == TestDataSeeder.BusinessRolePhonesByCode["PM"]);
        var qaQc = await db.Users.SingleAsync(item => item.PhoneNumber == TestDataSeeder.BusinessRolePhonesByCode["SITE_QAQC"]);
        var customer = new Customer
        {
            Name = "QA/QC template seed customer " + Guid.NewGuid().ToString("N")[..8],
            SourceCode = "referral",
            RelationshipStatus = CustomerRelationshipStatus.InProgress,
            Type = CustomerType.Company,
        };
        db.Customers.Add(customer);
        await db.SaveChangesAsync();
        var project = new OperationalProject
        {
            Code = $"PJ-QT-{Guid.NewGuid():N}"[..30],
            Name = "NICON QA/QC template seed project",
            CustomerId = customer.Id,
            ProjectManagerUserId = pm.Id,
            CreatedByUserId = pm.Id,
        };
        db.OperationalProjects.Add(project);
        await db.SaveChangesAsync();
        db.OperationalProjectMembers.Add(new OperationalProjectMember
        {
            OperationalProjectId = project.Id,
            UserId = qaQc.Id,
            Position = "Site QA/QC",
            StartedAt = DateTime.UtcNow,
            CreatedByUserId = pm.Id,
            UpdatedByUserId = pm.Id,
        });
        await db.SaveChangesAsync();
        return project.Id;
    });
}
