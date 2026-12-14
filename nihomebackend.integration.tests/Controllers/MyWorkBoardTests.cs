using System.Net;
using System.Text.Json;
using NihomeBackend.Data;
using NihomeBackend.Models;

namespace NihomeBackend.IntegrationTests.Controllers;

/// <summary>
/// The Board tab of Việc của tôi moves a card with the work task endpoints that already exist,
/// using what the plan query returns (the work package id, the row version and whether the task
/// needs the assigner's confirmation). The Trưởng bộ phận Thiết kế assigns, the KTS does the work.
/// </summary>
public sealed class MyWorkBoardTests(NihomeWebApplicationFactory factory) : IntegrationTestBase(factory)
{
    private Task<(int PackageId, int TaskId)> AddTaskAsync(bool projectWork, bool ownTask = false) => WithDbAsync(async db =>
    {
        var ids = await WorkTaskFixture.AddAsync(db, -2, 5,
            assigneeRole: ownTask ? WorkTaskFixture.AssignerRole : WorkTaskFixture.AssigneeRole);
        var package = await db.DepartmentWorkPackages.FindAsync(ids.PackageId);
        package!.Status = WorkPackageStatus.Active;
        if (projectWork)
        {
            package.Kind = WorkPackageKind.Project;
            package.OperationalProjectId = (await PendingApprovalFixture.ProjectAsync(db)).Id;
        }

        await db.SaveChangesAsync();
        return ids;
    });

    private async Task<JsonElement> CardAsync(string role, int taskId)
    {
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, role));
        var today = DateTime.UtcNow.Date;
        var url = $"/api/my-work?from={today.AddDays(-30):yyyy-MM-dd}&to={today.AddDays(30):yyyy-MM-dd}";
        var body = await ReadJsonAsync(await Client.GetAsync(url));
        return body.GetProperty("items").EnumerateArray().Single(entry =>
            entry.GetProperty("source").GetString() == "WorkTask" && entry.GetProperty("id").GetInt32() == taskId);
    }

    private async Task<HttpResponseMessage> MoveAsync(HttpMethod method, string url, JsonElement card,
        Func<string, object> body)
    {
        var rowVersion = card.GetProperty("rowVersion").GetString()!;
        using var request = new HttpRequestMessage(method, url) { Content = JsonContent.Create(body(rowVersion)) };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));
        request.Headers.TryAddWithoutValidation("If-Match", $"\"{rowVersion}\"");
        return await Client.SendAsync(request);
    }

    private async Task ProgressAsync(int packageId, int taskId, string status, int percent)
    {
        var card = await CardAsync(WorkTaskFixture.AssigneeRole, taskId);
        using var response = await MoveAsync(HttpMethod.Put, $"/api/work-packages/{packageId}/tasks/{taskId}/progress",
            card, rowVersion => new { progressPercent = percent, status, rowVersion });
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
    }

    private async Task<HttpResponseMessage> ConfirmAsync(string role, int packageId, int taskId) =>
        await MoveAsync(HttpMethod.Post, $"/api/work-packages/{packageId}/tasks/{taskId}/verify",
            await CardAsync(role, taskId), rowVersion => new { confirm = true, rowVersion });

    [Fact]
    public async Task Priority_TheAssigneeRaisesTheirOwnTask_AndItJoinsThePrioritySection()
    {
        var (packageId, taskId) = await AddTaskAsync(projectWork: true);
        var url = $"/api/work-packages/{packageId}/tasks/{taskId}/priority";

        var before = await CardAsync(WorkTaskFixture.AssigneeRole, taskId);
        await AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, "SALE"));
        using var refused = await MoveAsync(HttpMethod.Put, url, before, rowVersion => new { priority = "Urgent", reason = "Khách cần gấp", rowVersion });
        refused.IsSuccessStatusCode.Should().BeFalse();
        var unchanged = await CardAsync(WorkTaskFixture.AssigneeRole, taskId);
        unchanged.GetProperty("priority").GetString().Should().Be("Medium");

        using var accepted = await MoveAsync(HttpMethod.Put, url, unchanged,
            rowVersion => new { priority = "Urgent", reason = "Khách cần gấp", rowVersion });
        accepted.StatusCode.Should().Be(HttpStatusCode.OK, await accepted.Content.ReadAsStringAsync());
        var card = await CardAsync(WorkTaskFixture.AssigneeRole, taskId);
        card.GetProperty("priority").GetString().Should().Be("Urgent");
        card.GetProperty("isPriority").GetBoolean().Should().BeTrue();
    }

    [Fact]
    public async Task ProjectTask_GoesThroughChoXacNhan_AndOnlyTheAssignerMovesItToXong()
    {
        var (packageId, taskId) = await AddTaskAsync(projectWork: true);

        var card = await CardAsync(WorkTaskFixture.AssigneeRole, taskId);
        card.GetProperty("containerId").GetInt32().Should().Be(packageId);
        card.GetProperty("requiresVerification").GetBoolean().Should().BeTrue();

        await ProgressAsync(packageId, taskId, "InProgress", 1);
        await ProgressAsync(packageId, taskId, "Completed", 100);
        (await CardAsync(WorkTaskFixture.AssigneeRole, taskId)).GetProperty("status").GetString().Should().Be("Completed");

        using var byAssignee = await ConfirmAsync(WorkTaskFixture.AssigneeRole, packageId, taskId);
        byAssignee.IsSuccessStatusCode.Should().BeFalse("the person who did the work does not confirm it");

        using var byAssigner = await ConfirmAsync(WorkTaskFixture.AssignerRole, packageId, taskId);
        byAssigner.StatusCode.Should().Be(HttpStatusCode.OK, await byAssigner.Content.ReadAsStringAsync());
        (await CardAsync(WorkTaskFixture.AssignerRole, taskId)).GetProperty("status").GetString().Should().Be("Verified");
    }

    [Fact]
    public async Task InternalTaskGivenToSomeoneElse_AlsoWaitsForTheAssigner()
    {
        var (packageId, taskId) = await AddTaskAsync(projectWork: false);

        (await CardAsync(WorkTaskFixture.AssigneeRole, taskId))
            .GetProperty("requiresVerification").GetBoolean().Should().BeTrue();

        await ProgressAsync(packageId, taskId, "InProgress", 1);
        await ProgressAsync(packageId, taskId, "Completed", 100);

        using var byAssigner = await ConfirmAsync(WorkTaskFixture.AssignerRole, packageId, taskId);
        byAssigner.StatusCode.Should().Be(HttpStatusCode.OK, await byAssigner.Content.ReadAsStringAsync());
        (await CardAsync(WorkTaskFixture.AssignerRole, taskId)).GetProperty("status").GetString().Should().Be("Verified");
    }

    [Fact]
    public async Task InternalTaskTheAssignerGaveThemselves_NeedsNoConfirmation_SoCompletingItIsTheEnd()
    {
        var (packageId, taskId) = await AddTaskAsync(projectWork: false, ownTask: true);

        (await CardAsync(WorkTaskFixture.AssignerRole, taskId))
            .GetProperty("requiresVerification").GetBoolean().Should().BeFalse();

        var card = await CardAsync(WorkTaskFixture.AssignerRole, taskId);
        foreach (var (status, percent) in new[] { ("InProgress", 1), ("Completed", 100) })
        {
            card = await CardAsync(WorkTaskFixture.AssignerRole, taskId);
            using var response = await MoveAsync(HttpMethod.Put, $"/api/work-packages/{packageId}/tasks/{taskId}/progress",
                card, rowVersion => new { progressPercent = percent, status, rowVersion });
            response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        }

        (await CardAsync(WorkTaskFixture.AssignerRole, taskId)).GetProperty("status").GetString().Should().Be("Completed");
        using var confirm = await ConfirmAsync(WorkTaskFixture.AssignerRole, packageId, taskId);
        confirm.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }
}
