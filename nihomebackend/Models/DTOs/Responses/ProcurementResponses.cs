using NihomeBackend.Models;

namespace NihomeBackend.Models.DTOs.Responses;

public sealed record ProcurementBuyerResponse(int UserId, string UserName, string? RoleCode, string? RoleName,
    string? RoleLabelKey, int? DepartmentId, string? DepartmentLabelKey);

public sealed class ProjectBoqRevisionListResponse
{
    public int Total { get; set; }
    public int Page { get; set; }
    public int PageSize { get; set; }
    public List<ProjectBoqRevisionListItemResponse> Items { get; set; } = [];
}

public sealed class ProjectBoqRevisionListItemResponse
{
    public int Id { get; set; }
    public int OperationalProjectId { get; set; }
    public int? UpstreamContractId { get; set; }
    public string? UpstreamContractNumber { get; set; }
    public int RevisionNumber { get; set; }
    public string Currency { get; set; } = string.Empty;
    public ProjectBoqRevisionStatus Status { get; set; }
    public decimal CostTotal { get; set; }
    public int LineCount { get; set; }
    // FR-045: unpriced lines on a template that allows sending them, else 0. The list shows the count.
    public int UnpricedConfirmCount { get; set; }
    public List<string> ItemCodes { get; set; } = [];
    public int PreparedByUserId { get; set; }
    public string? PreparedByName { get; set; }
    public DateTime? SubmittedAt { get; set; }
    public DateTime? ApprovedAt { get; set; }
    public DateTime? RejectedAt { get; set; }
    public bool IsFinal { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public string RowVersion { get; set; } = string.Empty;
}

/// <summary>
/// What the BOQ file itself holds: no usage, forecast, cost or approval data, which need
/// procurement control rights.
/// </summary>
public sealed record BoqLinesResponse(
    string Currency, List<ProjectBoqSheetResponse> Sheets, List<ProjectBoqLineResponse> Lines);

public sealed class ProjectBoqRevisionResponse
{
    public int Id { get; set; }
    /// <summary>Set on the detail read: whether the caller is the project's PM or BGĐ and did not prepare it.</summary>
    public bool CanDecide { get; set; }
    public int OperationalProjectId { get; set; }
    public int? UpstreamContractId { get; set; }
    public string? UpstreamContractNumber { get; set; }
    public int RevisionNumber { get; set; }
    public string Currency { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public int? SourceTenderEstimateRevisionId { get; set; }
    public int? SourceContractAppendixId { get; set; }
    public decimal CostTotal { get; set; }
    public int PreparedByUserId { get; set; }
    public string? PreparedByName { get; set; }
    public DateTime? SubmittedAt { get; set; }
    public int? SubmittedByUserId { get; set; }
    public DateTime? ApprovedAt { get; set; }
    public DateTime? RejectedAt { get; set; }
    public string? DecisionReason { get; set; }
    public bool IsFinal { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public string RowVersion { get; set; } = string.Empty;
    public string? TemplateCode { get; set; }
    public string? SourceFileName { get; set; }
    public bool HasWorkbook { get; set; }
    // FR-045: the template lets this BOQ be sent for approval with lines that have no unit price, after a confirmation.
    public bool AllowsUnpricedSubmit { get; set; }
    public int? SourceWorkPackageId { get; set; }
    public List<ProjectBoqSheetResponse> Sheets { get; set; } = [];
    public List<ProjectBoqLineResponse> Lines { get; set; } = [];
}

public sealed class ProjectBoqSheetResponse
{
    public string Name { get; set; } = string.Empty;
    public int ItemCount { get; set; }
    public int MissingPriceCount { get; set; }
    public decimal Total { get; set; }
}

public sealed record BoqForecastEntryResponse(
    int Id, decimal Quantity, decimal UsedQuantity, decimal ApprovedQuantity, string Unit,
    string RecordedByName, DateTime CreatedAt);

/// <summary>#740: the QS forecast of one line of the current approved BOQ.</summary>
public sealed record BoqLineForecastResponse(
    bool Applies, bool Due, decimal Used, decimal? Over, BoqForecastEntryResponse? Latest);

public sealed class ProjectBoqLineResponse
{
    public BoqUsageLevel? BoqUsageLevel { get; set; }
    public BoqLineForecastResponse? Forecast { get; set; }
    public int Id { get; set; }
    public string ItemCode { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Unit { get; set; } = string.Empty;
    public decimal ApprovedQuantity { get; set; }
    public decimal BudgetUnitPrice { get; set; }
    public decimal Amount { get; set; }
    public string? SheetName { get; set; }
    public int? SourceRow { get; set; }
    public string? Stt { get; set; }
    public string? GroupName { get; set; }
    public bool PriceMissing { get; set; }
    // The other columns of the 18-column template; null for lines of other templates.
    public BoqLineDetail? Detail { get; set; }
}

public class MaterialRequestResponse
{
    public bool FromSiteProposal { get; set; }
    public int? SiteProposalId { get; set; }
    public string? SiteProposalCode { get; set; }
    public int Id { get; set; }
    public int OperationalProjectId { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public IReadOnlyList<ResourceApprovalHistoryItem> ApprovalHistory { get; set; } = [];
    public int SiteRequesterUserId { get; set; }
    public string? SiteRequesterName { get; set; }
    public int ResponsibleSiteUserId { get; set; }
    public string? ResponsibleSiteUserName { get; set; }
    public int AssignedProcurementUserId { get; set; }
    public string? AssignedProcurementUserName { get; set; }
    public DateTime RequiredAt { get; set; }
    public string? Note { get; set; }
    public DateTime? SubmittedAt { get; set; }
    public int? SubmittedByUserId { get; set; }
    public string? SubmittedByName { get; set; }
    /// <summary>Requested quantity × BOQ unit price, summed over the lines (VND before VAT).</summary>
    public decimal RequestedAmount { get; set; }
    // FR-047: BOQ lines with no unit price add 0 to RequestedAmount; the page says how many.
    public int UnpricedLineCount { get; set; }
    public decimal? ApprovalLimit { get; set; }
    public bool RequiresBoardApproval { get; set; }
    public DateTime? ApprovedAt { get; set; }
    public int? ApprovedByUserId { get; set; }
    public string? ApprovedByName { get; set; }
    public DateTime? RejectedAt { get; set; }
    public int? RejectedByUserId { get; set; }
    public string? RejectedByName { get; set; }
    public DateTime? FulfilledAt { get; set; }
    public DateTime? CancelledAt { get; set; }
    public string? DecisionReason { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public string RowVersion { get; set; } = string.Empty;
    // #740: the excess of this request waits for a variation order; the source is the request it was split from.
    public bool WaitingForVariation { get; set; }
    public string? WaitingSourceCode { get; set; }
    public List<MaterialRequestLineResponse> Lines { get; set; } = [];
}

/// <summary>A line that exceeds the remaining BOQ quantity: what is sent now and what waits for a variation order.</summary>
public sealed record BoqExcessRow(int BoqLineId, string ItemCode, string Unit, decimal Requested, decimal Sent, decimal Waiting);

public sealed record ResourceApprovalHistoryItem(int UserId, string State, string? Reason, DateTime At,
    int? DaysLeft = null, int? RequiredDays = null, string? UserName = null);

public sealed class MaterialRequestDetailResponse : MaterialRequestResponse
{
    /// <summary>Whether the caller may decide: the project's PM (within limit A) or BGĐ, and not the requester.</summary>
    public bool CanDecide { get; set; }
    public bool CanSiteCheck { get; set; }
    public bool CanReturnFromSiteCheck { get; set; }
    public IReadOnlyList<QuoteApprovalStepResponse> ApprovalSteps { get; set; } = [];
    public string OperationalProjectCode { get; set; } = string.Empty;
    public string OperationalProjectName { get; set; } = string.Empty;
    public int CustomerId { get; set; }
    public string CustomerName { get; set; } = string.Empty;
    public List<MaterialRequestContractContextResponse> Contracts { get; set; } = [];
}

public sealed class MaterialRequestContractContextResponse
{
    public int Id { get; set; }
    public string ContractNumber { get; set; } = string.Empty;
    public string Direction { get; set; } = string.Empty;
    public string Type { get; set; } = string.Empty;
    public int? VendorId { get; set; }
    public string? VendorName { get; set; }
    public string Status { get; set; } = string.Empty;
}

public sealed class MaterialRequestListResponse
{
    public int Total { get; set; }
    public int Page { get; set; }
    public int PageSize { get; set; }
    public List<MaterialRequestResponse> Items { get; set; } = [];
    public MaterialRequestBoqContextResponse? CurrentApprovedBoq { get; set; }
}

public sealed class MaterialRequestBoqContextResponse
{
    public int RevisionId { get; set; }
    public int RevisionNumber { get; set; }
    public List<MaterialRequestBoqLineOptionResponse> Lines { get; set; } = [];
}

public sealed class MaterialRequestBoqLineOptionResponse
{
    public int Id { get; set; }
    public string ItemCode { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Unit { get; set; } = string.Empty;
    public decimal ApprovedQuantity { get; set; }
    public decimal RemainingQuantity { get; set; }
    public BoqUsageLevel BoqUsageLevel { get; set; }
}

public sealed class MaterialRequestLineResponse
{
    public string? SiteLocation { get; set; }
    public string? SiteNote { get; set; }
    public BoqUsageLevel? BoqUsageLevel { get; set; }
    public int Id { get; set; }
    public int ProjectBoqLineId { get; set; }
    public string ItemCode { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Unit { get; set; } = string.Empty;
    public decimal RequestedQuantity { get; set; }
    public decimal ReceivedQuantity { get; set; }
    public decimal BoqApprovedQuantity { get; set; }
    public decimal BoqRemainingQuantity { get; set; }
    /// <summary>Set when a material sample slip of this BOQ item is not approved yet. Only a warning.</summary>
    public List<MaterialSampleWarning> MaterialSampleWarnings { get; set; } = [];
}

public sealed class ContractLineResponse
{
    public int Id { get; set; }
    public int ContractId { get; set; }
    public string ContractNumber { get; set; } = string.Empty;
    public int ProjectBoqLineId { get; set; }
    public string ItemCode { get; set; } = string.Empty;
    public int ProcurementOwnerUserId { get; set; }
    public string? ProcurementOwnerName { get; set; }
    public decimal Quantity { get; set; }
    public decimal BudgetUnitPrice { get; set; }
    public decimal NegotiatedUnitPrice { get; set; }
    public string RowVersion { get; set; } = string.Empty;
}

public class WarehouseReceiptResponse
{
    public int Id { get; set; }
    public int OperationalProjectId { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public int? ReversalOfReceiptId { get; set; }
    public int? ReversalTransactionId { get; set; }
    public int ReceivedByUserId { get; set; }
    public string? ReceivedByName { get; set; }
    public DateTime InspectedAt { get; set; }
    public DateTime? PostedAt { get; set; }
    public int? PostedByUserId { get; set; }
    public string? PostedByName { get; set; }
    public string? ReversalReason { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public string RowVersion { get; set; } = string.Empty;
    public List<WarehouseReceiptLineResponse> Lines { get; set; } = [];
}

public sealed class WarehouseReceiptDetailResponse : WarehouseReceiptResponse
{
    public string OperationalProjectCode { get; set; } = string.Empty;
    public string OperationalProjectName { get; set; } = string.Empty;
    public int CustomerId { get; set; }
    public string CustomerName { get; set; } = string.Empty;
    public List<MaterialRequestContractContextResponse> Contracts { get; set; } = [];
}

public sealed class WarehouseReceiptLineResponse
{
    public int Id { get; set; }
    public int MaterialRequestLineId { get; set; }
    public int? ContractLineId { get; set; }
    public string MaterialRequestCode { get; set; } = string.Empty;
    public string ItemCode { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Unit { get; set; } = string.Empty;
    public decimal RequestedQuantity { get; set; }
    public decimal NetReceivedQuantity { get; set; }
    public string? ContractNumber { get; set; }
    public string? VendorName { get; set; }
    public decimal ReceivedQuantity { get; set; }
}

public class WarehouseIssueResponse
{
    public int Id { get; set; }
    public int OperationalProjectId { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public int? ReversalOfIssueId { get; set; }
    public int? ReversalTransactionId { get; set; }
    public int ResponsibleSiteUserId { get; set; }
    public string? ResponsibleSiteUserName { get; set; }
    public int IssuedByUserId { get; set; }
    public string? IssuedByName { get; set; }
    public DateTime IssuedAt { get; set; }
    public DateTime? PostedAt { get; set; }
    public int? PostedByUserId { get; set; }
    public string? PostedByName { get; set; }
    public string? WorkItemCode { get; set; }
    public string? ReversalReason { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public string RowVersion { get; set; } = string.Empty;
    public List<WarehouseIssueLineResponse> Lines { get; set; } = [];
}

public sealed class WarehouseIssueDetailResponse : WarehouseIssueResponse
{
    public string OperationalProjectCode { get; set; } = string.Empty;
    public string OperationalProjectName { get; set; } = string.Empty;
    public int CustomerId { get; set; }
    public string CustomerName { get; set; } = string.Empty;
    public List<MaterialRequestContractContextResponse> Contracts { get; set; } = [];
}

public sealed class WarehouseIssueLineResponse
{
    public int Id { get; set; }
    public int ProjectBoqLineId { get; set; }
    public string ItemCode { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Unit { get; set; } = string.Empty;
    public decimal BoqApprovedQuantity { get; set; }
    public decimal StockOnHand { get; set; }
    public decimal IssuedQuantity { get; set; }
}

public sealed class WarehouseTransactionListResponse
{
    public int Total { get; set; }
    public int Page { get; set; }
    public int PageSize { get; set; }
    public List<WarehouseTransactionListItemResponse> Items { get; set; } = [];
    public List<WarehouseStockItemResponse> Stock { get; set; } = [];
}

public sealed class WarehouseTransactionListItemResponse
{
    public int Id { get; set; }
    public int OperationalProjectId { get; set; }
    public string Type { get; set; } = string.Empty;
    public string Code { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public DateTime OccurredAt { get; set; }
    public DateTime? PostedAt { get; set; }
    public int ActorUserId { get; set; }
    public string? ActorName { get; set; }
    public int? ResponsibleUserId { get; set; }
    public string? ResponsibleUserName { get; set; }
    public string? WorkItemCode { get; set; }
    public int? ReversalOfId { get; set; }
    public string? ReversalReason { get; set; }
    public int LineCount { get; set; }
    public decimal TotalQuantity { get; set; }
    public List<string> ItemCodes { get; set; } = [];
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public string RowVersion { get; set; } = string.Empty;
}

public sealed class WarehouseStockItemResponse
{
    public int ProjectBoqLineId { get; set; }
    public string ItemCode { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Unit { get; set; } = string.Empty;
    public decimal BoqApprovedQuantity { get; set; }
    public decimal ReceivedQuantity { get; set; }
    public decimal IssuedQuantity { get; set; }
    public decimal OnHandQuantity { get; set; }
}

public sealed class VendorRatingResponse
{
    public int Id { get; set; }
    public int OperationalProjectId { get; set; }
    public int ContractId { get; set; }
    public string ContractNumber { get; set; } = string.Empty;
    public int VendorId { get; set; }
    public string VendorName { get; set; } = string.Empty;
    public int VersionNumber { get; set; }
    public string Status { get; set; } = string.Empty;
    public int ProcurementOwnerUserId { get; set; }
    public string? ProcurementOwnerName { get; set; }
    public decimal QualityScore { get; set; }
    public decimal ScheduleScore { get; set; }
    public decimal CostScore { get; set; }
    public decimal HseScore { get; set; }
    public decimal OverallScore { get; set; }
    public string? Comments { get; set; }
    public int PreparedByUserId { get; set; }
    public DateTime? SubmittedAt { get; set; }
    public DateTime? ApprovedAt { get; set; }
    public string? DecisionReason { get; set; }
    public int? SupersedesVendorRatingId { get; set; }
    public string RowVersion { get; set; } = string.Empty;
}

public sealed class ProcurementWorkspaceResponse
{
    public List<ProjectBoqRevisionResponse> BoqRevisions { get; set; } = [];
    public List<MaterialRequestResponse> MaterialRequests { get; set; } = [];
    public List<ContractLineResponse> ContractLines { get; set; } = [];
    public List<WarehouseReceiptResponse> Receipts { get; set; } = [];
    public List<WarehouseIssueResponse> Issues { get; set; } = [];
    public List<VendorRatingResponse> VendorRatings { get; set; } = [];
}
