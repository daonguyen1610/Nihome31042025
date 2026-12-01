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
    [Range(1, int.MaxValue)] public int AssignedToUserId { get; set; }
}

/// <summary>An answer, a follow-up question, or closing the RFI.</summary>
public sealed class RfiMessageRequest : IConcurrencyRequest
{
    [MaxLength(4000)] public string? Text { get; set; }
    public string? RowVersion { get; set; }
}
