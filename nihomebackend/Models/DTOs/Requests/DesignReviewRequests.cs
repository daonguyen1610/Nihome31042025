using System.ComponentModel.DataAnnotations;

namespace NihomeBackend.Models.DTOs.Requests;

public sealed class CreateDesignReviewRequest
{
    [Required, MaxLength(30)] public string Stage { get; set; } = string.Empty;
    [Required, MaxLength(300)] public string Title { get; set; } = string.Empty;
    public List<int> RecipientUserIds { get; set; } = new();
    public List<int> RecipientDepartmentRoleGroupIds { get; set; } = new();
    [MinLength(1)] public List<long> ProjectDocumentIds { get; set; } = new();
    public int? ConceptRevisionId { get; set; }
}

public sealed class SubmitDesignReviewRequest
{
    [Required] public string? RowVersion { get; set; }
}

public sealed class AddDesignReviewCommentRequest
{
    [Required, MaxLength(4000)] public string Body { get; set; } = string.Empty;
    public long? ProjectDocumentId { get; set; }
}

public sealed class ConsolidateDesignReviewRequest
{
    [Required, MaxLength(4000)] public string InternalSummary { get; set; } = string.Empty;
    [Required] public string? RowVersion { get; set; }
}

public sealed class ReturnDesignReviewRequest
{
    [Required, MaxLength(4000)] public string Reason { get; set; } = string.Empty;
    [Required] public string? RowVersion { get; set; }
}

public class RecordDesignClientDecisionRequest
{
    public string? Decision { get; set; }
    public string? Note { get; set; }
    public string? ClientDecisionSpeaker { get; set; }
    public string? ClientDecisionChannel { get; set; }
    public string? ClientDecisionStatedOn { get; set; }
    public string? ClientDecisionEvidenceSource { get; set; }
    public long? ClientAcceptanceDocumentId { get; set; }
    public string? ClientAcceptanceSignedBy { get; set; }
    public DateOnly? ClientAcceptanceSignedOn { get; set; }
    public DateTime? ClientAcceptanceSignedAt { get; set; }
    public string? RowVersion { get; set; }
}

public sealed record CompleteDesignStageFile(long Id, string Sha256);

public sealed class CompleteDesignStageRequest : RecordDesignClientDecisionRequest
{
    public string? Stage { get; set; }
    public int? ConceptRevisionId { get; set; }
    public int? LatestNonDraftReviewId { get; set; }
    public List<CompleteDesignStageFile> Files { get; set; } = [];
    public string? Reason { get; set; }
}
