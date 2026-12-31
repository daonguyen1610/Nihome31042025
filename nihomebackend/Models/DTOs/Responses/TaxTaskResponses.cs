namespace NihomeBackend.Models.DTOs.Responses;

public sealed record TaxTaskRow(
    int Id,
    int WorkPackageId,
    string WbsCode,
    string Title,
    string? Description,
    int AssigneeUserId,
    string? AssigneeName,
    int? ApproverUserId,
    string? ApproverName,
    DateOnly DueDate,
    string Priority,
    string Status,
    int ProgressPercent,
    bool IsOverdue,
    bool IsDueSoon,
    int? DaysToDue,
    IReadOnlyList<int> CcUserIds,
    string RowVersion);

public sealed record TaxTaskPerson(int Id, string Name);

public sealed record TaxTaskPeopleResponse(
    IReadOnlyList<TaxTaskPerson> Assignees,
    IReadOnlyList<TaxTaskPerson> Approvers,
    IReadOnlyList<TaxTaskPerson> Viewers);
