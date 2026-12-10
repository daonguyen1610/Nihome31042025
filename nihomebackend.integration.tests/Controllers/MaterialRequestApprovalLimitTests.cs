using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Services;

namespace NihomeBackend.IntegrationTests.Controllers;

/// <summary>
/// Limit A of the NICON approval matrix (section 6): a material request up to it is approved by the
/// project's PM, above it by BGĐ. Admin sets the limit; Cung ứng raises and sends the request.
/// </summary>
public sealed class MaterialRequestApprovalLimitTests(NihomeWebApplicationFactory factory) : IntegrationTestBase(factory)
{
    private const string LimitUrl = "/api/site-settings/procurement-limit";
    private const decimal UnitPrice = 1_000_000m;

    [Fact]
    public async Task WithLimitA_ThePmApprovesARequestWithinIt_AndOnlyBgdApprovesOneAboveIt()
    {
        try
        {
            (await AdminSetsLimitAsync(100_000_000m)).StatusCode.Should().Be(HttpStatusCode.OK);
            var fixture = await SeedProjectAsync();

            var within = await SendRequestAsync(fixture, 50m);
            within.GetProperty("requiresBoardApproval").GetBoolean().Should().BeFalse();
            within.GetProperty("approvalLimit").GetDecimal().Should().Be(100_000_000m);
            within.GetProperty("requestedAmount").GetDecimal().Should().Be(50_000_000m);
            var (pm, bgd) = await WithDbAsync(async db =>
                (await PendingApprovalFixture.UserIdAsync(db, "PM"), await PendingApprovalFixture.UserIdAsync(db, "BGD")));
            (await NotifiedAsync(Id(within))).Should().Contain(pm).And.NotContain(bgd, "the PM decides a request within limit A");
            (await EmailedAsync(Id(within), ProcurementEmails.RequestRequested)).Should().Contain([pm, bgd],
                "everyone the server lets decide gets the approval email (FR-036)");
            (await DecideAsync("PM", fixture, within)).StatusCode.Should().Be(HttpStatusCode.OK);

            var above = await SendRequestAsync(fixture, 150m);
            above.GetProperty("requiresBoardApproval").GetBoolean().Should().BeTrue();
            (await NotifiedAsync(Id(above))).Should().Contain(bgd).And.NotContain(pm, "BGĐ decides a request above limit A");
            (await EmailedAsync(Id(above), ProcurementEmails.RequestRequested)).Should().Contain(bgd).And.NotContain(pm);
            (await PmSeesAsync(Id(above))).Should().BeFalse("only BGĐ decides a request above limit A");
            (await DetailAsync("PM", fixture, Id(above))).GetProperty("canDecide").GetBoolean().Should().BeFalse();
            using (var refused = await DecideAsync("PM", fixture, above))
            {
                refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
                (await refused.Content.ReadAsStringAsync()).Should().Contain("MATERIAL_REQUEST_BOARD_ONLY");
            }
            (await DetailAsync("BGD", fixture, Id(above))).GetProperty("canDecide").GetBoolean().Should().BeTrue();
            using (var approved = await DecideAsync("BGD", fixture, above))
                (await ReadJsonAsync(approved)).GetProperty("status").GetString().Should().Be("Approved");
            (await EmailedAsync(Id(above), ProcurementEmails.RequestApproved)).Should().Equal(fixture.ProcurementUserId);
        }
        finally
        {
            await AdminSetsLimitAsync(null);
        }
    }

    [Fact]
    public async Task WithoutLimitA_ThePmApprovesAnyRequest()
    {
        (await AdminSetsLimitAsync(null)).StatusCode.Should().Be(HttpStatusCode.OK);
        var fixture = await SeedProjectAsync();

        var request = await SendRequestAsync(fixture, 400m);

        request.GetProperty("requiresBoardApproval").GetBoolean().Should().BeFalse();
        request.GetProperty("approvalLimit").ValueKind.Should().Be(JsonValueKind.Null);
        using var approved = await DecideAsync("PM", fixture, request);
        (await ReadJsonAsync(approved)).GetProperty("status").GetString().Should().Be("Approved");
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(100.5)]
    public async Task ALimitThatIsNegativeOrHasDecimals_IsRefusedWithCode(decimal limit)
    {
        using var response = await AdminSetsLimitAsync(limit);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync()).Should().Contain("PROCUREMENT_LIMIT_INVALID");
    }

    private async Task<HttpResponseMessage> AdminSetsLimitAsync(decimal? limit)
    {
        await LoginAsync("ADMIN");
        return await Client.PutAsJsonAsync(LimitUrl, new { limit });
    }

    private sealed record Fixture(int ProjectId, int ProcurementUserId, int BoqLineId);

    private Task<Fixture> SeedProjectAsync() => WithDbAsync(async db =>
    {
        var pm = await PendingApprovalFixture.UserIdAsync(db, "PM");
        var procurement = await PendingApprovalFixture.UserIdAsync(db, "PROCUREMENT");
        var customer = new Customer { Type = CustomerType.Company, Name = "Limit A customer", SourceCode = "referral" };
        var project = new OperationalProject
        {
            Code = $"PJ-LA-{Guid.NewGuid():N}"[..28],
            Name = "Nhà xưởng hạn mức A",
            Customer = customer,
            ProjectManagerUserId = pm,
        };
        db.OperationalProjects.Add(project);
        await db.SaveChangesAsync();
        db.OperationalProjectMembers.Add(new OperationalProjectMember
        {
            OperationalProjectId = project.Id,
            UserId = procurement,
            Position = "Procurement",
            StartedAt = DateTime.UtcNow,
            CreatedByUserId = pm,
            UpdatedByUserId = pm,
        });
        var revision = new ProjectBoqRevision
        {
            OperationalProjectId = project.Id,
            RevisionNumber = 1,
            Status = ProjectBoqRevisionStatus.Approved,
            ApprovedAt = DateTime.UtcNow,
            PreparedByUserId = pm,
            Lines = [new ProjectBoqLine
            {
                ItemCode = "STEEL",
                Description = "Thép kết cấu",
                Unit = "tấn",
                ApprovedQuantity = 1_000m,
                BudgetUnitPrice = UnitPrice,
                Amount = 1_000m * UnitPrice,
            }],
        };
        db.ProjectBoqRevisions.Add(revision);
        await db.SaveChangesAsync();
        return new Fixture(project.Id, procurement, revision.Lines.Single().Id);
    });

    private async Task<JsonElement> SendRequestAsync(Fixture fixture, decimal quantity)
    {
        await LoginAsync("PROCUREMENT");
        var path = $"/api/operational-projects/{fixture.ProjectId}/procurement/material-requests";
        using var created = await PostAsync(path, new
        {
            responsibleSiteUserId = fixture.ProcurementUserId,
            assignedProcurementUserId = fixture.ProcurementUserId,
            requiredAt = DateTime.UtcNow.AddDays(5),
            lines = new[] { new { projectBoqLineId = fixture.BoqLineId, requestedQuantity = quantity } },
        });
        created.StatusCode.Should().Be(HttpStatusCode.Created, await created.Content.ReadAsStringAsync());
        var draft = await ReadJsonAsync(created);
        using var submitted = await PostAsync($"{path}/{Id(draft)}/submit", new { rowVersion = Version(draft) });
        submitted.StatusCode.Should().Be(HttpStatusCode.OK, await submitted.Content.ReadAsStringAsync());
        return await ReadJsonAsync(submitted);
    }

    private async Task<HttpResponseMessage> DecideAsync(string role, Fixture fixture, JsonElement request)
    {
        await LoginAsync(role);
        return await PostAsync(
            $"/api/operational-projects/{fixture.ProjectId}/procurement/material-requests/{Id(request)}/decision",
            new { approved = true, rowVersion = Version(request) });
    }

    private async Task<JsonElement> DetailAsync(string role, Fixture fixture, int id)
    {
        await LoginAsync(role);
        return await ReadJsonAsync(await Client.GetAsync(
            $"/api/operational-projects/{fixture.ProjectId}/procurement/material-requests/{id}"));
    }

    private async Task<bool> PmSeesAsync(int id)
    {
        await LoginAsync("PM");
        var body = await ReadJsonAsync(await Client.GetAsync("/api/my-work/approvals"));
        return body.GetProperty("items").EnumerateArray().Any(item =>
            item.GetProperty("source").GetString() == PendingApprovalSources.MaterialRequest && item.GetProperty("id").GetInt32() == id);
    }

    private Task<List<int>> NotifiedAsync(int requestId) => WithDbAsync(db => db.Notifications.AsNoTracking()
        .Where(item => item.RefEntityId == requestId && item.TemplateCode == "procurement.material-request.submitted")
        .Select(item => item.UserId).ToListAsync());

    private Task<List<int>> EmailedAsync(int requestId, string code) => WithDbAsync(db => db.ApprovalEmails.AsNoTracking()
        .Where(item => item.RefEntityType == ProcurementEmails.RequestRefType && item.RefEntityId == requestId && item.TemplateCode == code)
        .Select(item => item.ToUserId).ToListAsync());

    private static int Id(JsonElement json) => json.GetProperty("id").GetInt32();
    private static string Version(JsonElement json) => json.GetProperty("rowVersion").GetString()!;

    private async Task<HttpResponseMessage> PostAsync(string url, object body)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(body) };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        return await Client.SendAsync(request);
    }

    private async Task LoginAsync(string role)
    {
        Client.DefaultRequestHeaders.Authorization = null;
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, role));
    }
}
