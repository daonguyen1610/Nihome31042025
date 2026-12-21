namespace NihomeBackend.Models;

/// <summary>
/// One explanation for a task that ends after its master-schedule item (FR-073). Kept as history: it has no
/// foreign key to the task or the person, whose name is stored as it was.
/// </summary>
public class ProjectScheduleOverrun
{
    public const int MaxReasonLength = 500;

    public long Id { get; set; }
    public int OperationalProjectId { get; set; }
    public OperationalProject? OperationalProject { get; set; }
    /// <summary>One of <see cref="TaskPrioritySources"/>.</summary>
    public string Source { get; set; } = string.Empty;
    public int TaskId { get; set; }
    public Guid NodeId { get; set; }
    public int RevisionVersion { get; set; }
    public string WbsCode { get; set; } = string.Empty;
    public DateOnly ItemEnd { get; set; }
    public DateOnly? PreviousTaskEnd { get; set; }
    public DateOnly TaskEnd { get; set; }
    public int DaysOver { get; set; }
    public string Reason { get; set; } = string.Empty;
    public int RecordedByUserId { get; set; }
    public string RecordedByName { get; set; } = string.Empty;
    public DateTime RecordedAt { get; set; }
}
