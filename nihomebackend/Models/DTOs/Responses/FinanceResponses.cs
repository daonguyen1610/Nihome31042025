using System.Text.Json.Serialization;

namespace NihomeBackend.Models.DTOs.Responses;

public sealed record SitePaymentProjectOption(int Id, string Code, string Name);

public sealed class PaymentRequestResponse
{
    /// <summary>The weekly run that took the current revision; null before any run (or for older approvals).</summary>
    public int? BatchId { get; set; }
    public string? BatchCode { get; set; }
    public DateOnly? BatchPayDate { get; set; }
    public int Id { get; set; }
    public int CreatedByUserId { get; set; }
    public bool IsSiteRequest { get; set; }
    public string Code { get; set; } = string.Empty;
    public int ContractId { get; set; }
    public string ContractNumber { get; set; } = string.Empty;
    public int VendorId { get; set; }
    public string VendorName { get; set; } = string.Empty;
    public int? ContractPaymentMilestoneId { get; set; }
    public int? ConstructionQsBatchId { get; set; }
    public string? ConstructionQsCode { get; set; }
    /// <summary>FR-052: the contract needs a QS batch or a reason.</summary>
    public bool RequiresQs { get; set; }
    public string? NoQsReason { get; set; }
    public IReadOnlyList<string> PendingQsCodes { get; set; } = [];
    public string SupplierInvoiceNumber { get; set; } = string.Empty;
    public DateOnly InvoiceDate { get; set; }
    public decimal InvoiceAmount { get; set; }
    public decimal FineDeduction { get; set; }
    public bool FineRecheckRequired { get; set; }
    /// <summary>What the accountant's check would take off at most; set while the request is being checked.</summary>
    public decimal EligibleFineAmount { get; set; }
    public decimal EligibleRefundAmount { get; set; }
    public decimal FineRefund { get; set; }
    public decimal NetAmount => InvoiceAmount - FineDeduction;
    public string? FineReductionReason { get; set; }
    public string Currency { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public int RevisionNumber { get; set; }
    public List<PaymentRequestRevisionResponse> Revisions { get; set; } = [];
    public DateTime ReceivedAt { get; set; }
    public DateTime? ValidatedAt { get; set; }
    public int AssignedAccountantUserId { get; set; }
    public string? AssignedAccountantName { get; set; }
    public DateTime? SubmittedAt { get; set; }
    public int? SubmittedByUserId { get; set; }
    public DateTime? ApprovedAt { get; set; }
    public int? ApprovedByUserId { get; set; }
    public DateTime? PaidAt { get; set; }
    public decimal? ExchangeRateToVnd { get; set; }
    public DateOnly? ReversedOn { get; set; }
    public int? ReversedByUserId { get; set; }
    public DateTime? ReversedAt { get; set; }
    public string? ReversalReason { get; set; }
    public int? PaidByUserId { get; set; }
    public DateTime? RejectedAt { get; set; }
    public DateTime? CancelledAt { get; set; }
    public string? DecisionReason { get; set; }
    public string RowVersion { get; set; } = string.Empty;
    public List<PaymentAttachmentResponse> Attachments { get; set; } = [];
    public List<PaymentRequestEventResponse> Events { get; set; } = [];
}

public sealed class PaymentRequestRevisionResponse
{
    public int RevisionNumber { get; set; }
    public string Status { get; set; } = string.Empty;
    public int ContractId { get; set; }
    public int VendorId { get; set; }
    public int? ContractPaymentMilestoneId { get; set; }
    public int? ConstructionQsBatchId { get; set; }
    public string SupplierInvoiceNumber { get; set; } = string.Empty;
    public DateOnly InvoiceDate { get; set; }
    public decimal InvoiceAmount { get; set; }
    public decimal FineDeduction { get; set; }
    public decimal NetAmount => InvoiceAmount - FineDeduction;
    public string? FineReductionReason { get; set; }
    public string Currency { get; set; } = string.Empty;
    public DateTime ReceivedAt { get; set; }
    public int AssignedAccountantUserId { get; set; }
    public DateTime? SubmittedAt { get; set; }
    public int? SubmittedByUserId { get; set; }
    public DateTime? ValidatedAt { get; set; }
    public int? ValidatedByUserId { get; set; }
    public DateTime? ApprovedAt { get; set; }
    public int? ApprovedByUserId { get; set; }
    public DateTime? RejectedAt { get; set; }
    public string? DecisionReason { get; set; }
    public int CapturedByUserId { get; set; }
    public DateTime CapturedAt { get; set; }
    public string RevisionReason { get; set; } = string.Empty;
    public List<PaymentAttachmentResponse> Attachments { get; set; } = [];
}

public sealed class PaymentRequestEventResponse
{
    public long Id { get; set; }
    public string? FromStatus { get; set; }
    public string ToStatus { get; set; } = string.Empty;
    public string? Reason { get; set; }
    public int ChangedByUserId { get; set; }
    public string? ChangedByName { get; set; }
    public DateTime ChangedAt { get; set; }
}

public sealed class PaymentAttachmentResponse
{
    public int Id { get; set; }
    public long? ProjectDocumentId { get; set; }
    public string FileName { get; set; } = string.Empty;
    public string FilePath { get; set; } = string.Empty;
}

public sealed class AccountingPeriodResponse
{
    public int Id { get; set; }
    public int Year { get; set; }
    public int Month { get; set; }
    public DateTime PeriodStartUtc { get; set; }
    public DateTime PeriodEndUtc { get; set; }
    public string Status { get; set; } = string.Empty;
    public DateTime? ClosingAt { get; set; }
    public DateTime? ClosedAt { get; set; }
    public string? CloseReason { get; set; }
    public string RowVersion { get; set; } = string.Empty;
}

public sealed class AccountingCorrectionResponse
{
    public int Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public int OperationalProjectId { get; set; }
    public string ProjectName { get; set; } = string.Empty;
    public int AccountingPeriodId { get; set; }
    public string PeriodLabel { get; set; } = string.Empty;
    public string SourceEntityType { get; set; } = string.Empty;
    public int SourceEntityId { get; set; }
    public string ReasonCode { get; set; } = string.Empty;
    public decimal OriginalValue { get; set; }
    public decimal CorrectedValue { get; set; }
    public string Currency { get; set; } = string.Empty;
    public string? Note { get; set; }
    public int ResponsibleAccountantUserId { get; set; }
    public string? ResponsibleAccountantName { get; set; }
    public string Status { get; set; } = string.Empty;
    public int RecordedByUserId { get; set; }
    public int? SubmittedByUserId { get; set; }
    public DateTime? SubmittedAt { get; set; }
    public DateTime? ApprovedAt { get; set; }
    public DateTime? RejectedAt { get; set; }
    public string? DecisionReason { get; set; }
    public int? ReversalOfCorrectionId { get; set; }
    public DateTime? ReversedAt { get; set; }
    public string RowVersion { get; set; } = string.Empty;
}

public sealed class FinanceWorkspaceResponse
{
    public List<PaymentRequestResponse> PaymentRequests { get; set; } = [];
    public List<AccountingPeriodResponse> Periods { get; set; } = [];
    public List<AccountingCorrectionResponse> Corrections { get; set; } = [];
}
// Only identities needed to prepare a payment; no general contract/user data.
public sealed record PaymentReferencesResponse(
    IReadOnlyList<PaymentContractOption> Contracts,
    IReadOnlyList<PaymentVendorOption> Vendors,
    IReadOnlyList<PaymentAccountantOption> Accountants,
    IReadOnlyList<PaymentQsOption> QsBatches)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<PaymentPendingQsOption>? PendingQs { get; init; }
}
public sealed record PaymentContractOption(int Id, string ContractNumber, int VendorId,
    string VendorName, bool RequiresQs, IReadOnlyList<PaymentMilestoneOption> PaymentMilestones);
public sealed record PaymentMilestoneOption(int Id, int Order, string Name);
public sealed record PaymentQsOption(int Id, int ContractId, string Code, decimal CertifiedAmount);
public sealed record PaymentPendingQsOption(int Id, int ContractId, string Code, string Status);
public sealed record PaymentVendorOption(int Id, string VendorCode, string CompanyName);
public sealed record PaymentAccountantOption(int Id, string? FullName,
    string RoleCode = "", string RoleName = "", string? RoleLabelKey = null,
    int? DepartmentId = null, string? DepartmentLabelKey = null);

public static class PaymentBatchStatuses
{
    public const string AwaitingApproval = "AwaitingApproval";
    public const string AwaitingPayment = "AwaitingPayment";
    public const string Completed = "Completed";
}

public sealed record PaymentBatchBoardResponse(PaymentBatchOpenRunResponse OpenRun,
    IReadOnlyList<PaymentBatchSummaryResponse> Batches);

/// <summary>The run not yet locked: what would go into it now.</summary>
/// <param name="BlockedByQs">Codes left out of the run: the linked QS is no longer valid or the project is cancelled.</param>
public sealed record PaymentBatchOpenRunResponse(DateOnly CutoffDate, DateTime CutoffAt, DateOnly PayDate, bool CutoffPassed,
    bool CanSubmit, int LaterCount, IReadOnlyList<PaymentBatchItemResponse> Items,
    IReadOnlyList<PaymentBatchTotalResponse> Totals, IReadOnlyList<PaymentBatchProjectTotalResponse> ProjectTotals,
    IReadOnlyList<string> BlockedByQs);

public sealed record PaymentBatchSummaryResponse(int Id, string Code, DateOnly CutoffDate, DateOnly PayDate, string Status,
    string ApproverName, int ItemCount, IReadOnlyList<PaymentBatchTotalResponse> Totals);

public sealed record PaymentBatchResponse(int Id, string Code, DateOnly CutoffDate, DateOnly PayDate, string Status,
    string SubmittedByName, DateTime SubmittedAt, int ApproverUserId, string ApproverName, bool CanReassign, string RowVersion,
    IReadOnlyList<PaymentBatchItemResponse> Items, IReadOnlyList<PaymentBatchTotalResponse> Totals,
    IReadOnlyList<PaymentBatchProjectTotalResponse> ProjectTotals);

/// <summary>Money on the same contract paid the other way: with a QS batch for a line without one, and the reverse.</summary>
public sealed record PaymentOtherBasisTotal(string Currency, decimal Amount);

/// <summary>FR-052. Absent for a supply contract and for a line whose request has been revised since.</summary>
public sealed record PaymentLineQs(string? Code, string? NoQsReason, IReadOnlyList<string> PendingCodes,
    IReadOnlyList<PaymentOtherBasisTotal> OtherBasisTotals);

/// <summary>Decision is Pending, Approved, Returned or Withdrawn (revised before anyone decided it).</summary>
public sealed record PaymentBatchItemResponse(int Id, int PaymentRequestId, string Code, string VendorName, string ProjectCode,
    string ProjectName, string ContractNumber, string SupplierInvoiceNumber, decimal Amount, string Currency, string Decision,
    string? DecisionReason, string? DecidedByName, string PaymentStatus, string PaymentRowVersion, bool CanDecide, bool CanPay, PaymentLineQs? Qs = null)
{
    /// <summary>Opens the budget position of the contract (007-finance FR-072).</summary>
    public int ContractId { get; init; }
}

public sealed record PaymentBatchTotalResponse(string Currency, decimal Amount, decimal ApprovedAmount);

public sealed record PaymentBatchProjectTotalResponse(string ProjectCode, string ProjectName, string Currency, decimal Amount,
    decimal ApprovedAmount);

public sealed record PaymentBatchApproverResponse(int Id, string Name, string? RoleLabelKey, string? RoleName,
    int? DepartmentId, string? DepartmentLabelKey, string? Email);
