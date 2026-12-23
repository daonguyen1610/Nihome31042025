namespace NihomeBackend.Models.DTOs.Responses;

/// <summary>The meeting minutes a work task was created from.</summary>
public sealed record MeetingSourceResponse(int MinuteId, int OperationalProjectId, string Title, DateOnly MeetingDate,
    IReadOnlyList<MeetingPersonOption> Confirmers);

/// <summary>The role and department tell apart people with similar names in the pickers.</summary>
public sealed record MeetingPersonOption(
    int Id, string Name, string? RoleLabelKey, string? RoleName, int? DepartmentId, string? DepartmentLabelKey,
    string? Email);

/// <summary>The people lists are empty unless the caller may write minutes of this Project.</summary>
public sealed record ProjectMeetingListResponse(
    bool CanManage,
    IReadOnlyList<MeetingPersonOption> Assignees,
    IReadOnlyList<MeetingPersonOption> Confirmers,
    IReadOnlyList<ProjectMeetingResponse> Meetings);

public sealed record ProjectMeetingResponse(
    int Id, DateOnly MeetingDate, string Title, string? Attendees, string? Content, string RowVersion,
    string CreatedByName, DateTime CreatedAt, DateTime UpdatedAt,
    IReadOnlyList<ProjectMeetingConclusionResponse> Conclusions,
    IReadOnlyList<ProjectMeetingHistoryResponse> History);

public sealed record ProjectMeetingConclusionResponse(int Id, string Text, ProjectMeetingTaskResponse? Task);

public sealed record ProjectMeetingTaskResponse(
    int TaskId, int WorkPackageId, string AssigneeName, string? ConfirmerName, DateOnly DueOn,
    string Status, int ProgressPercent);

/// <summary>The minutes as they were before the edit made by <see cref="ChangedByName"/>.</summary>
public sealed record ProjectMeetingHistoryResponse(string ChangedByName, DateTime ChangedAt, ProjectMeetingSnapshot Before);

public sealed record ProjectMeetingSnapshot(
    DateOnly MeetingDate, string Title, string? Attendees, string? Content, IReadOnlyList<string> Conclusions);

public sealed record WeeklySummaryTaskResponse(
    int TaskId, int WorkPackageId, string Title, string AssigneeName, DateOnly DueOn, string Status);

/// <summary><see cref="From"/> to <see cref="To"/> is the previous Monday to Sunday.</summary>
public sealed record WeeklySummaryResponse(
    DateOnly From, DateOnly To,
    IReadOnlyList<WeeklySummaryTaskResponse> Completed,
    IReadOnlyList<WeeklySummaryTaskResponse> Overdue,
    IReadOnlyList<PendingApprovalItemResponse> PendingApprovals);
