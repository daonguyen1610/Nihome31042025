using System.ComponentModel.DataAnnotations;

namespace NihomeBackend.Models.DTOs.Requests;

public sealed class ScheduleExtensionUpsertRequest : IConcurrencyRequest
{
    [Range(1, int.MaxValue)] public int ConstructionTaskId { get; set; }
    [Range(1, 365)] public int ExtraDays { get; set; }
    [Required, MaxLength(20)] public string Cause { get; set; } = string.Empty;
    [Required, StringLength(4000, MinimumLength = 10)] public string Explanation { get; set; } = string.Empty;
    [MaxLength(20)] public List<long> EvidenceDocumentIds { get; set; } = [];
    public string? RowVersion { get; set; }
}

public sealed class ScheduleExtensionDecisionRequest : IConcurrencyRequest
{
    public bool Approved { get; set; }
    /// <summary>Required when the request is returned.</summary>
    [MaxLength(1000)] public string? Note { get; set; }
    public string? RowVersion { get; set; }
}
