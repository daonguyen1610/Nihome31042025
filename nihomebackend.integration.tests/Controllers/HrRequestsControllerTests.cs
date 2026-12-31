using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NihomeBackend.Constants;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Services;

namespace NihomeBackend.IntegrationTests.Controllers;

/// <summary>
/// Phiếu nhân sự nội bộ (PH-14): each step runs as the person who does it, through the real endpoints.
/// Tests sharing a seeded actor use separate date ranges.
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
    public async Task List_SearchAndStatusCountsUseTheSameVisibleTypeScope()
    {
        var requester = await NewColleagueAsync(Staff);
        var other = await NewColleagueAsync(Staff);
        var term = PendingApprovalFixture.Unique("HR-LIST");
        var name = $"Người lập {term}";
        var (own, assigned, hidden) = await WithDbAsync(async db =>
        {
            var users = await db.Users.Where(x => x.Id == requester.Id || x.Id == other.Id).ToListAsync();
            foreach (var user in users) user.FullName = name;

            var own = new HrRequest
            {
                Code = $"{term}-1",
                Type = HrRequestType.Leave,
                Status = HrRequestStatus.Approved,
                RequesterUserId = requester.Id,
            };
            var assigned = new HrRequest
            {
                Code = $"{term}-2",
                Type = HrRequestType.Leave,
                Status = HrRequestStatus.Pending,
                RequesterUserId = other.Id,
                CurrentApproverUserId = requester.Id,
            };
            var hidden = new HrRequest
            {
                Code = $"{term}-3",
                Type = HrRequestType.Leave,
                Status = HrRequestStatus.Rejected,
                RequesterUserId = other.Id,
            };
            db.HrRequests.AddRange(own, assigned, hidden, new HrRequest
            {
                Code = $"{term}-4",
                Type = HrRequestType.Resignation,
                Status = HrRequestStatus.Withdrawn,
                RequesterUserId = requester.Id,
            });
            await db.SaveChangesAsync();
            return (own, assigned, hidden);
        });

        await AsAsync(requester);
        var url = "/api/hr-requests?type=Leave";
        var byName = await OkAsync(HttpMethod.Get, $"{url}&status=Pending&search={Uri.EscapeDataString($" {name} ")}");
        byName.GetProperty("items").EnumerateArray().Select(Id).Should().Equal(assigned.Id);
        byName.GetProperty("total").GetInt32().Should().Be(1);
        var counts = byName.GetProperty("statusCounts");
        counts.EnumerateObject().Select(x => x.Name).Should().BeEquivalentTo("Pending", "Approved");
        counts.GetProperty("Pending").GetInt32().Should().Be(1);
        counts.GetProperty("Approved").GetInt32().Should().Be(1);

        var byCode = await OkAsync(HttpMethod.Get, $"{url}&search={own.Code}");
        byCode.GetProperty("items").EnumerateArray().Select(Id).Should().Equal(own.Id);
        byCode.GetProperty("statusCounts").EnumerateObject().Select(x => x.Name).Should().Equal("Approved");

        var outsideScope = await OkAsync(HttpMethod.Get, $"{url}&search={hidden.Code}");
        outsideScope.GetProperty("items").GetArrayLength().Should().Be(0);
        outsideScope.GetProperty("total").GetInt32().Should().Be(0);
        outsideScope.GetProperty("statusCounts").EnumerateObject().Should().BeEmpty();
    }

    [Fact]
    public async Task List_BoundsSkipAndTakeAndUsesIdToBreakTimestampTies()
    {
        var requester = await NewColleagueAsync(Staff);
        var prefix = PendingApprovalFixture.Unique("HR-PAGE");
        var ids = await WithDbAsync(async db =>
        {
            var submittedAt = DateTime.UtcNow;
            var requests = Enumerable.Range(1, 105).Select(number => new HrRequest
            {
                Code = $"{prefix}-{number:000}",
                Type = HrRequestType.Leave,
                Status = HrRequestStatus.Pending,
                RequesterUserId = requester.Id,
                SubmittedAt = submittedAt,
            }).ToList();
            db.HrRequests.AddRange(requests);
            await db.SaveChangesAsync();
            return requests.Select(x => x.Id).OrderDescending().ToArray();
        });

        await AsAsync(requester);
        var url = $"/api/hr-requests?search={prefix}";
        var capped = await OkAsync(HttpMethod.Get, $"{url}&skip=-10&take=2147483647");
        capped.GetProperty("total").GetInt32().Should().Be(105);
        capped.GetProperty("statusCounts").GetProperty("Pending").GetInt32().Should().Be(105);
        capped.GetProperty("items").EnumerateArray().Select(Id).Should().Equal(ids.Take(100));

        var second = await OkAsync(HttpMethod.Get, $"{url}&skip=100&take=100");
        second.GetProperty("items").EnumerateArray().Select(Id).Should().Equal(ids.Skip(100));

        var defaultPage = await OkAsync(HttpMethod.Get, $"{url}&take=0");
        defaultPage.GetProperty("items").EnumerateArray().Select(Id).Should().Equal(ids.Take(20));

        var beyondEnd = await OkAsync(HttpMethod.Get, $"{url}&skip=2147483647");
        beyondEnd.GetProperty("items").GetArrayLength().Should().Be(0);
        beyondEnd.GetProperty("total").GetInt32().Should().Be(105);
    }

    [Fact]
    public async Task Calendar_ReturnsLocalizedHolidays_AndOnlyLeaveTheActorCanOpen()
    {
        var today = await TodayAsync();
        var start = today.AddDays(330);
        if (start.Year < 2028) start = new DateOnly(2028, 7, 3);
        while (start.DayOfWeek != DayOfWeek.Monday) start = start.AddDays(1);
        var offset = start.DayNumber - today.DayNumber;
        var holiday = start.AddDays(2);
        var inactive = start.AddDays(3);
        var saturday = start.AddDays(5);
        var sunday = start.AddDays(6);
        var end = start.AddDays(10);
        const string labelKey = "test.hr.calendar.holiday";
        await WithDbAsync(async db =>
        {
            db.MasterDataOptions.AddRange(
                new MasterDataOption
                {
                    Category = MasterDataOption.VietnamHolidayCategory,
                    Code = $"{holiday:yyyy-MM-dd}",
                    Name = "Ngày lễ thử nghiệm",
                    LabelKey = labelKey,
                },
                new MasterDataOption
                {
                    Category = MasterDataOption.VietnamHolidayCategory,
                    Code = $"{inactive:yyyy-MM-dd}",
                    Name = "Ngày lễ đã tắt",
                    IsActive = false,
                });
            db.Translations.Add(new Translation
            {
                Key = labelKey,
                LanguageCode = "en",
                Value = "Test holiday",
            });
            await db.SaveChangesAsync();
        });

        await AsAsync(Staff);
        var approved = await OkAsync(HttpMethod.Post, "/api/hr-requests", await LeaveAsync(offset, Hr, Board));
        var pending = await OkAsync(HttpMethod.Post, "/api/hr-requests", await LeaveAsync(offset + 8, Hr, Board));
        await DecideAsync(Hr, Id(approved));
        Status(await DecideAsync(Board, Id(approved))).Should().Be("Approved");

        var url = $"/api/hr-requests/calendar?from={holiday:yyyy-MM-dd}&to={end:yyyy-MM-dd}&lang=en";
        await AsAsync(Staff);
        var calendar = await OkAsync(HttpMethod.Get, url);
        var leaves = calendar.GetProperty("leaves").EnumerateArray().ToArray();
        leaves.Select(Id).Should().Equal(Id(approved), Id(pending));
        leaves.Select(Status).Should().Equal("Approved", "Pending");
        leaves.Should().OnlyContain(leave => leave.GetProperty("mine").GetBoolean());
        leaves[0].GetProperty("from").GetString().Should().Be($"{start:yyyy-MM-dd}");
        leaves[0].GetProperty("code").GetString().Should().Be(approved.GetProperty("code").GetString());
        leaves[0].GetProperty("requesterName").GetString().Should().Be(approved.GetProperty("requesterName").GetString());

        var holidays = calendar.GetProperty("holidays").EnumerateArray().ToArray();
        holidays.Should().ContainSingle();
        holidays[0].GetProperty("date").GetString().Should().Be($"{holiday:yyyy-MM-dd}");
        holidays[0].GetProperty("name").GetString().Should().Be("Test holiday");
        var workingDays = calendar.GetProperty("workingDays").EnumerateArray().Select(day => day.GetString()).ToArray();
        workingDays.Should().Contain([$"{inactive:yyyy-MM-dd}", $"{saturday:yyyy-MM-dd}"]);
        workingDays.Should().NotContain([$"{holiday:yyyy-MM-dd}", $"{sunday:yyyy-MM-dd}"]);

        await AsAsync(Hr);
        var hrCalendar = await OkAsync(HttpMethod.Get, url);
        var hrLeaves = hrCalendar.GetProperty("leaves").EnumerateArray().ToArray();
        hrLeaves.Select(Id).Should().Equal(Id(approved), Id(pending));
        hrLeaves.Should().OnlyContain(leave => !leave.GetProperty("mine").GetBoolean());

        await AsAsync("ARCHITECT");
        (await SendAsync(HttpMethod.Get, $"/api/hr-requests/{Id(approved)}")).Status.Should().Be(HttpStatusCode.NotFound);
        (await SendAsync(HttpMethod.Get, $"/api/hr-requests/{Id(pending)}")).Status.Should().Be(HttpStatusCode.NotFound);
        var peerCalendar = await OkAsync(HttpMethod.Get, url);
        peerCalendar.GetProperty("leaves").GetArrayLength().Should().Be(0);
        peerCalendar.GetProperty("holidays")[0].GetProperty("name").GetString().Should().Be("Test holiday");
    }

    [Theory]
    [InlineData("from=2026-01-01&to=2026-03-04")]
    [InlineData("from=2026-02-30&to=2026-03-01")]
    [InlineData("from=2026-03-01&to=2026-02-28")]
    [InlineData("from=2026-03-01")]
    public async Task Calendar_InvalidRangeReturnsStableError(string query)
    {
        await AsAsync(Staff);
        await RefusedAsync(HttpStatusCode.BadRequest, "HR_CALENDAR_RANGE", HttpMethod.Get,
            $"/api/hr-requests/calendar?{query}");
    }

    [Fact]
    public async Task Calendar_AcceptsAnInclusive62DayRange()
    {
        await AsAsync(Staff);
        await OkAsync(HttpMethod.Get, "/api/hr-requests/calendar?from=2026-01-01&to=2026-03-03");
    }

    [Fact]
    public async Task ApprovedLeave_HrCanReturnAndCancel_AndTheEmployeeCanCorrectAndResend()
    {
        await AsAsync(Staff);
        var original = await LeaveAsync(120, Hr, Board);
        var created = await OkAsync(HttpMethod.Post, "/api/hr-requests", original);
        var id = Id(created);
        var url = $"/api/hr-requests/{id}";
        await DecideAsync(Hr, id);
        var approved = await DecideAsync(Board, id);

        approved.GetProperty("actions").GetProperty("canCorrectApprovedLeave").GetBoolean().Should().BeFalse();
        foreach (var action in new[] { "cancel", "return" })
            (await SendAsync(HttpMethod.Post, $"{url}/{action}-approved-leave",
                new { note = "Sai ngày", rowVersion = Version(approved) })).Status.Should().Be(HttpStatusCode.Forbidden);

        await AsAsync(Hr);
        var manageable = await OkAsync(HttpMethod.Get, url);
        manageable.GetProperty("actions").GetProperty("canCorrectApprovedLeave").GetBoolean().Should().BeTrue();
        await RefusedAsync(HttpStatusCode.BadRequest, "HR_NOTE_REQUIRED", HttpMethod.Post,
            $"{url}/return-approved-leave", new { note = " ", rowVersion = Version(approved) });
        await RefusedAsync(HttpStatusCode.BadRequest, "HR_ROW_VERSION", HttpMethod.Post,
            $"{url}/cancel-approved-leave", new { note = "Sai ngày" });
        await RefusedAsync(HttpStatusCode.Conflict, "HR_CONFLICT", HttpMethod.Post,
            $"{url}/cancel-approved-leave", new { note = "Sai ngày", rowVersion = Version(created) });

        var returned = await OkAsync(HttpMethod.Post, $"{url}/return-approved-leave",
            new { note = "Sửa ngày nghỉ", rowVersion = Version(approved) });
        Status(returned).Should().Be("Returned");
        returned.GetProperty("events").EnumerateArray().Select(e => e.GetProperty("action").GetString())
            .Should().Equal("submit", "approve", "approve", "leave-return");

        await AsAsync(Staff);
        var employeeView = await OkAsync(HttpMethod.Get, url);
        employeeView.GetProperty("actions").GetProperty("canResubmit").GetBoolean().Should().BeTrue();
        var corrected = await LeaveAsync(128, Hr, Board);
        var resubmit = JsonSerializer.SerializeToNode(corrected)!.AsObject();
        resubmit["rowVersion"] = Version(employeeView);
        Status(await OkAsync(HttpMethod.Put, url, resubmit)).Should().Be("Pending");
        await DecideAsync(Hr, id);
        var approvedAgain = await DecideAsync(Board, id);

        await AsAsync(Hr);
        var cancelled = await OkAsync(HttpMethod.Post, $"{url}/cancel-approved-leave",
            new { note = "Không còn nghỉ", rowVersion = Version(approvedAgain) });
        Status(cancelled).Should().Be("Withdrawn");
        var cancellation = cancelled.GetProperty("events").EnumerateArray().Last();
        cancellation.GetProperty("action").GetString().Should().Be("leave-cancel");
        cancellation.GetProperty("note").GetString().Should().Be("Không còn nghỉ");
        await RefusedAsync(HttpStatusCode.Conflict, "HR_NOT_APPROVED_LEAVE", HttpMethod.Post,
            $"{url}/cancel-approved-leave", new { note = "Gửi lại", rowVersion = Version(approvedAgain) });

        await AsAsync(Staff);
        var notices = await OkAsync(HttpMethod.Get, "/api/notifications?take=100");
        notices.EnumerateArray()
            .Where(n => n.TryGetProperty("linkUrl", out var link) && link.GetString() == $"/admin/hr-requests?id={id}")
            .Select(n => n.GetProperty("title").GetString())
            .Where(title => title?.StartsWith("hrRequests.notification.", StringComparison.Ordinal) == true)
            .Should().BeEquivalentTo(new[] { "hrRequests.notification.leaveReturned", "hrRequests.notification.leaveCancelled" });
        Status(await OkAsync(HttpMethod.Post, "/api/hr-requests", corrected)).Should().Be("Pending");
    }

    [Fact]
    public async Task ApprovedLeave_EvenAnAdminCannotCorrectTheirOwnLeave()
    {
        var sunday = (await TodayAsync()).AddDays(150);
        sunday = sunday.AddDays((7 - (int)sunday.DayOfWeek) % 7);
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsAdminAsync);
        var created = await OkAsync(HttpMethod.Post, "/api/hr-requests", new
        {
            type = "Leave",
            reason = "Việc gia đình",
            leaveFrom = sunday,
            leaveTo = sunday,
            handoverUserId = await IdOfAsync("ARCHITECT"),
            approverUserIds = new[] { await IdOfAsync(Hr), await IdOfAsync(Board) },
        });
        await DecideAsync(Hr, Id(created));
        var approved = await DecideAsync(Board, Id(created));

        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsAdminAsync);
        var url = $"/api/hr-requests/{Id(created)}";
        (await OkAsync(HttpMethod.Get, url)).GetProperty("actions").GetProperty("canCorrectApprovedLeave")
            .GetBoolean().Should().BeFalse();
        foreach (var action in new[] { "cancel", "return" })
            await RefusedAsync(HttpStatusCode.Forbidden, "HR_SEPARATION_OF_DUTIES", HttpMethod.Post,
                $"{url}/{action}-approved-leave", new { note = "Sai ngày", rowVersion = Version(approved) });
    }

    [Fact]
    public async Task LeaveHoliday_AdminCalendarChangesTheCountAndFinalApproval()
    {
        const string head = "DEPT_HEAD:CRM";
        var delegateUser = await NewColleagueAsync(head);
        var day = (await TodayAsync()).AddDays(220);
        if (day.Year <= 2027) day = new DateOnly(2028, 1, 10);
        if (day.DayOfWeek == DayOfWeek.Sunday) day = day.AddDays(1);
        var code = day.ToString(MasterDataOption.HolidayDateFormat, System.Globalization.CultureInfo.InvariantCulture);
        const string name = "Ngày nghỉ thử nghiệm";
        var categoryUrl = $"/api/master-data/{MasterDataOption.VietnamHolidayCategory}";
        var body = new
        {
            type = "Leave",
            reason = "Việc gia đình",
            leaveFrom = day,
            leaveTo = day,
            handoverUserId = await IdOfAsync("ARCHITECT"),
            approverUserIds = new[] { await IdOfAsync(Hr), await IdOfAsync(Board) },
        };
        await AsAsync(head);
        await RefusedAsync(HttpStatusCode.Conflict, "HR_LEAVE_DELEGATION_REQUIRED",
            HttpMethod.Post, "/api/hr-requests", body);
        (await SendAsync(HttpMethod.Post, categoryUrl, new { code, name })).Status.Should().Be(HttpStatusCode.Forbidden);

        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsAdminAsync);
        await RefusedAsync(HttpStatusCode.BadRequest, "MASTER_DATA_HOLIDAY_DATE",
            HttpMethod.Post, categoryUrl, new { code = "2027-02-30", name });
        var (status, holiday) = await SendAsync(HttpMethod.Post, categoryUrl, new { code, name });
        status.Should().Be(HttpStatusCode.Created);
        var holidayUrl = $"/api/master-data/options/{Id(holiday)}";
        try
        {
            await RefusedAsync(HttpStatusCode.Conflict, "MASTER_DATA_HOLIDAY_DUPLICATE",
                HttpMethod.Post, categoryUrl, new { code, name });
            (await SendAsync(HttpMethod.Delete, holidayUrl)).Status.Should().Be(HttpStatusCode.Conflict);
            await AsAsync(head);
            var created = await OkAsync(HttpMethod.Post, "/api/hr-requests", body);
            created.GetProperty("leaveWorkingDays").GetInt32().Should().Be(0);

            var checkedLeave = await DecideAsync(Hr, Id(created));
            await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsAdminAsync);
            await OkAsync(HttpMethod.Put, holidayUrl, new { code, name, isActive = false });

            await AsAsync(Board);
            var requestUrl = $"/api/hr-requests/{Id(created)}";
            (await OkAsync(HttpMethod.Get, requestUrl)).GetProperty("leaveWorkingDays").GetInt32().Should().Be(1);
            await RefusedAsync(HttpStatusCode.Conflict, "HR_LEAVE_DELEGATION_REQUIRED", HttpMethod.Post,
                $"{requestUrl}/decision", new { action = "Approve", rowVersion = Version(checkedLeave) });

            await AsAsync(head);
            var delegation = await OkAsync(HttpMethod.Post, "/api/approval-delegations", new
            {
                delegateUserId = delegateUser.Id,
                startDate = day,
                endDate = day,
                sources = new[] { PendingApprovalSources.HrRequest },
                reason = "Ủy quyền khi nghỉ phép",
            });
            var approved = await DecideAsync(Board, Id(created));
            Status(approved).Should().Be("Approved");

            await AsAsync(Hr);
            Status(await OkAsync(HttpMethod.Post, $"{requestUrl}/cancel-approved-leave",
                new { note = "Không còn nghỉ", rowVersion = Version(approved) })).Should().Be("Withdrawn");

            await AsAsync(head);
            var delegations = await OkAsync(HttpMethod.Get, "/api/approval-delegations");
            var stillScheduled = delegations.GetProperty("items").EnumerateArray().Single(d => Id(d) == Id(delegation));
            Status(stillScheduled).Should().Be("Upcoming");
        }
        finally
        {
            await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsAdminAsync);
            await OkAsync(HttpMethod.Put, holidayUrl, new { code, name, isActive = false });
        }
    }

    [Fact]
    public async Task Decision_RequiresAnExplicitAction()
    {
        var requester = await NewColleagueAsync(Staff);
        await AsAsync(requester);
        var created = await OkAsync(HttpMethod.Post, "/api/hr-requests", await LeaveAsync(20, Hr, Board));
        var url = $"/api/hr-requests/{Id(created)}";

        await AsAsync(Hr);
        var (status, _) = await SendAsync(HttpMethod.Post, $"{url}/decision", new { rowVersion = Version(created) });
        status.Should().Be(HttpStatusCode.BadRequest);
        await RefusedAsync(HttpStatusCode.BadRequest, "HR_DECISION_ACTION_INVALID", HttpMethod.Post, $"{url}/decision",
            new { action = 99, rowVersion = Version(created), note = "Kiểm tra" });
        Version(await OkAsync(HttpMethod.Get, url)).Should().Be(Version(created));
    }

    [Fact]
    public async Task DelegationHistory_RequiresAccessToTheHrRequest()
    {
        var requester = await NewColleagueAsync(Staff);
        var delegateUser = await NewColleagueAsync(Hr);
        await AsAsync(requester);
        var created = await OkAsync(HttpMethod.Post, "/api/hr-requests", await LeaveAsync(20, Hr, Board));
        var id = Id(created);
        var hrId = await IdOfAsync(Hr);
        var today = await TodayAsync();
        await WithDbAsync(async db =>
        {
            db.ApprovalDelegations.Add(new ApprovalDelegation
            {
                DelegatorUserId = hrId,
                DelegateUserId = delegateUser.Id,
                StartDate = today,
                EndDate = today,
                Sources = PendingApprovalSources.HrRequest,
                Reason = "Nghỉ phép",
                CreatedByUserId = hrId,
            });
            await db.SaveChangesAsync();
        });

        await AsAsync(delegateUser);
        await OkAsync(HttpMethod.Post, $"/api/hr-requests/{id}/decision",
            new { action = "Approve", rowVersion = Version(created) });

        var history = $"/api/approval-delegations/uses?source={PendingApprovalSources.HrRequest}&recordId={id}";
        await AsAsync("ARCHITECT");
        (await SendAsync(HttpMethod.Get, $"/api/hr-requests/{id}")).Status.Should().Be(HttpStatusCode.NotFound);
        (await OkAsync(HttpMethod.Get, history)).GetArrayLength().Should().Be(0);

        await AsAsync(requester);
        (await OkAsync(HttpMethod.Get, history)).GetArrayLength().Should().Be(1);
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
    public async Task Leave_OfADepartmentHead_ExcludesAnotherHeadWithoutTheWorkPackageGrant()
    {
        var head = await NewColleagueAsync("DEPT_HEAD:CRM");
        var peer = await IdOfAsync("DEPT_HEAD:DESIGN");
        var removed = await WithDbAsync(async db =>
        {
            var user = await db.Users.SingleAsync(x => x.Id == peer);
            var grants = await db.RolePermissions.Where(x => x.RoleId == user.RoleEntityId
                && (x.RoleGroupId == null || x.RoleGroupId == user.DepartmentRoleGroupId)
                && x.Permission.Module == "work.packages" && x.Permission.Action == "lead-department").ToListAsync();
            grants.Should().NotBeEmpty();
            db.RolePermissions.RemoveRange(grants);
            await db.SaveChangesAsync();
            return grants;
        });
        try
        {
            await AsAsync(head);
            var lastStep = await CandidatesAsync("Leave", 1);

            lastStep.Should().Contain(await IdOfAsync(Board));
            lastStep.Should().NotContain([await IdOfAsync("DEPT_HEAD:CRM"), peer]);
            var sunday = (await TodayAsync()).AddDays(7);
            sunday = sunday.AddDays((7 - (int)sunday.DayOfWeek) % 7);
            await RefusedAsync(HttpStatusCode.BadRequest, "HR_APPROVER_NOT_CHOSEN", HttpMethod.Post, "/api/hr-requests",
                new
                {
                    type = "Leave",
                    reason = "Việc gia đình",
                    leaveFrom = sunday,
                    leaveTo = sunday,
                    handoverUserId = await IdOfAsync("ARCHITECT"),
                    approverUserIds = new[] { await IdOfAsync(Hr), peer },
                });
        }
        finally
        {
            await WithDbAsync(async db =>
            {
                db.RolePermissions.AddRange(removed);
                await db.SaveChangesAsync();
            });
        }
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
    public async Task Resignation_ShowsCountsWithoutDisclosingTheLeaversQuote()
    {
        var leaver = await NewColleagueAsync("DEPT_HEAD:CRM");
        var receiver = await IdOfAsync("DEPT_HEAD:DESIGN");
        var today = await TodayAsync();
        var quote = await WithDbAsync(async db =>
        {
            var customer = await PendingApprovalFixture.CustomerAsync(db);
            var opportunity = new Opportunity { Name = "Báo giá riêng", CustomerId = customer.Id, Stage = OpportunityStage.Proposal };
            var author = await PendingApprovalFixture.UserIdAsync(db, Staff);
            var item = new Quote
            {
                Code = PendingApprovalFixture.Unique("QT-HR"),
                Opportunity = opportunity,
                Customer = opportunity.Customer,
                CustomerId = opportunity.CustomerId,
                Status = QuoteStatus.PendingApproval,
                ValidUntil = DateTime.UtcNow.AddDays(30),
                OwnerUserId = author,
                SubmittedByUserId = author,
                SubmittedAt = DateTime.UtcNow,
                ApprovalApproverUserId = leaver.Id,
            };
            db.Quotes.Add(item);
            await db.SaveChangesAsync();
            return item;
        });

        await AsAsync(leaver);
        var created = await OkAsync(HttpMethod.Post, "/api/hr-requests", new
        {
            type = "Resignation",
            reason = "Chuyển chỗ ở",
            lastWorkingDate = today.AddDays(30),
            approverUserIds = new[] { await IdOfAsync(Hr), await IdOfAsync(Board) },
        });
        var id = Id(created);
        await DecideAsync(Hr, id, handoverUserId: receiver);
        await DecideAsync(Board, id);

        await AsAsync(leaver);
        var ownDetail = await OkAsync(HttpMethod.Get, $"/api/hr-requests/{id}");
        ownDetail.GetProperty("openWork").EnumerateArray().Should()
            .Contain(item => item.GetProperty("code").GetString() == quote.Code);

        await AsAsync("DEPT_HEAD:DESIGN");
        (await SendAsync(HttpMethod.Get, $"/api/quotes/{quote.Id}")).Status.Should().Be(HttpStatusCode.Forbidden);
        var receiverDetail = await OkAsync(HttpMethod.Get, $"/api/hr-requests/{id}");
        receiverDetail.GetProperty("openWork").GetArrayLength().Should().Be(0);
        receiverDetail.GetProperty("openWorkCounts").GetProperty("Approval").GetInt32().Should().BeGreaterThan(0);
        receiverDetail.GetRawText().Should().NotContain(quote.Code).And.NotContain(quote.Opportunity.Name);

        // The count survives the lock, when the account no longer has approval rights.
        await RunWorkerAsync(id, (await TodayAsync()).AddDays(-1));
        await AsAsync(Hr);
        (await OkAsync(HttpMethod.Get, $"/api/hr-requests/{id}"))
            .GetProperty("openWorkCounts").GetProperty("Approval").GetInt32().Should().BeGreaterThan(0);
    }

    private async Task RunWorkerAsync(int id, DateOnly lastDay)
    {
        await WithDbAsync(async db =>
        {
            (await db.HrRequests.SingleAsync(x => x.Id == id)).LastWorkingDate = lastDay;
            await db.SaveChangesAsync();
        });
        using var scope = Factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<IHrRequestService>().ProcessDueResignationsAsync();
    }

    [Theory]
    [InlineData("DEPT_HEAD:CONSTRUCTION", true)]
    [InlineData("DEPT_HEAD:CRM", false)]
    public async Task Resignation_TransfersSiteWorkOnlyToAnEligibleReceiver_AndLocksEitherWay(
        string receiverRole, bool eligible)
    {
        var leaver = await NewColleagueAsync("SITE_COMMANDER");
        var receiver = await IdOfAsync(receiverRole);
        var today = await TodayAsync();
        var task = await WithDbAsync(async db =>
        {
            var project = await PendingApprovalFixture.ProjectAsync(db);
            var item = new ConstructionTask
            {
                OperationalProjectId = project.Id,
                TaskCode = PendingApprovalFixture.Unique("CT"),
                Name = "Kiểm tra cốt thép",
                OwnerUserId = leaver.Id,
                CreatedByUserId = project.ProjectManagerUserId,
                PlannedStart = today.AddDays(-2),
                PlannedEnd = today.AddDays(2),
                Status = ConstructionTaskStatus.InProgress,
            };
            db.ConstructionTasks.Add(item);
            await db.SaveChangesAsync();
            return item;
        });
        await AsAsync(leaver);
        var created = await OkAsync(HttpMethod.Post, "/api/hr-requests", new
        {
            type = "Resignation",
            reason = "Chuyển chỗ ở",
            lastWorkingDate = today.AddDays(10),
            approverUserIds = new[] { await IdOfAsync(Hr), await IdOfAsync(Board) },
        });
        var id = Id(created);
        await DecideAsync(Hr, id, handoverUserId: receiver);
        await DecideAsync(Board, id);
        await AsAsync(Hr);
        (await OkAsync(HttpMethod.Get, $"/api/hr-requests/{id}"))
            .GetProperty("openWork").EnumerateArray().Should().Contain(x => x.GetProperty("code").GetString() == task.TaskCode);

        await RunWorkerAsync(id, today);
        (await WithDbAsync(db => db.ConstructionTasks.Where(x => x.Id == task.Id).Select(x => x.OwnerUserId).SingleAsync()))
            .Should().Be(eligible ? receiver : leaver.Id);
        await RunWorkerAsync(id, today.AddDays(-1));
        var locked = await OkAsync(HttpMethod.Get, $"/api/hr-requests/{id}");
        locked.GetProperty("accessLockedAt").ValueKind.Should().Be(JsonValueKind.String);
        var remaining = locked.GetProperty("openWork").EnumerateArray().Select(x => x.GetProperty("code").GetString());
        if (!eligible)
        {
            remaining.Should().Contain(task.TaskCode);
            return;
        }
        remaining.Should().NotContain(task.TaskCode);

        var resourceId = task.Id.ToString();
        Task<List<string>> AuditMessagesAsync() => WithDbAsync(db => db.AuditLogs
            .Where(x => x.ResourceType == EntityTypes.ConstructionTask && x.ResourceId == resourceId &&
                x.Action == "construction-task.update").Select(x => x.Message).ToListAsync());
        // The audit writer flushes its queue in the background.
        var messages = await AuditMessagesAsync();
        for (var attempt = 0; messages.Count == 0 && attempt < 50; attempt++)
        {
            await Task.Delay(100);
            messages = await AuditMessagesAsync();
        }
        messages.Should().ContainSingle().Which.Should().Contain(created.GetProperty("code").GetString()!)
            .And.Contain($"#{leaver.Id}").And.Contain($"#{receiver}");
    }

    [Fact]
    public async Task Resignation_NeverShowsOrMovesATaxTaskOutsideTheTaxPermission()
    {
        var leaver = await NewColleagueAsync("ARCHITECT");
        // Only a department head can receive the handover.
        var receiver = await IdOfAsync("DEPT_HEAD:DESIGN");
        var approver = await IdOfAsync("DEPT_HEAD:DESIGN");
        var today = await TodayAsync();

        Client.DefaultRequestHeaders.Authorization = null;
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "ACCOUNTANT"));
        using var create = new HttpRequestMessage(HttpMethod.Post, "/api/finance/tax-tasks")
        {
            Content = JsonContent.Create(new
            {
                title = "Quyết toán thuế TNDN",
                assigneeUserId = leaver.Id,
                approverUserId = approver,
                dueDate = today.AddDays(5),
            }),
        };
        create.Headers.TryAddWithoutValidation("Idempotency-Key", Guid.NewGuid().ToString("N"));
        var made = await Client.SendAsync(create);
        made.StatusCode.Should().Be(HttpStatusCode.Created, await made.Content.ReadAsStringAsync());
        var taskId = (await ReadJsonAsync(made)).GetProperty("id").GetInt32();

        await AsAsync(leaver);
        var id = Id(await OkAsync(HttpMethod.Post, "/api/hr-requests", new
        {
            type = "Resignation",
            reason = "Chuyển chỗ ở",
            lastWorkingDate = today.AddDays(10),
            approverUserIds = new[] { await IdOfAsync(Hr), await IdOfAsync(Board) },
        }));
        await DecideAsync(Hr, id, handoverUserId: receiver);
        await DecideAsync(Board, id);

        await AsAsync(Hr);
        var seen = await OkAsync(HttpMethod.Get, $"/api/hr-requests/{id}");
        seen.GetProperty("openWork").ToString().Should().NotContain("thuế");
        seen.GetProperty("openWorkCounts").GetProperty("Task").GetInt32().Should().Be(1);

        await RunWorkerAsync(id, today);
        (await WithDbAsync(db => db.DepartmentWorkTasks.Where(x => x.Id == taskId)
            .Select(x => x.AssigneeUserId).SingleAsync())).Should().Be(leaver.Id);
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
        (await WithDbAsync(db => db.Notifications.AnyAsync(x => x.UserId == receiver && x.Title.Contains("cần bàn giao"))))
            .Should().BeTrue();

        await AsAsync(Hr);
        var approved = await OkAsync(HttpMethod.Get, $"/api/hr-requests/{id}");
        // HCNS needs the codes to know what to reassign.
        approved.GetProperty("openWork").EnumerateArray().Should()
            .Contain(item => item.GetProperty("kind").GetString() == "Task");
        await RefusedAsync(HttpStatusCode.Conflict, "HR_OPEN_WORK_REMAINING", HttpMethod.Post,
            $"/api/hr-requests/{id}/resignation-decision",
            new { decisionNumber = "01/QĐ-NICON", decisionDate = today, rowVersion = Version(approved) });

        await RunWorkerAsync(id, today);
        var transferred = await OkAsync(HttpMethod.Get, $"/api/hr-requests/{id}");
        transferred.GetProperty("accessLockedAt").ValueKind.Should().Be(JsonValueKind.Null);
        transferred.GetProperty("actions").GetProperty("canChangeReceiver").GetBoolean().Should().BeFalse();
        await RefusedAsync(HttpStatusCode.Conflict, "HR_WORK_ALREADY_MOVED", HttpMethod.Put, $"/api/hr-requests/{id}/receiver",
            new { handoverUserId = await IdOfAsync("DEPT_HEAD:CRM"), rowVersion = Version(transferred) });

        await RunWorkerAsync(id, today.AddDays(-1));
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
    public async Task Resignation_ListsAPersonalPackage_OnlyWhenSomeoneElseStillHasWorkInIt()
    {
        var leaver = await NewColleagueAsync("ARCHITECT");
        var today = await TodayAsync();
        await AsAsync(leaver);
        using var add = new HttpRequestMessage(HttpMethod.Post, "/api/my-work/tasks")
        {
            Content = JsonContent.Create(new { name = "Sắp xếp bản vẽ lưu", plannedStart = today, plannedEnd = today }),
        };
        add.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));
        using var added = await Client.SendAsync(add);
        added.StatusCode.Should().Be(HttpStatusCode.OK, await added.Content.ReadAsStringAsync());
        var id = Id(await OkAsync(HttpMethod.Post, "/api/hr-requests", new
        {
            type = "Resignation",
            reason = "Chuyển chỗ ở",
            lastWorkingDate = today.AddDays(10),
            approverUserIds = new[] { await IdOfAsync(Hr), await IdOfAsync(Board) },
        }));

        // Open work is listed only once the resignation is approved.
        await AsAsync(Hr);
        await DecideAsync(Hr, id, handoverUserId: await IdOfAsync("DEPT_HEAD:DESIGN"));
        await DecideAsync(Board, id);
        await AsAsync(Hr);

        async Task<List<string?>> KindsAsync() => (await OkAsync(HttpMethod.Get, $"/api/hr-requests/{id}"))
            .GetProperty("openWork").EnumerateArray().Select(x => x.GetProperty("kind").GetString()).ToList();
        (await KindsAsync()).Should().Contain("Task").And.NotContain("Package");

        var other = await IdOfAsync("MEP_ENGINEER");
        await WithDbAsync(async db =>
        {
            var task = await db.DepartmentWorkTasks.AsNoTracking().SingleAsync(x => x.AssigneeUserId == leaver.Id);
            task.Id = 0;
            task.WbsCode = "CN-99";
            task.AssigneeUserId = other;
            db.DepartmentWorkTasks.Add(task);
            await db.SaveChangesAsync();
        });
        (await KindsAsync()).Should().Contain("Package");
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
