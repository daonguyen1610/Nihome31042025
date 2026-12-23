namespace NihomeBackend.Models;

/// <summary>
/// An approver who is away hands their approvals to a colleague of the same role for a date range
/// (Bộ quy trình NICON, "Ủy quyền khi vắng mặt"). Dates are company-local days, both inclusive.
/// </summary>
public class ApprovalDelegation
{
    public int Id { get; set; }
    public int DelegatorUserId { get; set; }
    public ApplicationUser DelegatorUser { get; set; } = null!;
    public int DelegateUserId { get; set; }
    public ApplicationUser DelegateUser { get; set; } = null!;
    public DateOnly StartDate { get; set; }
    public DateOnly EndDate { get; set; }

    /// <summary>
    /// Comma-separated sources (<c>PendingApprovalSources</c>) the delegate may act on.
    /// Null means every approval source; handling complaint tickets must be named.
    /// </summary>
    public string? Sources { get; set; }

    public string Reason { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public int CreatedByUserId { get; set; }
    public ApplicationUser CreatedByUser { get; set; } = null!;
    public DateTime? RevokedAt { get; set; }
    public int? RevokedByUserId { get; set; }
    public ApplicationUser? RevokedByUser { get; set; }
    public List<ApprovalDelegationUse> Uses { get; set; } = new();
}

/// <summary>One decision a delegate made on behalf of the delegator, saved with the decision.</summary>
public class ApprovalDelegationUse
{
    public long Id { get; set; }
    public int ApprovalDelegationId { get; set; }
    public ApprovalDelegation ApprovalDelegation { get; set; } = null!;

    /// <summary>The approval source, as in <c>PendingApprovalSources</c>.</summary>
    public string Source { get; set; } = string.Empty;

    /// <summary>The id the decide endpoint names (the record, or the work package for a finance review).</summary>
    public int RecordId { get; set; }

    /// <summary>The decide action: <c>approve</c>, <c>reject</c>, <c>return</c> or <c>confirm</c>.</summary>
    public string Action { get; set; } = string.Empty;

    /// <summary>The record's business code when it was decided, so the delegation page names it without an id.</summary>
    public string? RecordCode { get; set; }

    /// <summary>The record's title when it was decided.</summary>
    public string? RecordTitle { get; set; }

    /// <summary>Host-relative link to the record's page.</summary>
    public string? LinkUrl { get; set; }

    public DateTime DecidedAt { get; set; } = DateTime.UtcNow;
}
