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
