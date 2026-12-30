using NihomeBackend.Models;

namespace NihomeBackend.Services;

public sealed record CmScheduleTaskChange(int TaskId, string Wbs, string Name);
public sealed record CmScheduleWeightChange(int TaskId, string Name, decimal From, decimal To);
public sealed record CmScheduleScopeChange(List<CmScheduleTaskChange> AddedTasks, List<CmScheduleTaskChange> RemovedTasks,
    List<CmScheduleWeightChange> WeightChanges, bool RequiresVariationOrder);

public static class CmScheduleScope
{
    private const decimal WeightTolerance = 0.0001m;

    /// <summary>
    /// Compares the weighted leaf tasks of two versions by task id (FR-004b). Splitting a task keeps the scope
    /// when the old task remains, only new tasks sit under its WBS and the branch keeps its weight. An old task
    /// moved anywhere under it is a merge.
    /// </summary>
    public static CmScheduleScopeChange Diff(IReadOnlyCollection<CmScheduleLine> previous, IReadOnlyCollection<CmScheduleLine> next)
    {
        static bool Weighted(CmScheduleLine line) => line.IsLeaf && !line.IsMilestone;
        static CmScheduleTaskChange Change(CmScheduleLine line) => new(line.TaskId, line.Wbs, line.Name);
        var before = previous.Where(Weighted).ToDictionary(x => x.TaskId);
        var after = next.Where(Weighted).ToDictionary(x => x.TaskId);
        var added = after.Values.Where(x => !before.ContainsKey(x.TaskId)).ToList();
        var removed = before.Values.Where(x => !after.ContainsKey(x.TaskId)).ToList();
        var scheduled = previous.ToDictionary(x => x.TaskId);
        var explained = new HashSet<int>();
        foreach (var old in removed)
        {
            var parent = next.FirstOrDefault(x => x.TaskId == old.TaskId && !x.IsLeaf);
            if (parent is null) continue;
            var under = next.Where(x => x.Wbs.StartsWith(parent.Wbs + ".", StringComparison.Ordinal)).ToList();
            // Nothing already scheduled may move into the branch, except a milestone that stays one.
            if (under.Any(x => scheduled.TryGetValue(x.TaskId, out var was) && !(was.IsMilestone && x.IsMilestone))) continue;
            var branch = under.Where(Weighted).ToList();
            if (branch.Count == 0 || Math.Abs(branch.Sum(x => x.Weight) - old.Weight) > WeightTolerance) continue;
            explained.Add(old.TaskId);
            explained.UnionWith(branch.Select(x => x.TaskId));
        }
        var weights = after.Values
            .Where(x => before.TryGetValue(x.TaskId, out var old) && Math.Abs(old.Weight - x.Weight) > WeightTolerance)
            .Select(x => new CmScheduleWeightChange(x.TaskId, x.Name, before[x.TaskId].Weight, x.Weight)).ToList();
        return new(added.Select(Change).ToList(), removed.Select(Change).ToList(), weights,
            added.Concat(removed).Any(x => !explained.Contains(x.TaskId)));
    }

    public static bool Matches(IReadOnlyCollection<CmScheduleLine> lines, IReadOnlyCollection<ConstructionTask> tasks) =>
        // Q-16: a task's source dossier is not part of the schedule, so clearing it keeps the baseline valid.
        lines.Count == tasks.Count && tasks.All(task => lines.Any(line => line.TaskId == task.Id &&
            line.NodeId == task.ProjectScheduleNodeId &&
            line.Wbs == (task.Wbs ?? task.TaskCode) &&
            line.PredecessorIds.Order().SequenceEqual(task.Predecessors.Select(x => x.PredecessorTaskId).Order())));
}
