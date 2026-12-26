namespace NihomeBackend.Models.DTOs.Responses;

public sealed record QuantityPlanCell(string ItemCode, string Unit, string Month, decimal Quantity);

public sealed record QuantityPlanVersionResponse(int Id, int Version, string Status, string? Reason, string? DecisionNote,
    string? SubmittedByName, string? ApproverName, DateTime? SubmittedAt, DateTime? PublishedAt, string RowVersion,
    bool CanDecide, int UnmatchedCellCount, IReadOnlyList<QuantityPlanCell> Cells);

public sealed record QuantityPlanResponse(int ContractId, bool CanManage, bool IsProjectManager,
    string? LockedBeforeMonth, string? ApproverName, QuantityPlanVersionResponse? Published,
    QuantityPlanVersionResponse? Open, IReadOnlyList<QuantityPlanVersionResponse> History,
    bool ProjectClosed);
