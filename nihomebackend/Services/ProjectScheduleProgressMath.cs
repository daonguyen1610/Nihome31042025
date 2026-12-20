namespace NihomeBackend.Services;

public enum ProjectProgressStatus { NoData, Unlinked, Early, OnTrack, Delayed }

public sealed record ProgressItem(Guid NodeId, Guid? ParentNodeId, string WbsCode, string Title,
    DateOnly PlannedStart, DateOnly PlannedEnd, bool IsMilestone);

/// <summary>One linked work row: the schedule item it picked and how far along it is (0 to 100).</summary>
public sealed record WorkProgress(Guid NodeId, int Percent);

public sealed record LeafProgress(Guid NodeId, string WbsCode, string Title, DateOnly PlannedStart, DateOnly PlannedEnd,
    decimal PlanPercent, decimal? ActualPercent, decimal? DelayPercent, ProjectProgressStatus Status, int LinkedCount);

public sealed record ProjectProgress(decimal? PlanPercent, decimal? ActualPercent, decimal? DelayPercent,
    ProjectProgressStatus Status, int LeafCount, int LinkedLeafCount, int UncountedWorkCount,
    IReadOnlyList<LeafProgress> Leaves);

/// <summary>Plan against actual for a published master schedule (issue #644, FR-064 to FR-066).</summary>
public static class ProjectScheduleProgressMath
{
    // The master schedule has no working calendar, so every calendar day counts.
    private static readonly CmScheduleCalendar AllDays = new([0, 1, 2, 3, 4, 5, 6], []);

    public static ProjectProgress Calculate(IReadOnlyList<ProgressItem> items, IReadOnlyList<WorkProgress> work,
        DateOnly today, decimal threshold)
    {
        var parentIds = items.Where(item => item.ParentNodeId.HasValue).Select(item => item.ParentNodeId!.Value).ToHashSet();
        var leaves = items.Where(item => !item.IsMilestone && !parentIds.Contains(item.NodeId) &&
            item.PlannedEnd >= item.PlannedStart).ToList();
        var leafIds = leaves.Select(item => item.NodeId).ToHashSet();
        var workByNode = work.GroupBy(row => row.NodeId).ToDictionary(group => group.Key, group => group.ToList());
        var uncounted = work.Count(row => !leafIds.Contains(row.NodeId));

        var rows = leaves.Select(leaf => Row(leaf, workByNode.GetValueOrDefault(leaf.NodeId), today, threshold)).ToList();
        var linked = rows.Where(row => row.ActualPercent.HasValue).ToList();
        if (linked.Count == 0)
            return new(null, null, null, ProjectProgressStatus.NoData, rows.Count, 0, uncounted, rows);

        var weights = linked.Select(Weight).ToList();
        var totalWeight = weights.Sum();
        var plan = linked.Select((row, index) => weights[index] * row.PlanPercent).Sum() / totalWeight;
        var actual = linked.Select((row, index) => weights[index] * row.ActualPercent!.Value).Sum() / totalWeight;
        return new(plan, actual, plan - actual, Classify(plan - actual, threshold), rows.Count, linked.Count, uncounted, rows);
    }

    /// <summary>Compares the delay as the screen shows it (one decimal), so a shown "5%" is never called late against a 5% threshold.</summary>
    public static ProjectProgressStatus Classify(decimal delay, decimal threshold)
    {
        var shown = Math.Round(delay, 1, MidpointRounding.AwayFromZero);
        return shown > threshold ? ProjectProgressStatus.Delayed : shown < 0 ? ProjectProgressStatus.Early : ProjectProgressStatus.OnTrack;
    }

    private static LeafProgress Row(ProgressItem leaf, List<WorkProgress>? work, DateOnly today, decimal threshold)
    {
        var plan = CmScheduleMath.Planned(leaf.PlannedStart, leaf.PlannedEnd, today, AllDays);
        if (work is null or { Count: 0 })
            return new(leaf.NodeId, leaf.WbsCode, leaf.Title, leaf.PlannedStart, leaf.PlannedEnd, plan, null, null,
                ProjectProgressStatus.Unlinked, 0);
        var actual = work.Average(row => (decimal)Math.Clamp(row.Percent, 0, 100));
        return new(leaf.NodeId, leaf.WbsCode, leaf.Title, leaf.PlannedStart, leaf.PlannedEnd, plan, actual, plan - actual,
            Classify(plan - actual, threshold), work.Count);
    }

    private static decimal Weight(LeafProgress row) => row.PlannedEnd.DayNumber - row.PlannedStart.DayNumber + 1;
}
