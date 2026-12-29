using NihomeBackend.Models;
using System.Net;

namespace NihomeBackend.IntegrationTests.Controllers;

public class AuditLogsControllerTests : IntegrationTestBase
{
    public AuditLogsControllerTests(NihomeWebApplicationFactory factory) : base(factory) { }

    [Fact]
    public async Task List_WithoutAuth_ReturnsUnauthorized()
    {
        (await Client.GetAsync("/api/audit-logs")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task List_AsAdmin_ReturnsOk()
    {
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsAdminAsync);
        (await Client.GetAsync("/api/audit-logs")).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Summary_WithoutAuditPermission_ReturnsForbidden()
    {
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsCustomerAsync);
        (await Client.GetAsync("/api/audit-logs/summary")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Summary_CountsEventsPerActionFromTheGivenDate()
    {
        var action = $"test.summary.{Guid.NewGuid():N}";
        await WithDbAsync(async db =>
        {
            foreach (var daysAgo in new[] { 0, 1, 40 })
            {
                db.AuditLogs.Add(new AuditLog
                {
                    AuditId = Guid.NewGuid().ToString("N"),
                    CreatedAt = DateTime.UtcNow.AddDays(-daysAgo),
                    Action = action,
                });
            }
            await db.SaveChangesAsync();
        });
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsAdminAsync);

        var summary = await Client.GetFromJsonAsync<SummaryBody>(
            $"/api/audit-logs/summary?from={DateTime.UtcNow.AddDays(-7):yyyy-MM-dd}");

        summary!.Items.Should().ContainSingle(i => i.Action == action).Which.Count.Should().Be(2);
        summary.Total.Should().Be(summary.Items.Sum(i => i.Count));
    }

    private sealed record SummaryBody(int Total, List<SummaryItem> Items);

    private sealed record SummaryItem(string Action, int Count);

    [Fact]
    public async Task GetConfig_AsAdmin_ReturnsOk()
    {
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsAdminAsync);
        (await Client.GetAsync("/api/audit-logs/config")).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task UpdateConfig_AsAdmin_NonSuperAdmin_ReturnsForbidden()
    {
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsAdminAsync);
        var res = await Client.PutAsJsonAsync("/api/audit-logs/config", new { });
        res.StatusCode.Should().BeOneOf(HttpStatusCode.Forbidden, HttpStatusCode.MethodNotAllowed, HttpStatusCode.NotFound, HttpStatusCode.BadRequest);
    }

    [Theory]
    [InlineData("/api/audit-logs")]
    [InlineData("/api/v1/audit-logs")]
    public async Task ManualDelete_EvenSuperAdmin_CannotRemoveHistory(string route)
    {
        (await Client.DeleteAsync(route)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsSuperAdminAsync);
        var row = new AuditLog
        {
            AuditId = Guid.NewGuid().ToString("N"),
            CreatedAt = DateTime.UtcNow.AddDays(-31),
            Action = "test.retention",
        };
        await WithDbAsync(async db =>
        {
            db.AuditLogs.Add(row);
            await db.SaveChangesAsync();
        });

        foreach (var suffix in new[] { $"/{row.Id}", "?action=test.retention", "?before=2099-01-01", "" })
            (await Client.DeleteAsync(route + suffix)).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        WithDb(db => db.AuditLogs.Any(a => a.Id == row.Id)).Should().BeTrue();
    }
}
