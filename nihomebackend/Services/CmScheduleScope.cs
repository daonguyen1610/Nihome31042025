using NihomeBackend.Models;

namespace NihomeBackend.Services;

public static class CmScheduleScope
{
    public static bool Matches(IReadOnlyCollection<CmScheduleLine> lines, IReadOnlyCollection<ConstructionTask> tasks) =>
        // Q-16: a task's source dossier is not part of the schedule, so clearing it keeps the baseline valid.
        lines.Count == tasks.Count && tasks.All(task => lines.Any(line => line.TaskId == task.Id &&
            line.NodeId == task.ProjectScheduleNodeId &&
            line.Wbs == (task.Wbs ?? task.TaskCode) &&
            line.PredecessorIds.Order().SequenceEqual(task.Predecessors.Select(x => x.PredecessorTaskId).Order())));
}
