using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NihomeBackend.Models;
using NihomeBackend.Services;

namespace NihomeBackend.IntegrationTests.Services;

/// <summary>
/// QT-08 step 6 and decision D2: an overdue work task reminds its assignee; the second reminder for
/// the same deadline also goes to the person who assigned it and the Trưởng bộ phận of the
/// assignee's department. The PM assigns a task to a KTS of Phòng Thiết kế here.
/// </summary>
public sealed class WorkTaskOverdueReminderTests(NihomeWebApplicationFactory factory) : IntegrationTestBase(factory)
{
    private const string Reminder = "work-task.overdue";
    private const string Escalation = "work-task.overdue-escalated";
    private const string IntervalUrl = "/api/site-settings/work-task-overdue-reminder";

    [Fact]
    public async Task DayOneRemindsTheAssignee_DayTwoAlsoTheAssignerAndHead_AndANewDeadlineStartsAgain()
    {
        var (_, taskId) = await WithDbAsync(db => WorkTaskFixture.AddAsync(db, startOffsetDays: -5, endOffsetDays: -1,
            WorkTaskStatus.InProgress, assignerRole: "PM"));
        var (assignee, assigner, head) = await WithDbAsync(async db => (
            await PendingApprovalFixture.UserIdAsync(db, WorkTaskFixture.AssigneeRole),
            await PendingApprovalFixture.UserIdAsync(db, "PM"),
            await PendingApprovalFixture.UserIdAsync(db, "DEPT_HEAD:DESIGN")));
        var today = await WithDbAsync(db => DisplaySettings.TodayAsync(db, CancellationToken.None));

        await RunAsync(today);
        (await SentAsync(taskId)).Should().BeEquivalentTo([(assignee, Reminder)]);

        await RunAsync(today);
        (await SentAsync(taskId)).Should().HaveCount(1, "a second pass on the same day sends nothing");

        // Every holder of the right gets the second reminder, whatever their department.
        var escalated = await WithDbAsync(async db => (await new PermissionService(db)
            .ActiveHoldersAsync(db, "work.packages.receive-overdue")).Append(assigner).Distinct().ToList());
        escalated.Should().Contain(head);
        await RunAsync(today.AddDays(1));
        (await SentAsync(taskId)).Should().BeEquivalentTo(
            escalated.Select(id => (id, Escalation)).Append((assignee, Reminder)).Append((assignee, Reminder)));

        await WithDbAsync(async db =>
        {
            var task = await db.DepartmentWorkTasks.SingleAsync(x => x.Id == taskId);
            task.PlannedEnd = today.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
            await db.SaveChangesAsync();
        });
        await RunAsync(today.AddDays(2));
        var afterExtension = await SentAsync(taskId);
        afterExtension.Should().HaveCount(3 + escalated.Count);
        afterExtension.Count(x => x.Template == Escalation).Should()
            .Be(escalated.Count, "the extended deadline starts again at the first reminder");
    }

    [Fact]
    public async Task WithThreeDaysBetweenReminders_TheSecondWaitsThreeDays_AndAdminCannotSetZero()
    {
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsAdminAsync);
        using (var refused = await Client.PutAsJsonAsync(IntervalUrl, new { days = 0 }))
        {
            refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await refused.Content.ReadAsStringAsync()).Should().Contain("WORK_TASK_OVERDUE_INTERVAL_INVALID");
        }
        (await Client.PutAsJsonAsync(IntervalUrl, new { days = 3 })).StatusCode.Should().Be(HttpStatusCode.OK);
        try
        {
            var (_, taskId) = await WithDbAsync(db => WorkTaskFixture.AddAsync(db, startOffsetDays: -5, endOffsetDays: -1,
                WorkTaskStatus.InProgress));
            var today = await WithDbAsync(db => DisplaySettings.TodayAsync(db, CancellationToken.None));

            await RunAsync(today);
            await RunAsync(today.AddDays(2));
            (await SentAsync(taskId)).Should().HaveCount(1, "the second reminder waits three days");

            await RunAsync(today.AddDays(3));
            (await SentAsync(taskId)).Count(x => x.Template == Reminder).Should().Be(2);
        }
        finally
        {
            (await Client.PutAsJsonAsync(IntervalUrl, new { days = 1 })).StatusCode.Should().Be(HttpStatusCode.OK);
        }
    }

    [Fact]
    public async Task ACompletedTaskIsNotReminded()
    {
        var (_, taskId) = await WithDbAsync(db => WorkTaskFixture.AddAsync(db, startOffsetDays: -5, endOffsetDays: -2,
            WorkTaskStatus.Completed));
        var today = await WithDbAsync(db => DisplaySettings.TodayAsync(db, CancellationToken.None));

        await RunAsync(today);

        (await SentAsync(taskId)).Should().BeEmpty();
    }

    private async Task RunAsync(DateOnly today)
    {
        using var scope = Factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<WorkTaskOverdueReminderService>().SendDueAsync(today, CancellationToken.None);
    }

    private Task<List<(int UserId, string Template)>> SentAsync(int taskId) => WithDbAsync(async db =>
        (await db.Notifications.AsNoTracking()
            .Where(x => x.RefEntityType == "DepartmentWorkTask" && x.RefEntityId == taskId
                && (x.TemplateCode == Reminder || x.TemplateCode == Escalation))
            .Select(x => new { x.UserId, x.TemplateCode }).ToListAsync())
        .Select(x => (x.UserId, x.TemplateCode!)).ToList());
}
