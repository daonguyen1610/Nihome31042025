using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Services;

namespace NihomeBackend.IntegrationTests.Controllers;

/// <summary>
/// Phiếu nhân sự nội bộ (PH-14): each step runs as the person who does it, through the real endpoints.
/// Every test files as a new colleague of a seeded actor, so overlap rules never cross tests.
/// </summary>
public sealed class HrRequestsControllerTests : IntegrationTestBase
{
    public HrRequestsControllerTests(NihomeWebApplicationFactory factory) : base(factory) =>
        WithDb(db =>
        {
            // The test host skips the startup seed, so the three HR approval flows are added here.
            WorkflowConfigSeeder.Seed(db);
            return true;
        });

    private const string Hr = "HR";
    private const string Board = "BGD";
    private const string Staff = "SALE";

    private Task<StandInUser> NewColleagueAsync(string role) =>
        WithDbAsync(db => PendingApprovalFixture.StandInAsync(db, role));

    private Task<int> IdOfAsync(string role) => WithDbAsync(db => PendingApprovalFixture.UserIdAsync(db, role));

    private Task<DateOnly> TodayAsync() => WithDbAsync(db => DisplaySettings.TodayAsync(db, CancellationToken.None));

    private Task AsAsync(StandInUser user) => AuthTestHelper.AuthenticateAsync(Client,
        c => AuthTestHelper.LoginAsync(c, user.Phone, TestDataSeeder.DefaultPassword));

    private Task AsAsync(string role) => AuthTestHelper.AuthenticateAsync(Client, c => AuthTestHelper.LoginAsRoleAsync(c, role));

    private async Task<(HttpStatusCode Status, JsonElement Body)> SendAsync(HttpMethod method, string url, object? body = null)
    {
        using var request = new HttpRequestMessage(method, url);
        if (body is not null) request.Content = JsonContent.Create(body);
        using var response = await Client.SendAsync(request);
        var text = await response.Content.ReadAsStringAsync();
        return (response.StatusCode, text.Length == 0 ? default : JsonDocument.Parse(text).RootElement.Clone());
    }

    private async Task<JsonElement> OkAsync(HttpMethod method, string url, object? body = null)
    {
        var (status, result) = await SendAsync(method, url, body);
        status.Should().Be(HttpStatusCode.OK, result.ValueKind == JsonValueKind.Undefined ? url : result.GetRawText());
        return result;
    }

    private async Task<JsonElement> RefusedAsync(HttpStatusCode expected, string code, HttpMethod method, string url, object? body = null)
    {
        var (status, result) = await SendAsync(method, url, body);
        status.Should().Be(expected, result.ValueKind == JsonValueKind.Undefined ? url : result.GetRawText());
        result.GetProperty("code").GetString().Should().Be(code);
        return result;
    }

    private static int Id(JsonElement request) => request.GetProperty("id").GetInt32();

    private static string Version(JsonElement request) => request.GetProperty("rowVersion").GetString()!;

    private static string Status(JsonElement request) => request.GetProperty("status").GetString()!;

    private async Task<JsonElement> DecideAsync(string role, int id, string action = "Approve", string? note = null,
        int? handoverUserId = null)
    {
        await AsAsync(role);
        var current = await OkAsync(HttpMethod.Get, $"/api/hr-requests/{id}");
        return await OkAsync(HttpMethod.Post, $"/api/hr-requests/{id}/decision",
            new { action, note, handoverUserId, rowVersion = Version(current) });
    }

    private async Task<object> LeaveAsync(int firstDayOffset, params string[] approvers)
    {
        var today = await TodayAsync();
        var picks = new List<int>();
        foreach (var role in approvers) picks.Add(await IdOfAsync(role));
        return new
        {
            type = "Leave",
            reason = "Việc gia đình",
            leaveFrom = today.AddDays(firstDayOffset),
            leaveTo = today.AddDays(firstDayOffset + 6),
            handoverUserId = await IdOfAsync("ARCHITECT"),
            approverUserIds = picks,
        };
    }

    private async Task<List<int>> CandidatesAsync(string type, int step)
    {
        var chain = await OkAsync(HttpMethod.Get, $"/api/hr-requests/approval-chain?type={type}");
        return chain[step].GetProperty("candidates").EnumerateArray().Select(Id).ToList();
    }

    [Fact]
    public async Task Leave_IsCheckedByHr_ThenApprovedByAHead_AndHiddenFromOthers_AndCannotOverlap()
    {
        var requester = await NewColleagueAsync(Staff);
        await AsAsync(requester);
        (await CandidatesAsync("Leave", 0)).Should().Contain(await IdOfAsync(Hr));
        (await CandidatesAsync("Leave", 1)).Should().Contain([await IdOfAsync("DEPT_HEAD:CRM"), await IdOfAsync(Board)]);

        var body = await LeaveAsync(20, Hr, "DEPT_HEAD:CRM");
        var created = await OkAsync(HttpMethod.Post, "/api/hr-requests", body);
        Status(created).Should().Be("Pending");
        await RefusedAsync(HttpStatusCode.Conflict, "HR_LEAVE_OVERLAP", HttpMethod.Post, "/api/hr-requests", body);

        await AsAsync("ARCHITECT");
        (await SendAsync(HttpMethod.Get, $"/api/hr-requests/{Id(created)}")).Status.Should().Be(HttpStatusCode.NotFound);

        // The second approver cannot act before HR checked.
        await AsAsync("DEPT_HEAD:CRM");
        (await SendAsync(HttpMethod.Post, $"/api/hr-requests/{Id(created)}/decision",
            new { action = "Approve", rowVersion = Version(created) })).Status.Should().Be(HttpStatusCode.NotFound);

        Status(await DecideAsync(Hr, Id(created))).Should().Be("Pending");
        Status(await DecideAsync("DEPT_HEAD:CRM", Id(created))).Should().Be("Approved");
    }

    [Fact]
    public async Task Leave_ReturnNeedsAReason_ThenIsResubmitted_AndWithdrawn()
    {
        var requester = await NewColleagueAsync(Staff);
        await AsAsync(requester);
        var body = await LeaveAsync(40, Hr, Board);
        var created = await OkAsync(HttpMethod.Post, "/api/hr-requests", body);

        await AsAsync(Hr);
        await RefusedAsync(HttpStatusCode.BadRequest, "HR_NOTE_REQUIRED", HttpMethod.Post,
            $"/api/hr-requests/{Id(created)}/decision", new { action = "Return", rowVersion = Version(created) });
        Status(await DecideAsync(Hr, Id(created), "Return", "Bổ sung người thay")).Should().Be("Returned");

        await AsAsync(requester);
        var returned = await OkAsync(HttpMethod.Get, $"/api/hr-requests/{Id(created)}");
        returned.GetProperty("actions").GetProperty("canResubmit").GetBoolean().Should().BeTrue();
        var resubmit = JsonSerializer.SerializeToNode(body)!.AsObject();
        resubmit["rowVersion"] = Version(returned);
        var sent = await OkAsync(HttpMethod.Put, $"/api/hr-requests/{Id(created)}", resubmit);
        Status(sent).Should().Be("Pending");

        var withdrawn = await OkAsync(HttpMethod.Post, $"/api/hr-requests/{Id(created)}/withdraw",
            new { rowVersion = Version(sent) });
        Status(withdrawn).Should().Be("Withdrawn");
        await AsAsync(Hr);
        (await SendAsync(HttpMethod.Post, $"/api/hr-requests/{Id(created)}/decision",
            new { action = "Approve", rowVersion = Version(withdrawn) })).Status.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Leave_OfADepartmentHead_IsNotApprovedByAnotherHead()
    {
        var head = await NewColleagueAsync("DEPT_HEAD:CRM");
        await AsAsync(head);

        var lastStep = await CandidatesAsync("Leave", 1);

        lastStep.Should().Contain(await IdOfAsync(Board));
        lastStep.Should().NotContain([await IdOfAsync("DEPT_HEAD:CRM"), await IdOfAsync("DEPT_HEAD:DESIGN")]);
    }

    [Fact]
    public async Task Leave_OfAnApprover_NeedsADelegationForTheDaysAway()
    {
        var head = await NewColleagueAsync("DEPT_HEAD:CRM");
        await AsAsync(head);
        var body = await LeaveAsync(60, Hr, Board);

        await RefusedAsync(HttpStatusCode.Conflict, "HR_LEAVE_DELEGATION_REQUIRED", HttpMethod.Post, "/api/hr-requests", body);

        var today = await TodayAsync();
        var delegateId = await IdOfAsync("DEPT_HEAD:CRM");
        await WithDbAsync(async db =>
        {
            db.ApprovalDelegations.Add(new ApprovalDelegation
            {
                DelegatorUserId = head.Id,
                DelegateUserId = delegateId,
                StartDate = today.AddDays(60),
                EndDate = today.AddDays(66),
                Reason = "Nghỉ phép",
                CreatedByUserId = head.Id,
            });
            await db.SaveChangesAsync();
        });
        Status(await OkAsync(HttpMethod.Post, "/api/hr-requests", body)).Should().Be("Pending");
    }

    [Fact]
    public async Task Recruitment_IsFiledByAHead_CheckedByHr_ApprovedByTheBoard()
    {
        var today = await TodayAsync();
        object Body(int hr, int board) => new
        {
            type = "Recruitment",
            reason = "Dự án mới khởi công",
            position = "Kỹ sư giám sát",
            quantity = 2,
            recruitReason = "Reserve",
            workingTime = "FullTime",
            neededBy = today.AddDays(45),
            requirements = "Tối thiểu 3 năm giám sát công trình dân dụng",
            approverUserIds = new[] { hr, board },
        };
        var picks = Body(await IdOfAsync(Hr), await IdOfAsync(Board));

        await AsAsync(Staff);
        await RefusedAsync(HttpStatusCode.Forbidden, "HR_CREATE_FORBIDDEN", HttpMethod.Post, "/api/hr-requests", picks);

        await AsAsync("DEPT_HEAD:CRM");
        var created = await OkAsync(HttpMethod.Post, "/api/hr-requests", picks);

        Status(await DecideAsync(Hr, Id(created))).Should().Be("Pending");
        Status(await DecideAsync(Board, Id(created))).Should().Be("Approved");
        // Website recruitment stays separate.
        (await WithDbAsync(db => db.JobPositions.AnyAsync(x => x.Title == "Kỹ sư giám sát"))).Should().BeFalse();
    }

    [Fact]
    public async Task Resignation_HandsOverWork_RecordsTheDecision_ThenLocksTheAccount()
    {
        var leaver = await NewColleagueAsync("ARCHITECT");
        var receiver = await IdOfAsync("DEPT_HEAD:DESIGN");
        var taskId = await WithDbAsync(async db =>
        {
            var (_, id) = await WorkTaskFixture.AddAsync(db, 0, 5);
            var task = await db.DepartmentWorkTasks.SingleAsync(x => x.Id == id);
            task.AssigneeUserId = leaver.Id;
            await db.SaveChangesAsync();
            return id;
        });
        var today = await TodayAsync();
        await AsAsync(leaver);
        var created = await OkAsync(HttpMethod.Post, "/api/hr-requests", new
        {
            type = "Resignation",
            reason = "Chuyển chỗ ở",
            lastWorkingDate = today.AddDays(10),
            approverUserIds = new[] { await IdOfAsync(Hr), await IdOfAsync(Board) },
        });
        var id = Id(created);

        await AsAsync(Hr);
        await RefusedAsync(HttpStatusCode.BadRequest, "HR_RECEIVER_REQUIRED", HttpMethod.Post, $"/api/hr-requests/{id}/decision",
            new { action = "Approve", rowVersion = Version(created) });
        await DecideAsync(Hr, id, handoverUserId: receiver);
        Status(await DecideAsync(Board, id)).Should().Be("Approved");

        await AsAsync(Hr);
        var approved = await OkAsync(HttpMethod.Get, $"/api/hr-requests/{id}");
        approved.GetProperty("openWork").EnumerateArray().Should().NotBeEmpty();
        await RefusedAsync(HttpStatusCode.Conflict, "HR_OPEN_WORK_REMAINING", HttpMethod.Post,
            $"/api/hr-requests/{id}/resignation-decision",
            new { decisionNumber = "01/QĐ-NICON", decisionDate = today, rowVersion = Version(approved) });

        // The last working day has passed.
        await WithDbAsync(async db =>
        {
            (await db.HrRequests.SingleAsync(x => x.Id == id)).LastWorkingDate = today.AddDays(-1);
            await db.SaveChangesAsync();
        });
        using (var scope = Factory.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<IHrRequestService>().ProcessDueResignationsAsync();

        (await WithDbAsync(db => db.DepartmentWorkTasks.Where(x => x.Id == taskId).Select(x => x.AssigneeUserId).SingleAsync()))
            .Should().Be(receiver);
        (await WithDbAsync(db => db.Users.Where(x => x.Id == leaver.Id).Select(x => x.IsActive).SingleAsync()))
            .Should().BeFalse();

        await AsAsync(Hr);
        var locked = await OkAsync(HttpMethod.Get, $"/api/hr-requests/{id}");
        var decided = await OkAsync(HttpMethod.Post, $"/api/hr-requests/{id}/resignation-decision",
            new { decisionNumber = "01/QĐ-NICON", decisionDate = today, rowVersion = Version(locked) });
        (await SendAsync(HttpMethod.Post, $"/api/hr-requests/{id}/drive-access-removed", new { rowVersion = Version(decided) }))
            .Status.Should().Be(HttpStatusCode.Forbidden, "only the system administrator confirms Drive access");

        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsAdminAsync);
        var confirmed = await OkAsync(HttpMethod.Post, $"/api/hr-requests/{id}/drive-access-removed",
            new { rowVersion = Version(decided) });
        confirmed.GetProperty("driveRemovedAt").ValueKind.Should().Be(JsonValueKind.String);
    }

    [Fact]
    public async Task Leave_CannotBeDecidedThroughADelegationByThePersonPickedForAnotherStep()
    {
        var requester = await NewColleagueAsync(Staff);
        await AsAsync(requester);
        var created = await OkAsync(HttpMethod.Post, "/api/hr-requests", await LeaveAsync(80, Hr, Board));
        var today = await TodayAsync();
        var hr = await IdOfAsync(Hr);
        var board = await IdOfAsync(Board);
        var delegationId = await WithDbAsync(async db =>
        {
            var delegation = new ApprovalDelegation
            {
                DelegatorUserId = hr,
                DelegateUserId = board,
                StartDate = today,
                EndDate = today,
                Reason = "Nghỉ phép",
                CreatedByUserId = hr,
            };
            db.ApprovalDelegations.Add(delegation);
            await db.SaveChangesAsync();
            return delegation.Id;
        });

        await AsAsync(Board);
        (await SendAsync(HttpMethod.Post, $"/api/hr-requests/{Id(created)}/decision",
            new { action = "Approve", rowVersion = Version(created) })).Status.Should().NotBe(HttpStatusCode.OK);

        await WithDbAsync(async db =>
        {
            (await db.ApprovalDelegations.SingleAsync(x => x.Id == delegationId)).RevokedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
        });
    }

    [Fact]
    public async Task Resignation_ChangesReceiver_IsNeverBlockedFromAManualLock_AndCanBeCancelled()
    {
        var leaver = await NewColleagueAsync(Staff);
        var today = await TodayAsync();
        await AsAsync(leaver);
        var created = await OkAsync(HttpMethod.Post, "/api/hr-requests", new
        {
            type = "Resignation",
            reason = "Chuyển chỗ ở",
            lastWorkingDate = today.AddDays(30),
            approverUserIds = new[] { await IdOfAsync(Hr), await IdOfAsync(Board) },
        });
        var id = Id(created);
        await DecideAsync(Hr, id, handoverUserId: await IdOfAsync("DEPT_HEAD:CRM"));
        await DecideAsync(Board, id);

        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsSuperAdminAsync);
        (await SendAsync(HttpMethod.Patch, $"/api/users/{leaver.Id}/toggle-active")).Status.Should().Be(HttpStatusCode.OK);

        await AsAsync(Hr);
        var approved = await OkAsync(HttpMethod.Get, $"/api/hr-requests/{id}");
        var changed = await OkAsync(HttpMethod.Put, $"/api/hr-requests/{id}/receiver",
            new { handoverUserId = await IdOfAsync("DEPT_HEAD:DESIGN"), rowVersion = Version(approved) });
        var cancelled = await OkAsync(HttpMethod.Post, $"/api/hr-requests/{id}/cancel",
            new { note = "Người lao động rút đơn", rowVersion = Version(changed) });
        Status(cancelled).Should().Be("Withdrawn");
    }
}
