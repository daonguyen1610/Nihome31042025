using NihomeBackend.Models;

namespace NihomeBackend.Models.DTOs.Responses;

public sealed record ConstructionPreparationResponse(
    int Id, int OperationalProjectId, int Version, ConstructionPreparationStatus Status,
    string WbsBaselineReference, string ScheduleBaselineReference, string SCurveBaselineReference,
    string BchOrganizationReference, string ResourcePlanReference, string BudgetBaselineReference,
    long? WbsBaselineDocumentId, long? ScheduleBaselineDocumentId, long? SCurveBaselineDocumentId,
    long? BchOrganizationDocumentId, long? ResourcePlanDocumentId, long? BudgetBaselineDocumentId,
    bool BudgetBaselineLocked,
    bool SiteHandoverRequired, bool SiteHandoverComplete, bool MethodStatementRequired,
    bool MethodStatementApproved, bool HsePlanRequired, bool HsePlanApproved,
    long? SiteHandoverDocumentId, long? MethodStatementDocumentId, long? HsePlanDocumentId, long? QualityPlanDocumentId,
    IReadOnlyList<string> MissingConditions, string? ReadinessSnapshotJson, string RowVersion,
    IReadOnlyList<ConstructionBlockingPermitResponse> BlockingPermits);

/// <summary>A permit that stops construction start; <see cref="Reason"/> is NotIssued or Expired.</summary>
public sealed record ConstructionBlockingPermitResponse(
    int Id, string PermitTypeCode, PermitStatus Status, DateTime? ExpiresAt, string Reason, bool ExemptionPending = false);

public sealed record ConstructionResourceRequestResponse(
    int Id, string Code, ConstructionResourceType Type, ConstructionReviewStatus Status,
    string WbsCode, DateTime NeedByDate, IReadOnlyList<ConstructionResourceLineResponse> Lines, string Reason,
    int? ResponsibleSiteUserId, int? AssignedProcurementUserId,
    int CreatedByUserId, int LastEditedByUserId, string? CmDecisionReason,
    string? HandoffEntityType, long? HandoffEntityId, ConstructionHandoffStatus HandoffStatus,
    string RowVersion, int? ProcurementContractId = null, DateTime? SuppliedAt = null,
    int? SuppliedByUserId = null, long? SupplyDocumentId = null, Guid? ProjectScheduleNodeId = null,
    BoqUsageLevel? BoqUsageLevel = null, IReadOnlyList<MaterialSampleWarning>? MaterialSampleWarnings = null,
    IReadOnlyList<QuoteApprovalStepResponse>? ApprovalSteps = null, decimal? SubmittedAmount = null,
    decimal? ApprovalLimit = null, bool SubmittedWithoutPrice = false, int? SubmittedByUserId = null,
    bool CanSiteCheck = false, bool CanReturnFromSiteCheck = false, bool CanWithdrawFromApproval = false,
    IReadOnlyList<ResourceApprovalHistoryItem>? ApprovalHistory = null,
    // #740: the excess of this request waits for a variation order; the source is the request it was split from.
    bool WaitingForVariation = false, string? WaitingSourceCode = null,
    ResourceRequestRecordInfo? Record = null,
    DateTime? ArchivedAt = null, int? ArchivedByUserId = null, string? ArchiveReason = null, DateTime? RestoreUntil = null,
    DateOnly? PlannedStart = null, DateOnly? PlannedEnd = null);

public sealed record ConstructionResourceLineResponse(
    int Id, int? ProjectBoqLineId, decimal Quantity, string Unit, string? Location, string? Note, int SortOrder,
    string? ItemCode = null, string? Description = null);


/// <summary>Names and dates the record page shows; a reviewer cannot read the pickers' user lists.</summary>
public sealed record ResourceRequestRecordInfo(
    DateTime CreatedAt, string? CreatedByName, DateTime? SubmittedAt, string? SubmittedByName,
    DateTime? CmReviewedAt, string? CmReviewedByName, string? SuppliedByName,
    string? ResponsibleSiteUserName, string? AssignedProcurementUserName, string? BoqLine);

public sealed record ConstructionResourceReferenceDataResponse(
    IReadOnlyList<ConstructionResourceBoqLineReferenceResponse> BoqLines,
    IReadOnlyList<ConstructionResourceUserReferenceResponse> SiteUsers,
    IReadOnlyList<ConstructionResourceUserReferenceResponse> ProcurementUsers);

public sealed record ConstructionResourceBoqLineReferenceResponse(
    int Id, string ItemCode, string Description, string Unit,
    decimal ApprovedQuantity, decimal RemainingQuantity, decimal IssuedQuantity = 0,
    string? Brand = null, bool? IsMaterial = null);

public sealed record ConstructionResourceUserReferenceResponse(int UserId, string UserName,
    string RoleCode = "", string RoleName = "", string? RoleLabelKey = null,
    int? DepartmentId = null, string? DepartmentLabelKey = null);

public sealed record QaQcTemplateResponse(int Id, string Code, int Version, string NameVi,
    string Name, string NameZh, string NameJa, string SchemaJson, bool IsPublished, string RowVersion);

public sealed record QaQcDossierResponse(int Id, string Code, int TemplateId, int TemplateVersion,
    string TemplateSnapshotJson, int? IfcReleaseId, string ChecklistResultsJson, string WbsCode, string Title, QaQcDossierStatus Status,
    int CreatedByUserId, int LastEditedByUserId, IReadOnlyList<long> EvidenceDocumentIds, string? CmDecisionReason, string RowVersion,
    IReadOnlyList<QaQcEvidenceResponse> Evidence, Guid? ProjectScheduleNodeId = null,
    DateTime? OwnerInvitedDate = null, IReadOnlyList<QaQcReviewResponse>? Reviews = null,
    DateTime? ArchivedAt = null, int? ArchivedByUserId = null, string? ArchiveReason = null, DateTime? RestoreUntil = null);

public sealed record QaQcReviewResponse(int Id, QaQcReviewAction Action, int ActorUserId, string ActorName, DateTime At,
    DateTime? EventDate, string? Comment, long? SignedDocumentId);

public sealed record QaQcEvidenceResponse(long ProjectDocumentId, QaQcEvidenceType EvidenceType);

public sealed record ConstructionQsBatchResponse(int Id, string Code, ConstructionQsDirection Direction,
    ConstructionReviewStatus Status, int ContractId, string WbsCode, DateTime PeriodFrom, DateTime PeriodTo, int? ProjectBoqRevisionId,
    int? ContractAppendixId, int? ContractPaymentMilestoneId, decimal CertifiedAmount,
    string Description, int CreatedByUserId, int LastEditedByUserId, string? CmDecisionReason, int? SupersedesBatchId,
    int? ReversesBatchId, ConstructionQsAdjustmentKind AdjustmentKind,
    ConstructionQsRecordState RecordState, IReadOnlyList<ConstructionQsBatchLineResponse> Lines,
    IReadOnlyList<long> EvidenceDocumentIds, string RowVersion, Guid? ProjectScheduleNodeId = null,
    bool? BoqCheckAvailable = null, QsContractExcess? ContractExcess = null,
    DateTime? ArchivedAt = null, int? ArchivedByUserId = null, string? ArchiveReason = null, DateTime? RestoreUntil = null,
    IReadOnlyList<ResourceApprovalHistoryItem>? ApprovalHistory = null,
    string? CurrentApproverName = null, bool CanDecide = false, bool NeedsResubmission = false,
    bool LegacyApproval = false, string? UseBlock = null, bool OwnerDispatchRecorded = false,
    bool CanWithdraw = false, bool CanTakeOver = false);

/// <summary>A downstream QS past its purchase contract and approved appendices: a warning, never a block (#743).</summary>
/// <summary><paramref name="Settled"/>: the settlement value is the ceiling, so no appendix can raise it.</summary>
public sealed record QsContractExcess(decimal Amount, string Currency, IReadOnlyList<QsExcessLine> Lines, bool Settled);

public sealed record QsExcessLine(string ItemCode, string Unit, decimal Quantity, decimal Amount);

public sealed record ConstructionQsBatchLineResponse(int Id, string ItemCode, string Description,
    string Unit, decimal Quantity, decimal UnitPrice, decimal Amount, int SortOrder, decimal PendingVoQuantity = 0);

public sealed record ConstructionQsReferenceDataResponse(
    IReadOnlyList<ConstructionQsContractReferenceResponse> Contracts,
    IReadOnlyList<ConstructionQsBoqReferenceResponse> ApprovedBoqRevisions);

public sealed record ConstructionQsContractReferenceResponse(int Id, string ContractNumber,
    ContractDirection Direction, ContractStatus Status,
    IReadOnlyList<ConstructionQsMilestoneReferenceResponse> PaymentMilestones,
    IReadOnlyList<ConstructionQsAppendixReferenceResponse> ApprovedAppendices, string Currency);

public sealed record ConstructionQsMilestoneReferenceResponse(int Id, int Order, string Name,
    decimal Amount, PaymentMilestoneStatus Status);

public sealed record ConstructionQsAppendixReferenceResponse(int Id, int VoNumber, string Title);
public sealed record ConstructionQsBoqReferenceResponse(int Id, int RevisionNumber, string Currency);

/// <summary>One template on a Project's required list (005 FR-024).</summary>
public sealed record RequiredQaQcTemplateResponse(
    int Id, int QaQcTemplateId, string Code, int Version, string NameVi, string Name, string NameZh, string NameJa,
    string? SelectedByName, DateTime SelectedAt, string? ApprovedByName, DateTime? ApprovedAt,
    string? NotApplicableReason, string? NotApplicableRequestedByName, DateTime? NotApplicableRequestedAt,
    string? NotApplicableApprovedByName, DateTime? NotApplicableApprovedAt, bool HasApprovedDossier, string RowVersion);
