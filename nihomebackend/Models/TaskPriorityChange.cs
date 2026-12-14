namespace NihomeBackend.Models;

/// <summary>The kind of task a priority change belongs to.</summary>
public static class TaskPrioritySources
{
    public const string WorkTask = "WorkTask";
    public const string DesignTask = "DesignTask";
    public const string ConstructionTask = "ConstructionTask";
}

/// <summary>
/// One change of a task's priority, shared by the three task kinds. Kept as history: it has no foreign key, so
/// it survives the task and the person, whose name is stored as it was.
/// </summary>
public class TaskPriorityChange
{
    public long Id { get; set; }
    public string Source { get; set; } = string.Empty;
    public int TaskId { get; set; }
    public TaskPriority FromPriority { get; set; }
    public TaskPriority ToPriority { get; set; }
    public string Reason { get; set; } = string.Empty;
    public int ChangedByUserId { get; set; }
    public string ChangedByName { get; set; } = string.Empty;
    public DateTime ChangedAt { get; set; }
}
