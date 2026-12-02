using NihomeBackend.Services;

namespace nihomebackend.tests.Services;

/// <summary>
/// QT-08 step 6: an overdue work task is reminded on its first overdue day, then again every
/// "interval" days (an ADMIN setting). The count restarts when the deadline moves.
/// </summary>
public sealed class WorkTaskOverdueReminderScheduleTests
{
    private static readonly DateOnly Today = new(2026, 12, 10);

    [Fact]
    public void TheFirstReminderIsDueAtOnce()
    {
        Assert.True(WorkTaskOverdueReminderService.IsDue(lastSentOn: null, Today, intervalDays: 3));
    }

    [Theory]
    [InlineData(1, -1, true)]
    [InlineData(1, 0, false)]
    [InlineData(3, -2, false)]
    [InlineData(3, -3, true)]
    [InlineData(3, -5, true)]
    public void TheNextReminderWaitsForTheInterval(int intervalDays, int lastSentOffsetDays, bool due)
    {
        Assert.Equal(due, WorkTaskOverdueReminderService.IsDue(Today.AddDays(lastSentOffsetDays), Today, intervalDays));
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
