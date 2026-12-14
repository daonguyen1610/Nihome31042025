using System.ComponentModel.DataAnnotations;

namespace NihomeBackend.Models.DTOs.Requests;

public sealed class SetTaskPriorityRequest
{
    /// <summary>Low, Medium, High or Urgent.</summary>
    [Required]
    public string Priority { get; set; } = string.Empty;

    /// <summary>Why the level changes; required when it does.</summary>
    [Required]
    [MaxLength(TaskPriorityRules.MaxReasonLength)]
    public string Reason { get; set; } = string.Empty;

    /// <summary>Required for department and design tasks; construction tasks carry no version.</summary>
    public string? RowVersion { get; set; }
}
