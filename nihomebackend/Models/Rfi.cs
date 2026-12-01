namespace NihomeBackend.Models;

/// <summary>
/// Yêu cầu cung cấp thông tin (RFI, NICON PH-08, register TC-M16). BCH raises it when the site
/// lacks technical information and names who answers (usually Thiết kế or the PM) and by when.
/// Every RFI gets NICON's own sequence number per project; the issuing unit's number is kept.
/// </summary>
public sealed class Rfi : IConcurrencyTracked
{
    public int Id { get; set; }
    public int OperationalProjectId { get; set; }
    public OperationalProject OperationalProject { get; set; } = null!;
    /// <summary>NICON sequence within the project (RFI-01, RFI-02…).</summary>
    public int Number { get; set; }
    /// <summary>Đơn vị phát hành: NICON's site team, a subcontractor, the owner…</summary>
    public string IssuingUnit { get; set; } = string.Empty;
    /// <summary>Số TT của đơn vị phát hành, when the RFI came from another unit.</summary>
    public string? IssuerReference { get; set; }
    /// <summary>Hạng mục the question is about.</summary>
    public string WorkItem { get; set; } = string.Empty;
    public string Subject { get; set; } = string.Empty;
    /// <summary>Ngày cần thông tin (date only).</summary>
    public DateTime RequiredBy { get; set; }
    public RfiStatus Status { get; set; } = RfiStatus.Open;
    public int RequestedByUserId { get; set; }
    public ApplicationUser RequestedBy { get; set; } = null!;
    /// <summary>Người thực hiện: the project member who answers.</summary>
    public int AssignedToUserId { get; set; }
    public ApplicationUser AssignedTo { get; set; } = null!;
    /// <summary>
    /// Góp ý v2 §7 câu 3: sent to Thiết kế without a named person, so it waits in the design
    /// department head's queue (<see cref="AssignedToUserId"/> is the head) until they assign someone.
    /// </summary>
    public bool AwaitingAssignment { get; set; }
    /// <summary>Ngày cung cấp thông tin: the latest answer.</summary>
    public DateTime? AnsweredAt { get; set; }
    public DateTime? ClosedAt { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public byte[] RowVersion { get; set; } = [];
    public List<RfiEntry> Entries { get; set; } = [];
}

/// <summary>One message of the RFI thread: the question, an answer or a follow-up question.</summary>
public sealed class RfiEntry
{
    public int Id { get; set; }
    public int RfiId { get; set; }
    public Rfi Rfi { get; set; } = null!;
    public RfiEntryKind Kind { get; set; }
    public string Text { get; set; } = string.Empty;
    public int UserId { get; set; }
    public ApplicationUser User { get; set; } = null!;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public enum RfiStatus
{
    /// <summary>Waiting for the answer.</summary>
    Open = 0,
    /// <summary>Answered; the requester closes it or asks again.</summary>
    Answered = 1,
    Closed = 2,
}

public enum RfiEntryKind
{
    Question = 0,
    Answer = 1,
    FollowUp = 2,
}
