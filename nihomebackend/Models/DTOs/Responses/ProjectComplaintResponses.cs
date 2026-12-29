namespace NihomeBackend.Models.DTOs.Responses;

public sealed record ComplaintFileResponse(int Id, string Kind, string FileName, long FileSize, DateTime CreatedAt);

public sealed record ComplaintEventResponse(
    string FromStatus, string ToStatus, int ActorUserId, string ActorName, string? Note, DateTime CreatedAt, DateOnly? DueOn);

public sealed record ComplaintImprovementResponse(
    int OwnerUserId, string OwnerName, string? Cause, string? Prevention, DateOnly? DueOn, string? EffectivenessNote,
    DateTime CreatedAt, DateTime? DoneAt, bool CanEdit);

/// <summary>A work task (CV-01) that carries the fix plan or the improvement, shown in My work for its assignee.</summary>
public sealed record ComplaintTaskResponse(
    string Step, int TaskId, int WorkPackageId, string Title, string AssigneeName, DateTime PlannedEnd, string Status);
/// <summary>The flags tell the screen which actions this viewer may take now; the server checks them again.</summary>
public sealed record ComplaintResponse(
    int Id,
    int OperationalProjectId,
    string Code,
    string ProjectCode,
    string ProjectName,
    string CustomerName,
    string Kind,
    string Content,
    DateOnly ReceivedOn,
    // Days between receipt and filing; 0 when filed the day it was received.
    int LateEntryDays,
    string Status,
    int CreatedByUserId,
    string CreatedByName,
    int? AssigneeUserId,
    string? AssigneeName,
    string? ResolutionMode,
    string? ResolutionNote,
    string? CustomerConfirmationNote,
    DateOnly? CustomerConfirmedOn,
    bool? IsJustified,
    DateTime? ClosedAt,
    DateTime CreatedAt,
    string RowVersion,
    bool CanAssign,
    bool CanHandle,
    IReadOnlyList<ComplaintFileResponse> Files,
    IReadOnlyList<ComplaintEventResponse> Events,
    ComplaintImprovementResponse? Improvement,
    IReadOnlyList<ComplaintTaskResponse> Tasks,
    DateOnly? DueOn,
    bool IsOverdue,
    // The handler the viewer stands in for through a delegation; null when they act for themselves.
    string? OnBehalfOfName,
    // The handler the viewer stands in for but cannot act for, because the viewer filed the ticket.
    string? OwnTicketHandlerName,
    bool CustomerArchived = false);

public sealed record ComplaintProjectOption(int Id, string Code, string Name, string CustomerName, bool CustomerArchived = false);

public sealed record ComplaintHandlerOption(int UserId, string Name);

public sealed record ComplaintReferencesResponse(
    IReadOnlyList<ComplaintProjectOption> Projects, IReadOnlyList<ComplaintHandlerOption> Handlers);
