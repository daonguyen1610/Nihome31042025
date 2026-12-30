namespace NihomeBackend.Models;

public enum HseFineStatus { Proposed, PendingApproval, Approved, Disputed, Cancelled, Rejected }

public sealed class HseFine : IConcurrencyTracked
{
    public int Id { get; set; }
    public int HseViolationId { get; set; }
    public HseViolation HseViolation { get; set; } = null!;
    public int ContractId { get; set; }
    public Contract Contract { get; set; } = null!;
    public int VendorId { get; set; }
    public string Currency { get; set; } = string.Empty;
    public string PenaltyClause { get; set; } = string.Empty;
    public string DeductionClause { get; set; } = string.Empty;
    public decimal MaximumAmount { get; set; }
    public decimal Amount { get; set; }
    public long EvidenceDocumentId { get; set; }
    public int ProposedByUserId { get; set; }
    public HseFineStatus Status { get; set; }
    public int? ApproverUserId { get; set; }
    public string? ApprovalRule { get; set; }
    public string? StepName { get; set; }
    public DateTime? SubmittedAt { get; set; }
    public DateTime? ApprovedAt { get; set; }
    public DateOnly? NotifiedOn { get; set; }
    public DateOnly? ReplyDueOn { get; set; }
    public long? ConsentDocumentId { get; set; }
    public decimal? ResolvedAmount { get; set; }
    public int DisputeRound { get; set; }
    public DateTime UpdatedAt { get; set; }
    public byte[] RowVersion { get; set; } = [];
    public List<HseFineEvent> Events { get; set; } = [];
}

public enum HseFineAction
{
    Propose,
    Submit,
    Approve,
    Reject,
    Cancel,
    Notify,
    Consent,
    Dispute,
    Resolve,
    Collect,
    Allocate,
    Reverse
}

public sealed class HseFineEvent
{
    public int Id { get; set; }
    public int HseFineId { get; set; }
    public HseFine HseFine { get; set; } = null!;
    public HseFineAction Action { get; set; }
    public int UserId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public string? Reason { get; set; }
    public long? DocumentId { get; set; }
    public decimal? Amount { get; set; }
    public int? PaymentRequestId { get; set; }
    public PaymentRequest? PaymentRequest { get; set; }
    public int? RevisionNumber { get; set; }
    public int DisputeRound { get; set; }
    public decimal? PaymentAmount { get; set; }
    /// <summary>Money date of a separate collection or its reversal (007 FR-050a); null before that rule.</summary>
    public DateOnly? BookedOn { get; set; }
    public string? Reference { get; set; }
    public decimal? ExchangeRateToVnd { get; set; }
}
