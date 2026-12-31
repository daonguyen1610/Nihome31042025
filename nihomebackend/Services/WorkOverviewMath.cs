using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Responses;

namespace NihomeBackend.Services;

/// <summary>The numbers of the work overview rings (009-reports-kpi FR-026 to FR-029), pure so the table reproduces them.</summary>
public static class WorkOverviewMath
{
    public const string Done = "Done";
    public const string Delayed = "Delayed";
    public const string Remaining = "Remaining";
    public const string Used = "Used";
    public const string Over = "Over";
    public const string NotStarted = "NotStarted";
    public const string InProgress = "InProgress";
    public const string Overdue = "Overdue";

    public static decimal Round(decimal value) => Math.Round(value, 1, MidpointRounding.AwayFromZero);

    /// <summary>
    /// Mean actual and plan of the rows with data, and the mean shortfall of the late ones only: a project ahead of
    /// plan never offsets a late one (FR-027).
    /// </summary>
    public static (decimal Actual, decimal Plan, decimal Delay) Progress(IReadOnlyCollection<OverviewRow> rows) =>
    (
        Round(rows.Average(row => row.Percent!.Value)),
        Round(rows.Average(row => row.PlanPercent!.Value)),
        Round(rows.Sum(row => row.IsDelayed ? row.DelayPercent!.Value : 0) / rows.Count)
    );

    public static IReadOnlyList<OverviewSegment> ProgressSegments(decimal done, decimal delay) =>
        [new(Done, done), new(Delayed, delay), new(Remaining, Math.Max(0, 100 - done - delay))];

    public static IReadOnlyList<OverviewSegment> DoneSegments(decimal done) =>
        [new(Done, done), new(Remaining, Math.Max(0, 100 - done))];

    /// <summary>Over budget fills the ring and keeps the real excess; the figure is never clamped (FR-029).</summary>
    public static IReadOnlyList<OverviewSegment> CostSegments(decimal percent) => percent <= 100
        ? [new(Used, percent), new(Remaining, 100 - percent)]
        : [new(Used, 100), new(Over, percent - 100)];

    public static string TaskSegment(WorkTaskStatus status, DateOnly end, DateOnly today) => Segment(
        status is WorkTaskStatus.Completed or WorkTaskStatus.Verified,
        status == WorkTaskStatus.InProgress, end, today);

    public static string TaskSegment(ConstructionTaskStatus status, DateOnly end, DateOnly today) => Segment(
        status == ConstructionTaskStatus.Completed,
        status is ConstructionTaskStatus.InProgress or ConstructionTaskStatus.OnHold
            or ConstructionTaskStatus.WaitingForDepartment, end, today);

    public static string TaskSegment(DesignScheduleStatus status, DesignTaskApprovalStatus approval, DateOnly end,
        DateOnly today) => Segment(
        status == DesignScheduleStatus.Completed || approval == DesignTaskApprovalStatus.Approved,
        status != DesignScheduleStatus.NotStarted || approval != DesignTaskApprovalStatus.NotSubmitted, end, today);

    /// <summary>The four parts of the status ring, zero parts included, from one entry per task.</summary>
    public static IReadOnlyList<OverviewSegment> StatusSegments(IEnumerable<string> tasks)
    {
        var counts = tasks.GroupBy(key => key).ToDictionary(group => group.Key, group => group.Count());
        return new[] { NotStarted, InProgress, Overdue, Done }
            .Select(key => new OverviewSegment(key, counts.GetValueOrDefault(key))).ToList();
    }

    private static string Segment(bool done, bool started, DateOnly end, DateOnly today) =>
        done ? Done : end < today ? Overdue : started ? InProgress : NotStarted;
}
