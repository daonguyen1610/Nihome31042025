using System.ComponentModel.DataAnnotations;

namespace NihomeBackend.Models.DTOs.Requests;

public sealed class RfiCreateRequest
{
    [Required, MaxLength(200)] public string IssuingUnit { get; set; } = string.Empty;
    [MaxLength(100)] public string? IssuerReference { get; set; }
    [Required, MaxLength(300)] public string WorkItem { get; set; } = string.Empty;
    [Required, MaxLength(300)] public string Subject { get; set; } = string.Empty;
    [Required, MaxLength(4000)] public string Question { get; set; } = string.Empty;
    /// <summary>Calendar day the information is needed, in the ADMIN time zone.</summary>
    public DateTime RequiredBy { get; set; }
    /// <summary>A project member who answers; ignored when <see cref="RouteToDesignHead"/> is set.</summary>
    [Range(0, int.MaxValue)] public int AssignedToUserId { get; set; }
    /// <summary>Send to the design department head, who assigns someone (no designer in the team yet).</summary>
    public bool RouteToDesignHead { get; set; }
}

public sealed class RfiAssignRequest : IConcurrencyRequest
{
    [Range(1, int.MaxValue)] public int UserId { get; set; }
    public string? RowVersion { get; set; }
}

/// <summary>An answer, a follow-up question, or closing the RFI.</summary>
public sealed class RfiMessageRequest : IConcurrencyRequest
{
    [MaxLength(4000)] public string? Text { get; set; }
    public string? RowVersion { get; set; }
}
