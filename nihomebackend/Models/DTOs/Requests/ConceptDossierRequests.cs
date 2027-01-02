using System.ComponentModel.DataAnnotations;

namespace NihomeBackend.Models.DTOs.Requests;

public sealed class CreateConceptRevisionRequest
{
    [Required, MaxLength(60)] public string ReasonCode { get; set; } = string.Empty;
}

public sealed class AddConceptArtifactRequest
{
    [Range(1, long.MaxValue)] public long ProjectDocumentId { get; set; }
    [Required, MaxLength(30)] public string Kind { get; set; } = string.Empty;
    [MaxLength(80)] public string? FloorLabel { get; set; }
}

public sealed class WaiveConceptChecklistRequest
{
    [Required, MaxLength(30)] public string Kind { get; set; } = string.Empty;
    [Required, MaxLength(1000)] public string Reason { get; set; } = string.Empty;
}

public sealed class RespondConceptFeedbackRequest
{
    [Required, MaxLength(4000)] public string Response { get; set; } = string.Empty;
    [Required, MaxLength(2000)] public string Outcome { get; set; } = string.Empty;
}
