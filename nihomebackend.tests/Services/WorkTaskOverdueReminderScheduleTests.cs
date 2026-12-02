using NihomeBackend.Services;

namespace nihomebackend.tests.Services;

/// <summary>
/// QT-08 step 6: reminder n of an overdue work task is due on overdue day 1 + (n - 1) × interval
/// (an ADMIN setting), counted from the day after the planned end, and never twice on one day.
/// </summary>
public sealed class WorkTaskOverdueReminderScheduleTests
{
    private static readonly DateOnly FirstOverdueDay = new(2026, 12, 10);

    [Fact]
    public void TheFirstReminderIsDueOnTheFirstOverdueDay()
    {
        Assert.True(WorkTaskOverdueReminderService.IsDue(1, FirstOverdueDay, lastSentOn: null, FirstOverdueDay, 3));
        Assert.False(WorkTaskOverdueReminderService.IsDue(1, FirstOverdueDay, lastSentOn: null, FirstOverdueDay.AddDays(-1), 3));
    }

    [Theory]
    [InlineData(2, 1, 1, true)]
    [InlineData(2, 1, 0, false)]
    [InlineData(2, 3, 2, false)]
    [InlineData(2, 3, 3, true)]
    [InlineData(3, 3, 6, true)]
    [InlineData(3, 3, 5, false)]
    public void ReminderNIsDueOnDayOnePlusNMinusOneIntervals(int sequence, int intervalDays, int dayOffset, bool due)
    {
        var today = FirstOverdueDay.AddDays(dayOffset);
        Assert.Equal(due, WorkTaskOverdueReminderService.IsDue(sequence, FirstOverdueDay, FirstOverdueDay, today, intervalDays));
    }

    [Fact]
    public void AfterDowntimeOnlyOneLateReminderGoesOutADay()
    {
        var today = FirstOverdueDay.AddDays(10);
        Assert.True(WorkTaskOverdueReminderService.IsDue(2, FirstOverdueDay, FirstOverdueDay, today, 1));
        Assert.False(WorkTaskOverdueReminderService.IsDue(3, FirstOverdueDay, today, today, 1));
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(2, true)]
    [InlineData(3, false)]
    public void OnlyTheSecondReminderGoesBeyondTheAssignee(int sequence, bool escalates)
    {
        Assert.Equal(escalates, WorkTaskOverdueReminderService.Escalates(sequence));
    }
}
