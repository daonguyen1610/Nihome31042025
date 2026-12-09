using NihomeBackend.Models;
using NihomeBackend.Services;
namespace nihomebackend.tests.Services;
public sealed class RollingPlanMathTests
{
    private static readonly DateOnly Monday = new(2026, 12, 7);
    private const int SiteManager = 5;
    [Theory]
    [InlineData(2026, 12, 7, 2026, 12, 7)]
    [InlineData(2026, 12, 9, 2026, 12, 7)]
    [InlineData(2026, 12, 13, 2026, 12, 7)]
    [InlineData(2026, 12, 14, 2026, 12, 14)]
    public void MondayOf_ReturnsTheWeekStart(int y, int m, int d, int ey, int em, int ed) =>
        Assert.Equal(new DateOnly(ey, em, ed), RollingPlanMath.MondayOf(new DateOnly(y, m, d)));
    [Fact]
    public void WindowEnd_IsThirteenDaysAfterWeekStart() => Assert.Equal(new DateOnly(2026, 12, 20), RollingPlanMath.WindowEnd(Monday));
    [Fact]
    public void IsClosed_OnlyOnceTheWeekIsOver()
    {
        Assert.False(RollingPlanMath.IsClosed(Monday, Monday.AddDays(6)));
        Assert.True(RollingPlanMath.IsClosed(Monday, Monday.AddDays(7)));
    }
    [Fact]
    public void TasksInWindow_KeepsLeavesThatMeetTheWindow_AndDropsMilestonesAndSummaries()
    {
        var lines = new[]
        {
            Line(1, Monday.AddDays(-3), Monday.AddDays(-1)),
            Line(2, Monday.AddDays(-3), Monday),
            Line(3, Monday.AddDays(13), Monday.AddDays(20)),
            Line(4, Monday.AddDays(14), Monday.AddDays(20)),
            Line(5, Monday, Monday, isMilestone: true),
            Line(6, Monday, Monday.AddDays(2), isLeaf: false),
        };
        Assert.Equal([2, 3], RollingPlanMath.TasksInWindow(lines, Monday));
    }
    [Fact]
    public void ActualOf_CountsOnlyTheSiteManagersReport()
    {
        Assert.Equal(45, RollingPlanMath.ActualOf(Task(45, SiteManager), SiteManager));
        Assert.Null(RollingPlanMath.ActualOf(Task(45, SiteManager + 1), SiteManager));
        Assert.Null(RollingPlanMath.ActualOf(new ConstructionTask { ProgressPercent = 45 }, SiteManager));
    }
    [Theory]
    [InlineData(45, 60, 5, true)]
    [InlineData(56, 60, 5, false)]
    [InlineData(55, 60, 5, false)]
    [InlineData(54, 60, 5, true)]
    [InlineData(70, 60, 5, false)]
    public void IsLate_NeedsAShortfallAboveTheThreshold(int actual, decimal expected, decimal threshold, bool late) =>
        Assert.Equal(late, RollingPlanMath.IsLate(RollingPlanMath.Deviation(actual, expected), threshold, false));
    [Fact]
    public void IsLate_NoActualIsNotLate_AndCancelledIsNeverLate()
    {
        Assert.False(RollingPlanMath.IsLate(RollingPlanMath.Deviation(null, 60), 5, false));
        Assert.True(RollingPlanMath.Deviation(10, 60) < 0);
        Assert.False(RollingPlanMath.IsLate(RollingPlanMath.Deviation(10, 60), 5, true));
    }
    private static ConstructionTask Task(int percent, int reporter) =>
        new() { ProgressPercent = percent, ProgressReportedAt = DateTime.UtcNow, ProgressReportedByUserId = reporter };
    private static CmScheduleLine Line(int id, DateOnly start, DateOnly end, bool isLeaf = true, bool isMilestone = false) =>
        new(id, null, Guid.NewGuid(), id.ToString(), $"T{id}", start, end, start, end, 10, isLeaf, [], isMilestone);
}
