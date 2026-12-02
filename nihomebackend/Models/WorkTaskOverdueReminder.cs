namespace NihomeBackend.Models;

/// <summary>
/// One overdue reminder sent for a work task and the deadline it was late against. The unique key on
/// (task, planned end, sequence) keeps the worker from sending a reminder twice, and a new planned end
/// starts the count again.
/// </summary>
public class WorkTaskOverdueReminder
{
    public long Id { get; set; }
    public int WorkTaskId { get; set; }
    public DepartmentWorkTask WorkTask { get; set; } = null!;
    public DateTime PlannedEnd { get; set; }
    public int Sequence { get; set; }
    public DateOnly SentOn { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
