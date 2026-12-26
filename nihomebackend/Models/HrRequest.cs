namespace NihomeBackend.Models;

public enum HrRequestType
{
    Recruitment,
    Leave,
    Resignation,
}

public enum HrRequestStatus
{
    Pending,
    Returned,
    Rejected,
    Withdrawn,
    Approved,
}

public enum HrRecruitReason
{
    Reserve,
    Replacement,
    Seasonal,
    Collaborator,
}

public enum HrWorkingTime
{
    FullTime,
    PartTime,
    Seasonal,
}

/// <summary>
/// An internal HR request (PH-14): recruitment, leave or resignation. It has nothing to do with the
/// public website's job positions and applications.
/// </summary>
public class HrRequest : IConcurrencyTracked
{
    public int Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public HrRequestType Type { get; set; }
    public HrRequestStatus Status { get; set; }
    public int RequesterUserId { get; set; }
    public ApplicationUser RequesterUser { get; set; } = null!;
    public string Reason { get; set; } = string.Empty;

    /// <summary>The chain picked at the last send, as <c>QuoteApprovalStep</c> JSON.</summary>
    public string StepsJson { get; set; } = "[]";
    public int CurrentStepIndex { get; set; }
    public int? CurrentApproverUserId { get; set; }
    public ApplicationUser? CurrentApproverUser { get; set; }

    public DateOnly? LeaveFrom { get; set; }
    public DateOnly? LeaveTo { get; set; }
    public DateOnly? LastWorkingDate { get; set; }

    /// <summary>Leave: who covers the work. Resignation: the department head who takes what is left.</summary>
    public int? HandoverUserId { get; set; }
    public ApplicationUser? HandoverUser { get; set; }

    public string? Position { get; set; }
    public int? Quantity { get; set; }
    public HrRecruitReason? RecruitReason { get; set; }
    public HrWorkingTime? WorkingTime { get; set; }
    public DateOnly? NeededBy { get; set; }
    public string? Requirements { get; set; }

    /// <summary>The requesting department of a recruitment request. A label only, never access.</summary>
    public int? DepartmentRoleGroupId { get; set; }
    public Rbac.RoleGroup? Department { get; set; }

    public string? DecisionNumber { get; set; }
    public DateOnly? DecisionDate { get; set; }
    public int? DecisionRecordedByUserId { get; set; }
    public ApplicationUser? DecisionRecordedByUser { get; set; }

    public DateTime? AccessLockedAt { get; set; }
    public DateTime? DriveRemovedAt { get; set; }
    public int? DriveRemovedByUserId { get; set; }
    public ApplicationUser? DriveRemovedByUser { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime SubmittedAt { get; set; } = DateTime.UtcNow;
    public DateTime? DecidedAt { get; set; }

    public byte[] RowVersion { get; set; } = [];

    public List<HrRequestEvent> Events { get; set; } = [];
}

/// <summary>One thing that happened to an HR request. A null actor is the system.</summary>
public class HrRequestEvent
{
    public long Id { get; set; }
    public int HrRequestId { get; set; }
    public HrRequest HrRequest { get; set; } = null!;
    public string Action { get; set; } = string.Empty;
    public int? ActorUserId { get; set; }
    public ApplicationUser? ActorUser { get; set; }
    public int? OnBehalfOfUserId { get; set; }
    public ApplicationUser? OnBehalfOfUser { get; set; }
    public string? Note { get; set; }
    public DateTime At { get; set; } = DateTime.UtcNow;
}
