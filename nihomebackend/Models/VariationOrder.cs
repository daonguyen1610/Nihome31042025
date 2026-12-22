namespace NihomeBackend.Models;

/// <summary>
/// Phát sinh (VO, NICON PH-05 / M-10): a change against the signed contract or design raised on
/// site. CHT/QS prepare it on the current approved BOQ, Phòng CM checks it, then the PM approves
/// when its value is within limit B (Cấu hình) and BGĐ above it. Approval creates a new approved BOQ
/// revision, which lifts the BOQ limit that blocks material requests, and, when the client pays,
/// a contract appendix sent for contract approval.
/// </summary>
public sealed class VariationOrder : IConcurrencyTracked
{
    public int Id { get; set; }
    public int OperationalProjectId { get; set; }
    public OperationalProject OperationalProject { get; set; } = null!;
    /// <summary>Signed customer contract the appendix amends.</summary>
    public int ContractId { get; set; }
    public Contract Contract { get; set; } = null!;
    /// <summary>Sequential number within the project (VO-01, VO-02…).</summary>
    public int Number { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Reason { get; set; } = string.Empty;
    /// <summary>
    /// QT-05 step 10: only a VO that changes the price with the client gets a contract appendix,
    /// which then follows the contract approval. Internal causes (design or tender BOQ errors,
    /// site conditions) still update the BOQ but not the contract.
    /// </summary>
    public bool ChangesContractPrice { get; set; } = true;
    public VariationOrderStatus Status { get; set; } = VariationOrderStatus.Draft;
    /// <summary>Approved BOQ revision the quantities change; approval is refused once a newer one exists.</summary>
    public int SourceBoqRevisionId { get; set; }
    public ProjectBoqRevision SourceBoqRevision { get; set; } = null!;
    /// <summary>Sum of the line amounts in VND before VAT; negative for a reduction.</summary>
    public decimal TotalAmount { get; set; }

    public int PreparedByUserId { get; set; }
    public ApplicationUser PreparedBy { get; set; } = null!;
    public DateTime? SubmittedAt { get; set; }
    public int? CheckedByUserId { get; set; }
    public ApplicationUser? CheckedBy { get; set; }
    public DateTime? CheckedAt { get; set; }
    /// <summary>Set when Phòng CM checks: the value exceeds limit B, so only BGĐ approves.</summary>
    public bool RequiresBoardApproval { get; set; }
    /// <summary>Limit B in force when Phòng CM checked; null when none was configured.</summary>
    public decimal? ApprovalLimit { get; set; }
    public int? ApprovedByUserId { get; set; }
    public ApplicationUser? ApprovedBy { get; set; }
    public DateTime? ApprovedAt { get; set; }
    public int? ReturnedByUserId { get; set; }
    public DateTime? ReturnedAt { get; set; }
    /// <summary>Why the checker or approver sent it back (required by the NICON approval matrix).</summary>
    public string? ReturnReason { get; set; }
    public int? ContractAppendixId { get; set; }
    public ContractAppendix? ContractAppendix { get; set; }
    public int? ResultBoqRevisionId { get; set; }
    public ProjectBoqRevision? ResultBoqRevision { get; set; }

    // The client's (chủ đầu tư) confirmation of a price-changing VO opens its quantity for upstream QS (#743).
    public DateOnly? ClientConfirmedOn { get; set; }
    public long? ClientConfirmationDocumentId { get; set; }
    public ProjectDocument? ClientConfirmationDocument { get; set; }
    public int? ClientConfirmedByUserId { get; set; }
    public ApplicationUser? ClientConfirmedBy { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public byte[] RowVersion { get; set; } = [];
    public List<VariationOrderLine> Lines { get; set; } = [];
}

/// <summary>One quantity change: an existing BOQ item, or a new item added by the VO.</summary>
public sealed class VariationOrderLine
{
    public int Id { get; set; }
    public int VariationOrderId { get; set; }
    public VariationOrder VariationOrder { get; set; } = null!;
    /// <summary>Line of the source BOQ revision; null for a new item.</summary>
    public int? ProjectBoqLineId { get; set; }
    public ProjectBoqLine? ProjectBoqLine { get; set; }
    public string ItemCode { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Unit { get; set; } = string.Empty;
    /// <summary>Added (positive) or removed (negative) quantity.</summary>
    public decimal QuantityDelta { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal Amount { get; set; }
    public int SortOrder { get; set; }
}

public enum VariationOrderStatus
{
    Draft = 0,
    /// <summary>Waiting for Phòng CM to check.</summary>
    Submitted = 1,
    /// <summary>Checked by Phòng CM; waiting for the PM or BGĐ.</summary>
    Checked = 2,
    Approved = 3,
    /// <summary>Sent back with a reason; the preparer edits and submits again.</summary>
    Returned = 4,
}
