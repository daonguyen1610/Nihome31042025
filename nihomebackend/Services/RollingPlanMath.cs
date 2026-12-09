using NihomeBackend.Models;

namespace NihomeBackend.Services;

/// <summary>Pure rules of the two-week look-ahead plan (spec 005, FR-051 to FR-055).</summary>
public static class RollingPlanMath
{
    private const int WindowDays = 14;
    private const int WeekDays = 7;

    public static DateOnly MondayOf(DateOnly day) => day.AddDays(-(((int)day.DayOfWeek + 6) % WeekDays));

    public static DateOnly WindowEnd(DateOnly weekStart) => weekStart.AddDays(WindowDays - 1);

    /// <summary>A plan closes when its week is over, so a closed plan never changes its numbers again.</summary>
    public static bool IsClosed(DateOnly weekStart, DateOnly today) => today >= weekStart.AddDays(WeekDays);

    /// <summary>Leaf tasks of the published schedule whose baseline dates meet the 14-day window. Milestones carry no progress.</summary>
    public static List<int> TasksInWindow(IEnumerable<CmScheduleLine> lines, DateOnly weekStart) =>
        lines.Where(line => line.IsLeaf && !line.IsMilestone && line.PlannedStart <= WindowEnd(weekStart) && line.PlannedEnd >= weekStart)
            .Select(line => line.TaskId).ToList();

    /// <summary>An actual counts only when the site manager of the published schedule reported it, as in the CM progress capture.</summary>
    public static int? ActualOf(ConstructionTask task, int siteManagerUserId) =>
        task.ProgressReportedAt.HasValue && task.ProgressReportedByUserId == siteManagerUserId ? task.ProgressPercent : null;

    public static decimal? Deviation(int? actual, decimal expectedWeek1Percent) => actual - expectedWeek1Percent;

    /// <summary>Late means the actual is below the expected % by more than the threshold. A cancelled task is never late.</summary>
    public static bool IsLate(decimal? deviation, decimal thresholdPercent, bool taskCancelled) =>
        !taskCancelled && deviation < -thresholdPercent;
}
