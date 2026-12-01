namespace NihomeBackend.Models.DTOs.Responses;

public sealed record RfiEntryResponse(int Id, string Kind, string Text, int UserId, string UserName, DateTime CreatedAt);

public sealed record RfiResponse(int Id, int OperationalProjectId, string Code, string IssuingUnit, string? IssuerReference,
    string WorkItem, string Subject, DateTime RequiredBy, string Status, bool Overdue, int RequestedByUserId,
    string RequestedByName, int AssignedToUserId, string AssignedToName, DateTime CreatedAt, DateTime? AnsweredAt,
    DateTime? ClosedAt, string RowVersion, IReadOnlyList<RfiEntryResponse> Entries);

public sealed record RfiResponderOption(int UserId, string Name, string? Position);
