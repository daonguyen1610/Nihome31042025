namespace NihomeBackend.Models;

/// <summary>
/// Phiếu gia hạn tiến độ (NICON PH-09 / M-08): the site asks for extra days on one task, with a cause,
/// an explanation and evidence. The PM of the project approves or returns it. An approved request never
/// changes the baseline by itself: Phòng CM picks it as the reason of a new schedule version.
/// </summary>
public sealed class ScheduleExtensionRequest : IConcurrencyTracked
{
    public int Id { get; set; }
    public int OperationalProjectId { get; set; }
    public OperationalProject OperationalProject { get; set; } = null!;
    /// <summary>Sequential number within the project (GH-01, GH-02…).</summary>
    public int Number { get; set; }
    public int ConstructionTaskId { get; set; }
    public ConstructionTask ConstructionTask { get; set; } = null!;
    public int ExtraDays { get; set; }
    /// <summary>The task's planned end when the request was sent, so later schedule edits do not rewrite what the PM approved.</summary>
    public DateOnly? TaskPlannedEndAtSubmit { get; set; }
    public ScheduleExtensionCause Cause { get; set; }
    public string Explanation { get; set; } = string.Empty;
    /// <summary>Project document ids that prove the cause.</summary>
    public string EvidenceDocumentIdsJson { get; set; } = "[]";
    public ScheduleExtensionStatus Status { get; set; } = ScheduleExtensionStatus.Draft;
    public int RequestedByUserId { get; set; }
    public ApplicationUser RequestedBy { get; set; } = null!;
    /// <summary>The PM the request was sent to, then the PM who decided it. While it waits, the project's current PM decides.</summary>
    public int? ApproverUserId { get; set; }
    public ApplicationUser? Approver { get; set; }
    public DateTime? SubmittedAt { get; set; }
    public DateTime? DecidedAt { get; set; }
    public string? DecisionNote { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public byte[] RowVersion { get; set; } = [];
}

public enum ScheduleExtensionStatus
{
    Draft = 0,
    Submitted = 1,
    Approved = 2,
    /// <summary>Sent back with a reason; the requester edits and sends again.</summary>
    Returned = 3,
}

public enum ScheduleExtensionCause
{
    ClientChange = 0,
    Weather = 1,
    Design = 2,
    Material = 3,
    Subcontractor = 4,
    Other = 5,
}
