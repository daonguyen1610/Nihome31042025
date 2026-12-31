namespace NihomeBackend.Models;

public sealed class ProjectBoqRevision : IConcurrencyTracked
{
    public int Id { get; set; }
    public int OperationalProjectId { get; set; }
    public OperationalProject OperationalProject { get; set; } = null!;
    public int? UpstreamContractId { get; set; }
    public Contract? UpstreamContract { get; set; }
    public int RevisionNumber { get; set; }
    public string Currency { get; set; } = "VND";
    public ProjectBoqRevisionStatus Status { get; set; } = ProjectBoqRevisionStatus.Draft;
    public int? SourceTenderEstimateRevisionId { get; set; }
    public TenderEstimateRevision? SourceTenderEstimateRevision { get; set; }
    public int? SourceContractAppendixId { get; set; }
    public ContractAppendix? SourceContractAppendix { get; set; }
    public decimal CostTotal { get; set; }
    public int PreparedByUserId { get; set; }
    public ApplicationUser PreparedBy { get; set; } = null!;
    public DateTime? SubmittedAt { get; set; }
    /// <summary>The approver the sender chose; only they decide the submitted BOQ.</summary>
    public int? ApprovalApproverUserId { get; set; }
    public ApplicationUser? ApprovalApprover { get; set; }
    public int? SubmittedByUserId { get; set; }
    public ApplicationUser? SubmittedBy { get; set; }
    /// <summary>NICON users copied when a work package BOQ was sent (at most 20); results copy them too.</summary>
    public string ApprovalCcUserIdsJson { get; set; } = "[]";
    public DateTime? ApprovedAt { get; set; }
    public int? ApprovedByUserId { get; set; }
    public ApplicationUser? ApprovedBy { get; set; }
    public DateTime? RejectedAt { get; set; }
    public int? RejectedByUserId { get; set; }
    public ApplicationUser? RejectedBy { get; set; }
    public string? DecisionReason { get; set; }
    public DateTime? SupersededAt { get; set; }
    public DateTime? FinalSelectedAt { get; set; }
    public string? TemplateCode { get; set; }
    // "Mẫu BOQ khác" (FR-004b): only the file is kept, no line is read. Computed, not stored.
    public const string KeptFileTemplateCode = "KHAC";
    public bool IsKeptFile => TemplateCode == KeptFileTemplateCode;
    public string? SourceFileName { get; set; }
    public string? SourceSha256 { get; set; }
    public string? SourceWorkbookPath { get; set; }
    // Uploaded in an input-price work package; submitted and decided there, not in Procurement control.
    public int? SourceWorkPackageId { get; set; }
    public DepartmentWorkPackage? SourceWorkPackage { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public byte[] RowVersion { get; set; } = [];
    public List<ProjectBoqLine> Lines { get; set; } = [];
    public List<ProjectBoqSheet> Sheets { get; set; } = [];
}

// One worksheet of an uploaded BOQ, kept so every sheet stays visible even with no filled lines.
public sealed class ProjectBoqSheet
{
    public int Id { get; set; }
    public int ProjectBoqRevisionId { get; set; }
    public ProjectBoqRevision ProjectBoqRevision { get; set; } = null!;
    public string Name { get; set; } = string.Empty;
    public int ItemCount { get; set; }
    public int MissingPriceCount { get; set; }
    public decimal Total { get; set; }
    public int SortOrder { get; set; }
}

/// <summary>#740: what the site QS says is still needed to finish a BOQ item. Rows are only added.</summary>
public sealed class ProjectBoqForecast
{
    public int Id { get; set; }
    public int OperationalProjectId { get; set; }
    public OperationalProject OperationalProject { get; set; } = null!;
    public string ItemCode { get; set; } = string.Empty;
    public string Unit { get; set; } = string.Empty;
    public decimal Quantity { get; set; }
    public decimal UsedQuantity { get; set; }
    public decimal ApprovedQuantity { get; set; }
    public int RecordedByUserId { get; set; }
    public ApplicationUser RecordedBy { get; set; } = null!;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public sealed class ProjectBoqLine
{
    public int Id { get; set; }
    public int ProjectBoqRevisionId { get; set; }
    public ProjectBoqRevision ProjectBoqRevision { get; set; } = null!;
    public string ItemCode { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Unit { get; set; } = string.Empty;
    public decimal ApprovedQuantity { get; set; }
    public decimal BudgetUnitPrice { get; set; }
    public decimal Amount { get; set; }
    public int SortOrder { get; set; }
    public string? SheetName { get; set; }
    public int? SourceRow { get; set; }
    public string? Stt { get; set; }
    public string? GroupName { get; set; }
    public bool PriceMissing { get; set; }

    // The other columns of the 18-column BMA template, kept as in the file (FR-044). All null for lines of
    // other templates; Detail reads them back as one value so the field list lives in this class only.
    public string? CustomerCode { get; set; }
    public string? Brand { get; set; }
    public string? Note { get; set; }
    public string? WorkCode { get; set; }
    public bool? IsMaterial { get; set; }
    public decimal? MaterialUnitPrice { get; set; }
    public decimal? LabourUnitPrice { get; set; }
    public decimal? MaterialAmount { get; set; }
    public decimal? LabourAmount { get; set; }
    public decimal? PlannedMaterial { get; set; }
    public decimal? PlannedLabour { get; set; }
    public decimal? PlannedMachine { get; set; }

    public BoqLineDetail? Detail => IsMaterial is null ? null : new(
        CustomerCode, Brand, Note, WorkCode, IsMaterial.Value, MaterialUnitPrice, LabourUnitPrice,
        MaterialAmount, LabourAmount, PlannedMaterial, PlannedLabour, PlannedMachine);

    public void ApplyDetail(BoqLineDetail? detail)
    {
        CustomerCode = detail?.CustomerCode;
        Brand = detail?.Brand;
        Note = detail?.Note;
        WorkCode = detail?.WorkCode;
        IsMaterial = detail?.IsMaterial;
        MaterialUnitPrice = detail?.MaterialUnitPrice;
        LabourUnitPrice = detail?.LabourUnitPrice;
        MaterialAmount = detail?.MaterialAmount;
        LabourAmount = detail?.LabourAmount;
        PlannedMaterial = detail?.PlannedMaterial;
        PlannedLabour = detail?.PlannedLabour;
        PlannedMachine = detail?.PlannedMachine;
    }
}

/// <summary>The BMA columns beyond the main ones. IsMaterial is false when the cell is empty.</summary>
public sealed record BoqLineDetail(
    string? CustomerCode, string? Brand, string? Note, string? WorkCode, bool IsMaterial,
    decimal? MaterialUnitPrice, decimal? LabourUnitPrice, decimal? MaterialAmount, decimal? LabourAmount,
    decimal? PlannedMaterial, decimal? PlannedLabour, decimal? PlannedMachine);

public enum BoqUsageLevel { Normal, Yellow, Orange, Red }

public sealed class MaterialRequest : IConcurrencyTracked
{
    public int Id { get; set; }
    public int OperationalProjectId { get; set; }
    public OperationalProject OperationalProject { get; set; } = null!;
    public string Code { get; set; } = string.Empty;
    public MaterialRequestStatus Status { get; set; } = MaterialRequestStatus.Draft;
    public int SiteRequesterUserId { get; set; }
    public ApplicationUser SiteRequester { get; set; } = null!;
    public int ResponsibleSiteUserId { get; set; }
    public ApplicationUser ResponsibleSiteUser { get; set; } = null!;
    public int AssignedProcurementUserId { get; set; }
    public ApplicationUser AssignedProcurementUser { get; set; } = null!;
    public DateTime RequiredAt { get; set; }
    public string? Note { get; set; }
    public DateTime? SubmittedAt { get; set; }
    /// <summary>Limit A when the request was sent; null when none was set.</summary>
    public decimal? ApprovalLimit { get; set; }
    /// <summary>The request was above limit A, or no limit was set, when sent, so only BGĐ decides it.</summary>
    public bool RequiresBoardApproval { get; set; }
    public string? ApprovalStepsJson { get; set; }
    public string? ApprovalHistoryJson { get; set; }
    public decimal? SubmittedAmount { get; set; }
    public DateTime? ApprovedAt { get; set; }
    public int? ApprovedByUserId { get; set; }
    public ApplicationUser? ApprovedBy { get; set; }
    public DateTime? RejectedAt { get; set; }
    public int? RejectedByUserId { get; set; }
    public ApplicationUser? RejectedBy { get; set; }
    public DateTime? FulfilledAt { get; set; }
    public DateTime? CancelledAt { get; set; }
    public string? DecisionReason { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public byte[] RowVersion { get; set; } = [];
    public List<MaterialRequestLine> Lines { get; set; } = [];
}

public sealed class MaterialRequestLine
{
    public int Id { get; set; }
    public int MaterialRequestId { get; set; }
    public MaterialRequest MaterialRequest { get; set; } = null!;
    public int ProjectBoqLineId { get; set; }
    public ProjectBoqLine ProjectBoqLine { get; set; } = null!;
    public decimal RequestedQuantity { get; set; }
    public int SortOrder { get; set; }
}

public sealed class ContractLine : IConcurrencyTracked
{
    public int Id { get; set; }
    public int ContractId { get; set; }
    public Contract Contract { get; set; } = null!;
    public int ProjectBoqLineId { get; set; }
    public ProjectBoqLine ProjectBoqLine { get; set; } = null!;
    public int ProcurementOwnerUserId { get; set; }
    public ApplicationUser ProcurementOwner { get; set; } = null!;
    public decimal Quantity { get; set; }
    public decimal NegotiatedUnitPrice { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public byte[] RowVersion { get; set; } = [];
}

public sealed class WarehouseReceipt : IConcurrencyTracked
{
    public int Id { get; set; }
    public int OperationalProjectId { get; set; }
    public OperationalProject OperationalProject { get; set; } = null!;
    public string Code { get; set; } = string.Empty;
    public WarehouseLedgerStatus Status { get; set; } = WarehouseLedgerStatus.Draft;
    public int? ReversalOfReceiptId { get; set; }
    public WarehouseReceipt? ReversalOfReceipt { get; set; }
    public int ReceivedByUserId { get; set; }
    public ApplicationUser ReceivedBy { get; set; } = null!;
    public DateTime InspectedAt { get; set; }
    public DateTime? PostedAt { get; set; }
    public int? PostedByUserId { get; set; }
    public ApplicationUser? PostedBy { get; set; }
    public string? ReversalReason { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public byte[] RowVersion { get; set; } = [];
    public List<WarehouseReceiptLine> Lines { get; set; } = [];
}

public sealed class WarehouseReceiptLine
{
    public int Id { get; set; }
    public int WarehouseReceiptId { get; set; }
    public WarehouseReceipt WarehouseReceipt { get; set; } = null!;
    public int MaterialRequestLineId { get; set; }
    public MaterialRequestLine MaterialRequestLine { get; set; } = null!;
    public int? ContractLineId { get; set; }
    public ContractLine? ContractLine { get; set; }
    public decimal ReceivedQuantity { get; set; }
}

public sealed class WarehouseIssue : IConcurrencyTracked
{
    public int Id { get; set; }
    public int OperationalProjectId { get; set; }
    public OperationalProject OperationalProject { get; set; } = null!;
    public string Code { get; set; } = string.Empty;
    public WarehouseLedgerStatus Status { get; set; } = WarehouseLedgerStatus.Draft;
    public int? ReversalOfIssueId { get; set; }
    public WarehouseIssue? ReversalOfIssue { get; set; }
    public int ResponsibleSiteUserId { get; set; }
    public ApplicationUser ResponsibleSiteUser { get; set; } = null!;
    public int IssuedByUserId { get; set; }
    public ApplicationUser IssuedBy { get; set; } = null!;
    public DateTime IssuedAt { get; set; }
    public DateTime? PostedAt { get; set; }
    public int? PostedByUserId { get; set; }
    public ApplicationUser? PostedBy { get; set; }
    public string? WorkItemCode { get; set; }
    public string? ReversalReason { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public byte[] RowVersion { get; set; } = [];
    public List<WarehouseIssueLine> Lines { get; set; } = [];
}

public sealed class WarehouseIssueLine
{
    public int Id { get; set; }
    public int WarehouseIssueId { get; set; }
    public WarehouseIssue WarehouseIssue { get; set; } = null!;
    public int ProjectBoqLineId { get; set; }
    public ProjectBoqLine ProjectBoqLine { get; set; } = null!;
    public decimal IssuedQuantity { get; set; }
}

public sealed class VendorRating : IConcurrencyTracked
{
    public int Id { get; set; }
    public int OperationalProjectId { get; set; }
    public OperationalProject OperationalProject { get; set; } = null!;
    public int ContractId { get; set; }
    public Contract Contract { get; set; } = null!;
    public int VendorId { get; set; }
    public Vendor Vendor { get; set; } = null!;
    public int VersionNumber { get; set; }
    public VendorRatingStatus Status { get; set; } = VendorRatingStatus.Draft;
    public int ProcurementOwnerUserId { get; set; }
    public ApplicationUser ProcurementOwner { get; set; } = null!;
    public decimal QualityScore { get; set; }
    public decimal ScheduleScore { get; set; }
    public decimal CostScore { get; set; }
    public decimal HseScore { get; set; }
    public decimal OverallScore { get; set; }
    public string? Comments { get; set; }
    public int PreparedByUserId { get; set; }
    public ApplicationUser PreparedBy { get; set; } = null!;
    public DateTime? SubmittedAt { get; set; }
    public DateTime? ApprovedAt { get; set; }
    public int? ApprovedByUserId { get; set; }
    public ApplicationUser? ApprovedBy { get; set; }
    public DateTime? RejectedAt { get; set; }
    public int? RejectedByUserId { get; set; }
    public ApplicationUser? RejectedBy { get; set; }
    public string? DecisionReason { get; set; }
    public int? SupersedesVendorRatingId { get; set; }
    public VendorRating? SupersedesVendorRating { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public byte[] RowVersion { get; set; } = [];
}

public enum ProjectBoqRevisionStatus
{
    Draft = 0,
    Submitted = 1,
    Approved = 2,
    Rejected = 3,
    // Approved tender BOQ with no signed contract: published, but never an MR/warehouse allowance.
    TenderApproved = 4,
}

public enum MaterialRequestStatus
{
    Draft = 0,
    Submitted = 1,
    Approved = 2,
    Rejected = 3,
    PartiallyFulfilled = 4,
    Fulfilled = 5,
    Cancelled = 6,
    PendingSiteCheck = 7,
    ReturnedForRevision = 8,
}

public enum WarehouseLedgerStatus
{
    Draft = 0,
    Posted = 1,
    Reversed = 2,
}

public enum VendorRatingStatus
{
    Draft = 0,
    Submitted = 1,
    Approved = 2,
    Rejected = 3,
    Superseded = 4,
}
