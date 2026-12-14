using System.ComponentModel.DataAnnotations;

namespace NihomeBackend.Models.DTOs.Requests;

public sealed class ComplaintCreateRequest
{
    [Range(1, int.MaxValue)] public int OperationalProjectId { get; set; }
    [Required, MaxLength(20)] public string Kind { get; set; } = string.Empty;
    [Required, MaxLength(4000)] public string Content { get; set; } = string.Empty;
    public DateOnly ReceivedOn { get; set; }
}

public sealed class ComplaintAssignRequest : IConcurrencyRequest
{
    [Range(1, int.MaxValue)] public int AssigneeUserId { get; set; }
    public string? RowVersion { get; set; }
}

public sealed class ComplaintResolutionRequest : IConcurrencyRequest
{
    [Required, MaxLength(20)] public string Mode { get; set; } = string.Empty;
    [Required, MaxLength(2000)] public string Note { get; set; } = string.Empty;
    /// <summary>For a fix plan: who does the work and by when. It becomes a work task (CV-01).</summary>
    public int? TaskAssigneeUserId { get; set; }
    public DateOnly? TaskDueOn { get; set; }
    public string? RowVersion { get; set; }
}

public sealed class ComplaintCloseRequest : IConcurrencyRequest
{
    [MaxLength(2000)] public string? CustomerConfirmationNote { get; set; }
    public DateOnly? CustomerConfirmedOn { get; set; }
    public bool? IsJustified { get; set; }
    /// <summary>For a justified complaint: the due date of the improvement task.</summary>
    public DateOnly? ImprovementDueOn { get; set; }
    public string? RowVersion { get; set; }
}

public sealed class ComplaintReopenRequest : IConcurrencyRequest
{
    [Required, MaxLength(1000)] public string Reason { get; set; } = string.Empty;
    public string? RowVersion { get; set; }
}

public sealed class ComplaintImprovementRequest
{
    [MaxLength(2000)] public string? Cause { get; set; }
    [MaxLength(2000)] public string? Prevention { get; set; }
    public DateOnly? DueOn { get; set; }
    [MaxLength(2000)] public string? EffectivenessNote { get; set; }
    public bool Done { get; set; }
}
