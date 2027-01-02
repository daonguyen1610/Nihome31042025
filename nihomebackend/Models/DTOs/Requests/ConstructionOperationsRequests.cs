using System.ComponentModel.DataAnnotations;
using NihomeBackend.Models;

namespace NihomeBackend.Models.DTOs.Requests;

public sealed class ConstructionPreparationChangeRequest
{
    [Required] public UpsertConstructionPreparationRequest Preparation { get; set; } = null!;
    public string? Reason { get; set; }
    public int? VariationOrderId { get; set; }
    public string? PreviewToken { get; set; }
}

public sealed class UpsertConstructionPreparationRequest : IConcurrencyRequest
{
    [Required, MaxLength(500)] public string WbsBaselineReference { get; set; } = string.Empty;
    [Required, MaxLength(500)] public string ScheduleBaselineReference { get; set; } = string.Empty;
    [Required, MaxLength(500)] public string SCurveBaselineReference { get; set; } = string.Empty;
    [Required, MaxLength(500)] public string BchOrganizationReference { get; set; } = string.Empty;
    [Required, MaxLength(500)] public string ResourcePlanReference { get; set; } = string.Empty;
    [Required, MaxLength(500)] public string BudgetBaselineReference { get; set; } = string.Empty;
    [Range(1, long.MaxValue)] public long? WbsBaselineDocumentId { get; set; }
    [Range(1, long.MaxValue)] public long? ScheduleBaselineDocumentId { get; set; }
    [Range(1, long.MaxValue)] public long? SCurveBaselineDocumentId { get; set; }
    [Range(1, long.MaxValue)] public long? BchOrganizationDocumentId { get; set; }
    [Range(1, long.MaxValue)] public long? ResourcePlanDocumentId { get; set; }
    [Range(1, long.MaxValue)] public long? BudgetBaselineDocumentId { get; set; }
    public bool BudgetBaselineLocked { get; set; }
    public bool SiteHandoverRequired { get; set; }
    public bool SiteHandoverComplete { get; set; }
    [Range(1, long.MaxValue)] public long? SiteHandoverDocumentId { get; set; }
    public bool MethodStatementRequired { get; set; }
    public bool MethodStatementApproved { get; set; }
    [Range(1, long.MaxValue)] public long? MethodStatementDocumentId { get; set; }
    public bool HsePlanRequired { get; set; }
    public bool HsePlanApproved { get; set; }
    [Range(1, long.MaxValue)] public long? HsePlanDocumentId { get; set; }
    [Range(1, long.MaxValue)] public long? QualityPlanDocumentId { get; set; }
    public string? RowVersion { get; set; }
}

public sealed class UpsertConstructionResourceRequest : IConcurrencyRequest
{
    [Required] public ConstructionResourceType Type { get; set; }
    public Guid? ProjectScheduleNodeId { get; set; }
    [Required, MaxLength(100)] public string WbsCode { get; set; } = string.Empty;
    [Required] public DateTime? NeedByDate { get; set; }
    [Required, MinLength(1), MaxLength(50)] public List<ConstructionResourceLineRequest> Lines { get; set; } = [];
    [Required, MaxLength(2000)] public string Reason { get; set; } = string.Empty;
    [Range(1, int.MaxValue)] public int? ResponsibleSiteUserId { get; set; }
    [Range(1, int.MaxValue)] public int? AssignedProcurementUserId { get; set; }
    public string? RowVersion { get; set; }
}

public sealed class ConstructionResourceLineRequest
{
    [Range(1, int.MaxValue)] public int? Id { get; set; }
    [Range(1, int.MaxValue)] public int? ProjectBoqLineId { get; set; }
    [Range(typeof(decimal), "0.000001", "999999999999.999999")] public decimal Quantity { get; set; }
    [Required, MaxLength(50)] public string Unit { get; set; } = string.Empty;
    [MaxLength(300)] public string? Location { get; set; }
    [MaxLength(2000)] public string? Note { get; set; }
    [Range(0, int.MaxValue)] public int SortOrder { get; set; }
}

/// <summary>The site commander (CHT) checks a QA/QC dossier. A reason is needed to return it.</summary>
public sealed class QaQcSiteCheckRequest : IConcurrencyRequest
{
    public bool Approved { get; set; }
    [MaxLength(2000)] public string? Reason { get; set; }
    public string? RowVersion { get; set; }
}

/// <summary>The day the owner or supervision consultant was invited, as yyyy-MM-dd.</summary>
public sealed class QaQcOwnerInviteRequest : IConcurrencyRequest
{
    [Required] public string InvitedDate { get; set; } = string.Empty;
    public string? RowVersion { get; set; }
}

/// <summary>The owner's answer. An acceptance needs the signed minutes, a rejection needs a reason.</summary>
public sealed class QaQcOwnerResultRequest : IConcurrencyRequest
{
    public bool Accepted { get; set; }
    [Required] public string ResultDate { get; set; } = string.Empty;
    [MaxLength(2000)] public string? Comment { get; set; }
    public long? SignedDocumentId { get; set; }
    public string? RowVersion { get; set; }
}

public sealed class CmDecisionRequest : IConcurrencyRequest
{
    public bool Approved { get; set; }
    [Required, MaxLength(2000)] public string Reason { get; set; } = string.Empty;
    public string? RowVersion { get; set; }
}

public sealed class CreateQaQcTemplateRequest
{
    [Required, MaxLength(60)] public string Code { get; set; } = string.Empty;
    [Required, MaxLength(200)] public string NameVi { get; set; } = string.Empty;
    [MaxLength(200)] public string Name { get; set; } = string.Empty;
    [MaxLength(200)] public string NameZh { get; set; } = string.Empty;
    [MaxLength(200)] public string NameJa { get; set; } = string.Empty;
    [Required, MaxLength(20000)] public string SchemaJson { get; set; } = "{}";
}

public sealed class AddRequiredQaQcTemplatesRequest
{
    [Required, MinLength(1), MaxLength(100)]
    public List<int> TemplateIds { get; set; } = [];
}

public sealed class CreateQaQcDossierRequest : IConcurrencyRequest
{
    [Range(1, int.MaxValue)] public int TemplateId { get; set; }
    public Guid? ProjectScheduleNodeId { get; set; }
    [Required, MaxLength(100)] public string WbsCode { get; set; } = string.Empty;
    [Required, MaxLength(300)] public string Title { get; set; } = string.Empty;
    [Range(1, int.MaxValue)] public int? IfcReleaseId { get; set; }
    [Required, MaxLength(20000)] public string ChecklistResultsJson { get; set; } = "[]";
    [MaxLength(100)] public List<long> EvidenceDocumentIds { get; set; } = [];
    [MaxLength(100)] public List<QaQcEvidenceRequest> Evidence { get; set; } = [];
    public string? RowVersion { get; set; }
}

public sealed class QaQcEvidenceRequest
{
    [Range(1, long.MaxValue)] public long ProjectDocumentId { get; set; }
    [Required] public QaQcEvidenceType EvidenceType { get; set; }
}

public sealed class SubmitConstructionQsRequest : IConcurrencyRequest
{
    public string? RowVersion { get; set; }
    [Required, MinLength(2), MaxLength(2)] public List<int> ApproverUserIds { get; set; } = [];
}

public sealed class QsOwnerDispatchRequest : IConcurrencyRequest
{
    public string? RowVersion { get; set; }
    [Required, MaxLength(2000)] public string Note { get; set; } = "";
}

public sealed class QsReasonRequest : IConcurrencyRequest
{
    public string? RowVersion { get; set; }
    // Length is checked by the service, which answers with QS_NOTE_REQUIRED.
    public string Reason { get; set; } = "";
}

public sealed class CreateConstructionQsBatchRequest : IConcurrencyRequest
{
    [Required] public ConstructionQsDirection Direction { get; set; }
    [Range(1, int.MaxValue)] public int ContractId { get; set; }
    public Guid? ProjectScheduleNodeId { get; set; }
    [Required, MaxLength(100)] public string WbsCode { get; set; } = string.Empty;
    [Required] public DateTime? PeriodFrom { get; set; }
    [Required] public DateTime? PeriodTo { get; set; }
    [Range(1, int.MaxValue)] public int? ProjectBoqRevisionId { get; set; }
    [Range(1, int.MaxValue)] public int? ContractAppendixId { get; set; }
    [Range(1, int.MaxValue)] public int? ContractPaymentMilestoneId { get; set; }
    [Range(typeof(decimal), "0.01", "999999999999999.99")] public decimal CertifiedAmount { get; set; }
    [Required, MaxLength(2000)] public string Description { get; set; } = string.Empty;
    [Required, MinLength(1), MaxLength(500)] public List<ConstructionQsBatchLineRequest> Lines { get; set; } = [];
    [MaxLength(100)] public List<long> EvidenceDocumentIds { get; set; } = [];
    [Range(1, int.MaxValue)] public int? SupersedesBatchId { get; set; }
    [Range(1, int.MaxValue)] public int? ReversesBatchId { get; set; }
    public string? RowVersion { get; set; }
}

public sealed class ConstructionQsBatchLineRequest
{
    [Required, MaxLength(80)] public string ItemCode { get; set; } = string.Empty;
    [Required, MaxLength(500)] public string Description { get; set; } = string.Empty;
    [Required, MaxLength(50)] public string Unit { get; set; } = string.Empty;
    [Range(typeof(decimal), "0.000001", "999999999999.999999")] public decimal Quantity { get; set; }
    [Range(typeof(decimal), "0", "999999999999.9999")] public decimal UnitPrice { get; set; }
}
