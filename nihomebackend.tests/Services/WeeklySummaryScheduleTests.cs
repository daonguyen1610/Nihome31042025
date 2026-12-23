using NihomeBackend.Services;

namespace nihomebackend.tests.Services;

/// <summary>QT-08 step 5: when the Monday summary is due.</summary>
public sealed class WeeklySummaryScheduleTests
{
    private static readonly TimeOnly SendTime = new(7, 0);

    [Theory]
    [InlineData("2026-12-21", "2026-12-21")]
    [InlineData("2026-12-23", "2026-12-21")]
    [InlineData("2026-12-27", "2026-12-21")]
    [InlineData("2027-01-01", "2026-12-28")]
    public void A_week_starts_on_Monday(string day, string monday) =>
        Assert.Equal(DateOnly.Parse(monday), WeeklySummaryService.MondayOf(DateOnly.Parse(day)));

    [Theory]
    [InlineData("2026-12-21T06:59:00", false)]
    [InlineData("2026-12-21T07:00:00", true)]
    [InlineData("2026-12-22T00:01:00", true)] // a missed Monday is caught up later in the week
    [InlineData("2026-12-27T23:00:00", true)]
    public void Monday_waits_for_the_configured_time(string localNow, bool due) =>
        Assert.Equal(due, WeeklySummaryService.IsDue(DateTime.Parse(localNow), SendTime));
}
