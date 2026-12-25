namespace NihomeBackend.Models.DTOs.Responses;

public class HrRequestSummaryResponse
{
    public int Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public HrRequestType Type { get; set; }
    public HrRequestStatus Status { get; set; }
    public string RequesterName { get; set; } = string.Empty;
    public string? CurrentApproverName { get; set; }
    public DateOnly? LeaveFrom { get; set; }
    public DateOnly? LeaveTo { get; set; }
    public DateOnly? LastWorkingDate { get; set; }
    public string? Position { get; set; }
    public int? Quantity { get; set; }
    public DateOnly? NeededBy { get; set; }
}

public sealed class HrRequestListResponse
{
    public IReadOnlyList<HrRequestSummaryResponse> Items { get; set; } = [];
    public int Total { get; set; }
    public Dictionary<string, int> StatusCounts { get; set; } = [];

    /// <summary>The request types the caller may file.</summary>
    public IReadOnlyList<HrRequestType> CreatableTypes { get; set; } = [];
    public bool CanViewAll { get; set; }
}

public sealed class HrRequestDetailResponse : HrRequestSummaryResponse
{
    public int RequesterUserId { get; set; }
    public DateTime SubmittedAt { get; set; }
    public string? CurrentStepName { get; set; }
    public string? DecisionNumber { get; set; }
    public DateTime? AccessLockedAt { get; set; }
    public DateTime? DriveRemovedAt { get; set; }
    public string Reason { get; set; } = string.Empty;
    public string RowVersion { get; set; } = string.Empty;
    public int? HandoverUserId { get; set; }
    public string? HandoverName { get; set; }
    public HrRecruitReason? RecruitReason { get; set; }
    public HrWorkingTime? WorkingTime { get; set; }
    public string? Requirements { get; set; }
    public string? DepartmentLabelKey { get; set; }
    /// <summary>Days between the send and the last working day, for HR to check the notice period.</summary>
    public int? NoticeDays { get; set; }
    public int? LeaveWorkingDays { get; set; }
    public DateOnly? DecisionDate { get; set; }
    public string? DriveRemovedByName { get; set; }
    /// <summary>A leave that needs a delegation nobody in the company may receive.</summary>
    public bool NoEligibleDelegate { get; set; }
    public IReadOnlyList<QuoteApprovalStepResponse> Steps { get; set; } = [];
    public IReadOnlyList<HrRequestEventResponse> Events { get; set; } = [];
    public IReadOnlyList<HrOpenWorkResponse> OpenWork { get; set; } = [];
    public IReadOnlyDictionary<string, int> OpenWorkCounts { get; set; } = new Dictionary<string, int>();
    public HrRequestActionsResponse Actions { get; set; } = new();
}

public sealed class HrRequestEventResponse
{
    public string Action { get; set; } = string.Empty;
    public string? ActorName { get; set; }
    public string? OnBehalfOfName { get; set; }
    public string? Note { get; set; }
    public DateTime At { get; set; }
}

/// <summary>What a leaver still holds: an assigned task, an approval waiting for them or a package they lead.</summary>
public sealed record HrOpenWorkResponse(string Kind, string Code, string Title, string LinkUrl);

/// <summary>What the caller may do now, computed by the server.</summary>
public sealed class HrRequestActionsResponse
{
    public bool CanDecide { get; set; }
    public bool NeedsReceiver { get; set; }
    public bool CanResubmit { get; set; }
    public bool CanWithdraw { get; set; }
    public bool CanChangeReceiver { get; set; }
    public bool CanCancel { get; set; }
    public bool CanCorrectApprovedLeave { get; set; }
    public bool CanRecordDecision { get; set; }
    public bool CanConfirmDrive { get; set; }
}

public sealed record HrRequestPersonResponse(int Id, string Name, string? DepartmentLabelKey);

public sealed record HrCalendarResponse(IReadOnlyList<HrCalendarHolidayResponse> Holidays,
    IReadOnlyList<HrCalendarLeaveResponse> Leaves, IReadOnlyList<DateOnly> WorkingDays);

public sealed record HrCalendarHolidayResponse(string Date, string Name);

public sealed record HrCalendarLeaveResponse(int Id, string Code, string RequesterName,
    DateOnly From, DateOnly To, HrRequestStatus Status, bool Mine);
