namespace NihomeBackend.Models.DTOs.Responses;

public sealed class TaskPriorityChangeResponse
{
    public long Id { get; set; }
    public string FromPriority { get; set; } = string.Empty;
    public string ToPriority { get; set; } = string.Empty;
    public string Reason { get; set; } = string.Empty;
    public string ChangedByName { get; set; } = string.Empty;
    public DateTime ChangedAt { get; set; }
}
