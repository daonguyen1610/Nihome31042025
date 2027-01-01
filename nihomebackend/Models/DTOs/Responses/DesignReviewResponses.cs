namespace NihomeBackend.Models.DTOs.Responses;

public sealed record StageFileResponse(long Id, string Sha256, string Name);
public sealed record StageMissingResponse(string Kind, string Code, int? RecordId, int? RevisionId, string Label, long? DocumentId = null);
public sealed record StageSkippedDrawingResponse(int Id, string DrawingCode, string Name, int RevisionNumber, string Reason);
public sealed record StageOpenReviewResponse(int Id, string Stage, string Status);
public sealed record StageReusableReviewResponse(int Id, long ClientAcceptanceDocumentId);
public sealed record StageConceptOptionResponse(int Id, string Name, int? LatestRevisionId, int? LatestRevisionNumber);
public sealed record StageDiscardedOptionResponse(int Id, string Name);
public sealed record CompleteDesignStagePreview(
    string Stage, string CurrentStage, int? SelectedConceptOptionId, int? ConceptRevisionId,
    IReadOnlyList<StageConceptOptionResponse> ConceptOptions, IReadOnlyList<StageDiscardedOptionResponse> DiscardedOptions,
    IReadOnlyList<StageFileResponse> Files, IReadOnlyList<StageMissingResponse> MissingItems,
    IReadOnlyList<StageSkippedDrawingResponse> SkippedDrawings, StageOpenReviewResponse? OpenReview,
    StageReusableReviewResponse? ReusableReview, bool CanEdit, bool CanFinalize,
    IReadOnlyList<string> DesignLeadNames, int? LatestNonDraftReviewId);

public sealed record CompletedStageReviewResponse(int Id, string Stage, string Status, int RevisionNumber);
public sealed record CompleteDesignStageResult(CompletedStageReviewResponse Review, string CurrentStage, bool ReusedReview);

public sealed class DesignReviewResponse
{
    public int Id { get; set; }
    public int DesignProjectId { get; set; }
    public string Stage { get; set; } = string.Empty;
    public int RevisionNumber { get; set; }
    public int? ConceptRevisionId { get; set; }
    public int? ConceptOptionId { get; set; }
    public long? ClientAcceptanceDocumentId { get; set; }
    public string? ClientAcceptanceSignedBy { get; set; }
    public DateTime? ClientAcceptanceSignedAt { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public int DesignManagerUserId { get; set; }
    public string? DesignManagerName { get; set; }
    public string? InternalSummary { get; set; }
    public DateTime? InternalSubmittedAt { get; set; }
    public string? InternalReturnReason { get; set; }
    public DateTime? InternalReturnedAt { get; set; }
    public DateTime? ClientSubmittedAt { get; set; }
    public string? ClientDecisionNote { get; set; }
    public string? ClientDecisionSpeaker { get; set; }
    public string? ClientDecisionChannel { get; set; }
    public DateOnly? ClientDecisionStatedOn { get; set; }
    public string? ClientDecisionEvidenceSource { get; set; }
    public DateTime? ClientDecidedAt { get; set; }
    public bool CanManage { get; set; }
    public bool CanComment { get; set; }
    public List<DesignReviewRecipientResponse> Recipients { get; set; } = new();
    public List<DesignReviewCommentResponse> Comments { get; set; } = new();
    public List<long> ProjectDocumentIds { get; set; } = new();
    public List<DesignReviewDocumentResponse> Documents { get; set; } = new();
    public string RowVersion { get; set; } = string.Empty;
}

public sealed class DesignReviewDocumentResponse
{
    public long ProjectDocumentId { get; set; }
    public string OriginalFileName { get; set; } = string.Empty;
    public string SourceEntityType { get; set; } = string.Empty;
    public long SourceRecordId { get; set; }
    public string Sha256 { get; set; } = string.Empty;
}

public sealed class DesignReviewRecipientResponse
{
    public int UserId { get; set; }
    public string Name { get; set; } = string.Empty;
    /// <summary>Set on recipient candidates so the screen can hide people who cannot get the review email (FR-042).</summary>
    public string? Email { get; set; }
    public string RoleCode { get; set; } = string.Empty;
    public string RoleName { get; set; } = string.Empty;
    public string? RoleLabelKey { get; set; }
    public int? DepartmentId { get; set; }
    public string? DepartmentLabelKey { get; set; }
}

public sealed class DesignReviewCommentResponse
{
    public long Id { get; set; }
    public long? ProjectDocumentId { get; set; }
    public int AuthorUserId { get; set; }
    public string AuthorName { get; set; } = string.Empty;
    public string Body { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
}
