using System.ComponentModel.DataAnnotations;

namespace NihomeBackend.Models.DTOs.Requests;

public sealed class ComplaintCreateRequest
{
    [Range(1, int.MaxValue)] public int OperationalProjectId { get; set; }
    [Required, MaxLength(20)] public string Kind { get; set; } = string.Empty;
    [Required, StringLength(4000, MinimumLength = 10)] public string Content { get; set; } = string.Empty;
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
    [Required, StringLength(4000, MinimumLength = 3)] public string Note { get; set; } = string.Empty;
    public string? RowVersion { get; set; }
}

public sealed class ComplaintCloseRequest : IConcurrencyRequest
{
    [MaxLength(2000)] public string? CustomerConfirmationNote { get; set; }
    public DateOnly? CustomerConfirmedOn { get; set; }
    public bool? IsJustified { get; set; }
    public string? RowVersion { get; set; }
}

public sealed class ComplaintReopenRequest : IConcurrencyRequest
{
    [Required, StringLength(1000, MinimumLength = 3)] public string Reason { get; set; } = string.Empty;
    public string? RowVersion { get; set; }
}

public sealed class ComplaintImprovementRequest
{
    [MaxLength(2000)] public string? Cause { get; set; }
    [MaxLength(2000)] public string? Prevention { get; set; }
    public bool Done { get; set; }
}
