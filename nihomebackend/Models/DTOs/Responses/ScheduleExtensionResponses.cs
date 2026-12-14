namespace NihomeBackend.Models.DTOs.Responses;

public sealed record ScheduleExtensionResponse(
    int Id, int ProjectId, string Code, int TaskId, string TaskCode, string TaskName, DateOnly TaskPlannedEnd,
    int ExtraDays, DateOnly NewEnd, string Cause, string Explanation, IReadOnlyList<long> EvidenceDocumentIds,
    string Status, int RequestedByUserId, string RequestedByName, int? ApproverUserId, string? ApproverName,
    DateTime? SubmittedAt, DateTime? DecidedAt, string? DecisionNote,
    /// <summary>End date of the signed customer contract; null when it has none.</summary>
    DateOnly? ContractEndDate,
    /// <summary>The new end date passes the contract end: the contract needs an appendix. Never blocks approval.</summary>
    bool ExceedsContractEnd,
    DateTime UpdatedAt, string RowVersion, IReadOnlyList<ScheduleExtensionEvidenceFile> EvidenceFiles);

public sealed record ScheduleExtensionEvidenceFile(long Id, string FileName);

public sealed record ScheduleExtensionTaskOption(int Id, string Code, string Name, DateOnly PlannedEnd);

public sealed record ScheduleExtensionReferencesResponse(
    IReadOnlyList<ScheduleExtensionTaskOption> Tasks, int? ApproverUserId, string? ApproverName, bool ApproverCanApprove,
    DateOnly? ContractEndDate);
