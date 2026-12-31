using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NihomeBackend.IntegrationTests.Infrastructure;
using NihomeBackend.Services;

namespace NihomeBackend.IntegrationTests.Controllers;

/// <summary>Company tax tasks with the default role grants (007 FR-073, FR-074).</summary>
public sealed class TaxTasksControllerTests(NihomeWebApplicationFactory factory) : IntegrationTestBase(factory)
{
    private const string Url = "/api/finance/tax-tasks";

    [Fact]
    public async Task TaxTask_IsSeenByTheFinanceTeamAndItsOwnPeopleOnly()
    {
        var assignee = await SignInAs("ARCHITECT");
        var otherAssignee = await SignInAs("MEP_ENGINEER");
        var approver = await SignInAs("DEPT_HEAD:DESIGN");
        await LoginAsync("ACCOUNTANT");

        var due = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-3);
        var task = await CreateAsync("Nộp tờ khai thuế GTGT", assignee, approver, due);
        var other = await CreateAsync("Nộp tiền thuế TNDN tạm tính", otherAssignee, approver, due.AddDays(20));
        var packageId = task.GetProperty("workPackageId").GetInt32();
        var taskId = task.GetProperty("id").GetInt32();
        other.GetProperty("workPackageId").GetInt32().Should().Be(packageId, "one package holds every tax task");

        var rows = await ReadJsonAsync(await Client.GetAsync(Url));
        var row = rows.EnumerateArray().Single(item => item.GetProperty("id").GetInt32() == taskId);
        row.GetProperty("isOverdue").GetBoolean().Should().BeTrue();
        rows[0].GetProperty("isOverdue").GetBoolean().Should().BeTrue("late tasks come first");

        // The second reminder carries the title, so it stops at people who may open the task.
        var today = await WithDbAsync(db => DisplaySettings.TodayAsync(db, CancellationToken.None));
        using (var scope = Factory.Services.CreateScope())
        {
            var reminders = scope.ServiceProvider.GetRequiredService<WorkTaskOverdueReminderService>();
            await reminders.SendDueAsync(today, CancellationToken.None);
            await reminders.SendDueAsync(today.AddDays(1), CancellationToken.None);
        }
        var escalated = await WithDbAsync(db => db.Notifications.AsNoTracking()
            .Where(item => item.RefEntityType == "DepartmentWorkTask" && item.RefEntityId == taskId &&
                item.TemplateCode == WorkTaskOverdueReminderService.EscalationTemplate)
            .Select(item => item.UserId).ToListAsync());
        var mayRead = await WithDbAsync(db =>
            new PermissionService(db).ActiveHoldersAsync(db, DepartmentWorkPackageService.TaxViewPermission));
        escalated.Should().NotBeEmpty().And.OnlyContain(id => mayRead.Contains(id));

        // Every write path refuses a copied person who could not open the task.
        var outsider = await SignInAs("USER");
        await LoginAsync("ACCOUNTANT");
        using var copied = new HttpRequestMessage(HttpMethod.Post, Url)
        {
            Content = JsonContent.Create(new
            {
                title = "Quyết toán thuế",
                assigneeUserId = assignee,
                approverUserId = approver,
                ccUserIds = new[] { outsider },
                dueDate = due,
            }),
        };
        copied.Headers.TryAddWithoutValidation("Idempotency-Key", Guid.NewGuid().ToString("N"));
        var refused = await Client.SendAsync(copied);
        (await refused.Content.ReadAsStringAsync()).Should().Contain("TAX_CC_NO_ACCESS");

        // The package is never deleted by hand, and the generic form cannot make another one.
        (await Client.GetAsync($"/api/work-packages/{packageId}/deletion-impact")).StatusCode
            .Should().Be(HttpStatusCode.NotFound);

        await LoginAsync("ARCHITECT");
        (await Client.GetAsync(Url)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var package = await ReadJsonAsync(await Client.GetAsync($"/api/work-packages/{packageId}"));
        var seen = package.GetProperty("tasks").EnumerateArray().Select(item => item.GetProperty("id").GetInt32());
        seen.Should().Contain(taskId).And.NotContain(other.GetProperty("id").GetInt32());
        var history = await ReadJsonAsync(await Client.GetAsync($"/api/work-packages/{packageId}/history"));
        history.EnumerateArray().Should().OnlyContain(item =>
            item.GetProperty("entityType").GetString() == "Task" && item.GetProperty("entityId").GetInt32() == taskId);

        // Sharing the assignee's department gives nothing.
        await LoginAsync("STRUCT_ENGINEER");
        (await Client.GetAsync($"/api/work-packages/{packageId}")).StatusCode.Should().Be(HttpStatusCode.NotFound);

        await LoginAsync("ACCOUNTANT");
        using var archive = new HttpRequestMessage(HttpMethod.Delete, $"{Url}/{taskId}");
        archive.Headers.TryAddWithoutValidation("If-Match", $"\"{row.GetProperty("rowVersion").GetString()}\"");
        var archived = await Client.SendAsync(archive);
        archived.StatusCode.Should().Be(HttpStatusCode.NoContent, await archived.Content.ReadAsStringAsync());
        (await ReadJsonAsync(await Client.GetAsync(Url))).EnumerateArray()
            .Should().NotContain(item => item.GetProperty("id").GetInt32() == taskId);
    }

    [Fact]
    public async Task ARoleWithoutTheTaxRight_CannotCreate()
    {
        await LoginAsync("WAREHOUSE");

        (await Client.GetAsync(Url)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await Client.GetAsync($"{Url}/people")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    private Task LoginAsync(string role)
    {
        Client.DefaultRequestHeaders.Authorization = null;
        return AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, role));
    }

    private async Task<int> SignInAs(string role)
    {
        await LoginAsync(role);
        return UserIdOf(Client);
    }

    private async Task<JsonElement> CreateAsync(string title, int assigneeUserId, int approverUserId, DateOnly due)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, Url)
        {
            Content = JsonContent.Create(new { title, assigneeUserId, approverUserId, dueDate = due }),
        };
        request.Headers.TryAddWithoutValidation("Idempotency-Key", Guid.NewGuid().ToString("N"));
        var response = await Client.SendAsync(request);
        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        return await ReadJsonAsync(response);
    }
}
