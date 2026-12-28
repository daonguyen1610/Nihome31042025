namespace NihomeBackend.Models;

/// <summary>
/// Phiếu khiếu nại và bảo hành (NICON PH-12, Q-06, QT-07 bước 1 đến 3). Any employee records what the
/// customer said; whoever holds the assign permission picks a handler; the handler answers, closes
/// the ticket once the customer confirmed, and a justified complaint gets an improvement record.
/// </summary>
public sealed class ProjectComplaint : IConcurrencyTracked
{
    public int Id { get; set; }
    public int OperationalProjectId { get; set; }
    public OperationalProject OperationalProject { get; set; } = null!;
    /// <summary>Sequential number within the project (KN-01, KN-02…).</summary>
    public int Number { get; set; }
    public ComplaintKind Kind { get; set; }
    public string Content { get; set; } = string.Empty;
    public DateOnly ReceivedOn { get; set; }
    /// <summary>Company-calendar days from receipt to filing, fixed when the ticket is filed (FR-095).</summary>
    public int? LateEntryDays { get; set; }
    public ComplaintStatus Status { get; set; } = ComplaintStatus.New;
    public int CreatedByUserId { get; set; }
    public ApplicationUser CreatedBy { get; set; } = null!;
    public int? AssigneeUserId { get; set; }
    public ApplicationUser? Assignee { get; set; }
    public ComplaintResolutionMode? ResolutionMode { get; set; }
    public string? ResolutionNote { get; set; }
    public string? CustomerConfirmationNote { get; set; }
    public DateOnly? CustomerConfirmedOn { get; set; }
    public bool? IsJustified { get; set; }
    public DateTime? ClosedAt { get; set; }
    /// <summary>Handling deadline of the open round; null when ADMIN set none for the kind (#748).</summary>
    public DateOnly? DueOn { get; set; }
    /// <summary>When the one overdue reminder of the open round was sent; a reopening clears it.</summary>
    public DateTime? OverdueReminderSentAt { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public byte[] RowVersion { get; set; } = [];
    public List<ProjectComplaintFile> Files { get; set; } = [];
    public List<ProjectComplaintEvent> Events { get; set; } = [];
    public ProjectComplaintImprovement? Improvement { get; set; }
}

public sealed class ProjectComplaintFile
{
    public int Id { get; set; }
    public int ComplaintId { get; set; }
    public ProjectComplaint Complaint { get; set; } = null!;
    public ComplaintFileKind Kind { get; set; }
    public string Path { get; set; } = string.Empty;
    public string OriginalFileName { get; set; } = string.Empty;
    public string ContentType { get; set; } = string.Empty;
    public long FileSize { get; set; }
    public int UploadedByUserId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>One line of the ticket's history: who did what, when, and why.</summary>
public sealed class ProjectComplaintEvent
{
    public int Id { get; set; }
    public int ComplaintId { get; set; }
    public ProjectComplaint Complaint { get; set; } = null!;
    public ComplaintStatus FromStatus { get; set; }
    public ComplaintStatus ToStatus { get; set; }
    public int ActorUserId { get; set; }
    public ApplicationUser Actor { get; set; } = null!;
    public string? Note { get; set; }
    /// <summary>The handling deadline in force after this step, so a reopening keeps the old one on record.</summary>
    public DateOnly? DueOn { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>The improvement task of a justified complaint (QT-12): cause, prevention, owner, due date and the check that it worked.</summary>
public sealed class ProjectComplaintImprovement
{
    public int Id { get; set; }
    public int ComplaintId { get; set; }
    public ProjectComplaint Complaint { get; set; } = null!;
    public int OwnerUserId { get; set; }
    public ApplicationUser Owner { get; set; } = null!;
    public string? Cause { get; set; }
    public string? Prevention { get; set; }
    public DateOnly? DueOn { get; set; }
    public string? EffectivenessNote { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? DoneAt { get; set; }
}

public enum ComplaintKind { Complaint = 0, Warranty = 1 }

public enum ComplaintStatus { New = 0, Assigned = 1, InProgress = 2, Closed = 3 }

public enum ComplaintResolutionMode { WrittenReply = 0, FixPlan = 1 }

public enum ComplaintFileKind { Photo = 0, CustomerConfirmation = 1 }
/// <summary>Which step of a complaint a work task carries: the fix plan the handler hands out, or the improvement.</summary>
public enum ComplaintTaskStep { FixPlan = 0, Improvement = 1 }
