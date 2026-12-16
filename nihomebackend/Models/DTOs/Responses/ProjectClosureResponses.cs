using NihomeBackend.Services;

namespace NihomeBackend.Models.DTOs.Responses;

public sealed record ClosureGateRequestResponse(
    int Id, string Gate, string Status, int SubmittedByUserId, string SubmittedByName, DateTime SubmittedAt, string? SubmitNote,
    int ApproverUserId, string ApproverName, string? DecidedByName, DateTime? DecidedAt, string? DecisionNote,
    DateOnly? WarrantyEndsOn, string? LessonsLearned, string RowVersion);

public sealed record ClosureApproverResponse(
    int UserId, string Name, string? RoleLabelKey, string? RoleName, int? DepartmentId, string? DepartmentLabelKey, string? Email);

public sealed record ProjectClosureResponse(
    int ProjectId, string ProjectStatus, IReadOnlyList<ClosureMissingItem> Missing, bool CanSubmit, bool CanDecide,
    ClosureGateRequestResponse? Pending, DateOnly? WarrantyEndsOn, IReadOnlyList<ClosureGateRequestResponse> History);
