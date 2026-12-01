namespace NihomeBackend.Models.DTOs.Responses;

public sealed record RfiEntryResponse(int Id, string Kind, string Text, int UserId, string UserName, DateTime CreatedAt);

public sealed record RfiResponse(int Id, int OperationalProjectId, string Code, string IssuingUnit, string? IssuerReference,
    string WorkItem, string Subject, DateTime RequiredBy, string Status, bool Overdue, int RequestedByUserId,
    string RequestedByName, int AssignedToUserId, string AssignedToName, DateTime CreatedAt, DateTime? AnsweredAt,
    DateTime? ClosedAt, string RowVersion, IReadOnlyList<RfiEntryResponse> Entries, bool AwaitingAssignment = false);

public sealed record RfiResponderOption(int UserId, string Name, string? Position);

/// <summary>Project members who can answer, and the design department head who takes unassigned RFIs.</summary>
public sealed record RfiRespondersResponse(IReadOnlyList<RfiResponderOption> Members, RfiResponderOption? DesignHead);

/// <summary>An RFI waiting in the department head's queue.</summary>
public sealed record RfiQueueItem(int Id, int OperationalProjectId, string ProjectCode, string ProjectName, string Code,
    string WorkItem, string Subject, DateTime RequiredBy, string RequestedByName, DateTime CreatedAt, string RowVersion);
