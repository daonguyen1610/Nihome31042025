namespace NihomeBackend.Models.DTOs.Responses;

/// <summary>One row of the site register. <paramref name="LateDays"/> is 0 unless the row is late.</summary>
public sealed record SiteSubmittalResponse(
    int Id,
    int OperationalProjectId,
    int Number,
    string WorkItem,
    string Source,
    DateOnly? ContractStartDate,
    DateOnly? PlannedSubmitDate,
    DateOnly? ActualSubmitDate,
    DateOnly? ApprovalRequiredDate,
    DateOnly? ActualApprovalDate,
    string? Note,
    string Status,
    int LateDays,
    int ResponsibleUserId,
    string ResponsibleName,
    string? CancelReason,
    DateTime? CancelledAt,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    string RowVersion,
    IReadOnlyList<SiteSubmittalSubmissionResponse> Submissions);

public sealed record SiteSubmittalSubmissionResponse(
    int Id,
    int Round,
    string Kind,
    DateOnly SubmittedDate,
    string Recipient,
    string FileName,
    long FileSize,
    string? ReviewComment,
    DateOnly? ReviewedAt,
    string? ApprovedFileName,
    long? ApprovedFileSize,
    DateTime? RecalledAt,
    string? RecalledByName,
    string? RecallReason,
    string RecordedByName,
    DateTime CreatedAt,
    IReadOnlyList<SiteSubmittalRecipientResponse> Recipients);

public sealed record SiteSubmittalRecipientResponse(int UserId, string Name, DateTime DistributedAt);

/// <summary>A project member. <paramref name="CanReceive"/> is false when the role cannot open the register.</summary>
public sealed record SiteSubmittalMemberOption(int UserId, string Name, string? Position, bool CanReceive);
