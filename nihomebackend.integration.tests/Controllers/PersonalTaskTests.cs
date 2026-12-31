using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Models;

namespace NihomeBackend.IntegrationTests.Controllers;

/// <summary>A task a person adds for themselves, from first create to a closed package (009-reports-kpi FR-032).</summary>
public sealed class PersonalTaskTests(NihomeWebApplicationFactory factory) : IntegrationTestBase(factory)
{
    private static string Day(int offset) => DateTime.UtcNow.Date.AddDays(offset).ToString("yyyy-MM-dd",
        System.Globalization.CultureInfo.InvariantCulture);

    private static object Body(string name, string? rowVersion = null) => new
    {
        name,
        plannedStart = Day(0),
        plannedEnd = Day(3),
        priority = "High",
        note = "Đối chiếu với bản vẽ kết cấu trước khi gửi",
        rowVersion,
    };

    [Fact]
    public async Task Owner_CreatesEditsAndCancels_NoOneElseCanEdit()
    {
        var architect = await WithDbAsync(db => PendingApprovalFixture.UserIdAsync(db, "ARCHITECT"));
        await LoginAsync("ARCHITECT");

        var created = await CreateAsync("Tự kiểm bản vẽ mặt bằng tầng 2");
        var taskId = created.GetProperty("id").GetInt32();
        var packageId = created.GetProperty("workPackageId").GetInt32();

        var (assignee, code, status) = await WithDbAsync(async db =>
        {
            var task = await db.DepartmentWorkTasks.Include(item => item.WorkPackage).SingleAsync(item => item.Id == taskId);
            return (task.AssigneeUserId, task.WorkPackage.Code, task.WorkPackage.Status);
        });
        assignee.Should().Be(architect);
        code.Should().StartWith($"PERSONAL-{architect}-");
        status.Should().Be(WorkPackageStatus.Active);
        var mine = await ItemAsync(taskId);
        mine.GetProperty("isPersonal").GetBoolean().Should().BeTrue();
        mine.GetProperty("relation").GetString().Should().Be("Assigned");
        mine.GetProperty("note").GetString().Should().Contain("kết cấu");

        using var edited = await SendAsync(HttpMethod.Put, $"/api/my-work/tasks/{taskId}",
            Body("Tự kiểm bản vẽ tầng 2 và tầng 3", created.GetProperty("rowVersion").GetString()));
        edited.StatusCode.Should().Be(HttpStatusCode.OK, await edited.Content.ReadAsStringAsync());
        var rowVersion = (await ReadJsonAsync(edited)).GetProperty("rowVersion").GetString();

        await LoginAsync("SITE_QS");
        using (var other = await SendAsync(HttpMethod.Put, $"/api/my-work/tasks/{taskId}", Body("Sửa hộ", rowVersion)))
            other.StatusCode.Should().Be(HttpStatusCode.NotFound);

        await LoginAsync("ARCHITECT");
        using var cancelled = await SendAsync(HttpMethod.Put, $"/api/work-packages/{packageId}/tasks/{taskId}/progress",
            new { status = "Cancelled", progressPercent = 0, rowVersion });
        cancelled.StatusCode.Should().Be(HttpStatusCode.OK, await cancelled.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task SecondTask_JoinsTheSamePackage_ARepeatedSubmitAddsNothing_AndAClosedPackageIsReplaced()
    {
        await LoginAsync("MEP_ENGINEER");
        var first = await CreateAsync("Rà soát sơ đồ cấp thoát nước");
        var packageId = first.GetProperty("workPackageId").GetInt32();
        (await CreateAsync("Soạn biên bản họp phối hợp")).GetProperty("workPackageId").GetInt32().Should().Be(packageId);

        var key = Guid.NewGuid().ToString("N");
        var taskIds = new List<int>();
        for (var send = 0; send < 2; send++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "/api/my-work/tasks")
            {
                Content = JsonContent.Create(Body("Gửi hai lần")),
            };
            request.Headers.Add("Idempotency-Key", key);
            using var response = await Client.SendAsync(request);
            response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
            taskIds.Add((await ReadJsonAsync(response)).GetProperty("id").GetInt32());
        }
        taskIds.Distinct().Should().ContainSingle();

        await WithDbAsync(async db =>
        {
            var package = await db.DepartmentWorkPackages.SingleAsync(item => item.Id == packageId);
            package.Status = WorkPackageStatus.Completed;
            await db.SaveChangesAsync();
        });
        (await CreateAsync("Việc sau khi nhóm cũ đã đóng")).GetProperty("workPackageId").GetInt32()
            .Should().NotBe(packageId);
    }

    [Fact]
    public async Task NameOfOneLetterAndSpaces_IsRefused()
    {
        await LoginAsync("ARCHITECT");

        using var response = await SendAsync(HttpMethod.Post, "/api/my-work/tasks", Body("a    "));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest, await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task EditOverAChangedTask_IsRefused()
    {
        await LoginAsync("ARCHITECT");
        var taskId = (await CreateAsync("Kiểm tra bản vẽ cửa tầng 1")).GetProperty("id").GetInt32();

        using var stale = await SendAsync(HttpMethod.Put, $"/api/my-work/tasks/{taskId}",
            Body("Sửa từ màn hình cũ", Convert.ToBase64String(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 })));

        stale.StatusCode.Should().Be(HttpStatusCode.Conflict, await stale.Content.ReadAsStringAsync());
        (await ReadJsonAsync(stale)).GetProperty("code").GetString().Should().Be("crm_concurrency_conflict");
    }

    [Theory]
    [InlineData("Completed")]
    [InlineData("Cancelled")]
    public async Task Package_WithOpenTasks_CannotBeClosed(string target)
    {
        await LoginAsync("STRUCT_ENGINEER");
        var packageId = (await CreateAsync("Kiểm tra bản tính móng")).GetProperty("workPackageId").GetInt32();
        var rowVersion = await WithDbAsync(async db => Convert.ToBase64String(
            (await db.DepartmentWorkPackages.AsNoTracking().SingleAsync(item => item.Id == packageId)).RowVersion));

        await SignInAsAdminAsync();
        using var response = await SendAsync(HttpMethod.Put, $"/api/work-packages/{packageId}",
            new { name = "Việc cá nhân", status = target, rowVersion });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest, await response.Content.ReadAsStringAsync());
        (await ReadJsonAsync(response)).GetProperty("message").GetString().Should().Contain("việc chưa xong");
    }

    [Fact]
    public async Task HumanResources_PlansItsOwnWork()
    {
        await LoginAsync("HR");

        (await CreateAsync("Chuẩn bị hồ sơ nhân sự")).GetProperty("code").GetString().Should().StartWith("CN-");
    }

    [Fact]
    public async Task Board_WithoutTheProgressPermission_CannotAddATask()
    {
        await LoginAsync("BGD");

        using var response = await SendAsync(HttpMethod.Post, "/api/my-work/tasks", Body("Chuẩn bị báo cáo giao ban"));

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    private async Task<JsonElement> CreateAsync(string name)
    {
        using var response = await SendAsync(HttpMethod.Post, "/api/my-work/tasks", Body(name));
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return await ReadJsonAsync(response);
    }

    private async Task<JsonElement> ItemAsync(int taskId) =>
        (await ReadJsonAsync(await Client.GetAsync("/api/my-work"))).GetProperty("items").EnumerateArray()
        .Single(item => item.GetProperty("source").GetString() == "WorkTask" && item.GetProperty("id").GetInt32() == taskId);

    private async Task LoginAsync(string role)
    {
        Client.DefaultRequestHeaders.Authorization = null;
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, role));
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, object body)
    {
        using var request = new HttpRequestMessage(method, path) { Content = JsonContent.Create(body) };
        request.Headers.TryAddWithoutValidation("Idempotency-Key", Guid.NewGuid().ToString("N"));
        return await Client.SendAsync(request);
    }
}
