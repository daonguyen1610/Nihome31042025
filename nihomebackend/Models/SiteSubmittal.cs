namespace NihomeBackend.Models;

/// <summary>
/// One row of the site register of shop drawing submittals (NICON PH-07, form TC-M04): a drawing
/// BCH must submit to the owner or the supervision consultant, or one they issued themselves.
/// Not the Design department's detailed drawing (<c>ShopDrawing</c>). Dates are date-only.
/// </summary>
public sealed class SiteSubmittal : IConcurrencyTracked
{
    public int Id { get; set; }
    public int OperationalProjectId { get; set; }
    public OperationalProject OperationalProject { get; set; } = null!;
    /// <summary>NICON sequence within the project (1, 2, 3…), the "Số" column of TC-M04.</summary>
    public int Number { get; set; }
    /// <summary>Công tác the drawing is for.</summary>
    public string WorkItem { get; set; } = string.Empty;
    public SiteSubmittalSource Source { get; set; }
    /// <summary>Ngày khởi công theo tiến độ hợp đồng. Optional.</summary>
    public DateTime? ContractStartDate { get; set; }
    /// <summary>Ngày trình theo kế hoạch. Required for NICON and subcontractor rows, empty when the owner or consultant issued the drawing.</summary>
    public DateTime? PlannedSubmitDate { get; set; }
    /// <summary>Ngày trình thực tế of the latest submission.</summary>
    public DateTime? ActualSubmitDate { get; set; }
    /// <summary>Ngày yêu cầu xét duyệt, entered with each submission.</summary>
    public DateTime? ApprovalRequiredDate { get; set; }
    /// <summary>Ngày xét duyệt thực tế; cleared when the row is submitted again. For an issued drawing, the day it was received.</summary>
    public DateTime? ActualApprovalDate { get; set; }
    public string? Note { get; set; }
    public SiteSubmittalStatus Status { get; set; } = SiteSubmittalStatus.Planned;
    public int ResponsibleUserId { get; set; }
    public ApplicationUser ResponsibleUser { get; set; } = null!;
    public string? CancelReason { get; set; }
    public DateTime? CancelledAt { get; set; }
    public int? CancelledByUserId { get; set; }
    public int CreatedByUserId { get; set; }
    public ApplicationUser CreatedBy { get; set; } = null!;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public byte[] RowVersion { get; set; } = [];
    public List<SiteSubmittalSubmission> Submissions { get; set; } = [];
}

/// <summary>
/// One round of a row: a submission to the owner or consultant, or the receipt of a drawing they
/// issued. Keeps its own file, opinion, approved copy, recipients and recall, so a later round
/// never overwrites an earlier one.
/// </summary>
public sealed class SiteSubmittalSubmission
{
    public int Id { get; set; }
    public int SiteSubmittalId { get; set; }
    public SiteSubmittal SiteSubmittal { get; set; } = null!;
    /// <summary>1, 2, 3… within the row.</summary>
    public int Round { get; set; }
    public SiteSubmittalKind Kind { get; set; }
    /// <summary>Ngày trình, or the day the issued drawing was received.</summary>
    public DateTime SubmittedDate { get; set; }
    /// <summary>Nơi nhận (CĐT or tư vấn giám sát); for an issued drawing, who issued it.</summary>
    public string Recipient { get; set; } = string.Empty;
    public string FilePath { get; set; } = string.Empty;
    public string FileName { get; set; } = string.Empty;
    public long FileSize { get; set; }
    public string? ContentType { get; set; }
    /// <summary>Ý kiến of the owner or consultant when changes are requested.</summary>
    public string? ReviewComment { get; set; }
    public DateTime? ReviewedAt { get; set; }
    /// <summary>The copy confirmed by the owner or consultant, required to approve a submission.</summary>
    public string? ApprovedFilePath { get; set; }
    public string? ApprovedFileName { get; set; }
    public long? ApprovedFileSize { get; set; }
    public string? ApprovedContentType { get; set; }
    public DateTime? RecalledAt { get; set; }
    public int? RecalledByUserId { get; set; }
    public string? RecallReason { get; set; }
    public int RecordedByUserId { get; set; }
    public ApplicationUser RecordedBy { get; set; } = null!;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public List<SiteSubmittalRecipient> Recipients { get; set; } = [];
}

/// <summary>A project member this round was distributed to.</summary>
public sealed class SiteSubmittalRecipient
{
    public int Id { get; set; }
    public int SiteSubmittalSubmissionId { get; set; }
    public SiteSubmittalSubmission Submission { get; set; } = null!;
    public int UserId { get; set; }
    public ApplicationUser User { get; set; } = null!;
    public DateTime DistributedAt { get; set; } = DateTime.UtcNow;
    public int DistributedByUserId { get; set; }
}

public enum SiteSubmittalSource
{
    Nicon = 0,
    Owner = 1,
    Consultant = 2,
    Subcontractor = 3,
}

public enum SiteSubmittalStatus
{
    Planned = 0,
    Submitted = 1,
    ChangesRequested = 2,
    Approved = 3,
    Distributed = 4,
    Recalled = 5,
    Cancelled = 6,
}

public enum SiteSubmittalKind
{
    Submitted = 0,
    Issued = 1,
}
