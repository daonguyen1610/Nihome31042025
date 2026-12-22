namespace NihomeBackend.Models;

/// <summary>The project gates after construction (NICON QT-06 bước 6 and QT-07 bước 6). Values are the gate numbers.</summary>
public enum ProjectClosureGateKind
{
    HandoverSettlement = 6,
    ProjectClose = 7,
}

public enum ProjectClosureGateStatus
{
    Pending = 0,
    Approved = 1,
    Rejected = 2,
}

/// <summary>
/// One request to pass a project gate. The project manager submits it and picks one approver who holds the
/// approve permission; the approver (or an active delegate) approves or returns it. Every request stays as a row,
/// so a returned request and the later one keep their history, and the evidence of what was checked is frozen.
/// </summary>
public sealed class ProjectClosureGate : IConcurrencyTracked
{
    public int Id { get; set; }
    public int OperationalProjectId { get; set; }
    public OperationalProject OperationalProject { get; set; } = null!;
    public ProjectClosureGateKind Gate { get; set; }
    public ProjectClosureGateStatus Status { get; set; } = ProjectClosureGateStatus.Pending;
    public int SubmittedByUserId { get; set; }
    public ApplicationUser SubmittedBy { get; set; } = null!;
    public DateTime SubmittedAt { get; set; } = DateTime.UtcNow;
    public string? SubmitNote { get; set; }
    public int ApproverUserId { get; set; }
    public ApplicationUser Approver { get; set; } = null!;
    public int? DecidedByUserId { get; set; }
    public ApplicationUser? DecidedBy { get; set; }
    public DateTime? DecidedAt { get; set; }
    public string? DecisionNote { get; set; }
    /// <summary>What the gate saw when it was submitted; an approved request adds "approval" with what was checked then.</summary>
    public string EvidenceJson { get; set; } = "{}";
    /// <summary>Gate 6 only: the day the warranty ends, set when the gate is approved.</summary>
    public DateOnly? WarrantyEndsOn { get; set; }
    /// <summary>Gate 7 only: what the team learned on the project, written when the gate is sent.</summary>
    public string? LessonsLearned { get; set; }
    /// <summary>Gate 6 only: when the reminder before the warranty ends was sent. It is sent once.</summary>
    public DateTime? WarrantyReminderSentAt { get; set; }
    public byte[] RowVersion { get; set; } = [];
}
