using NihomeBackend.Models;

namespace NihomeBackend.Models.DTOs.Responses;

/// <summary>One contract behind the company figures (007 FR-066). Null means "no source", never zero.</summary>
public sealed record FinanceContractRow(int ContractId, string ContractNumber, string Counterparty,
    string? ProjectCode, string? ProjectName, ContractStatus Status, decimal? SignedValueVnd,
    decimal? PerformedQsVnd, decimal? PerformedReceiptVnd, decimal? RemainingVnd, decimal? OverdueVnd,
    decimal? DueSoonVnd, decimal? NotScheduledVnd, bool LiquidatedWithMoney, decimal? PendingReadyVnd,
    decimal? PendingApprovedVnd, bool? PaidByHandWithoutRequest);

public sealed record FinanceContractDirection(ContractDirection Direction, List<FinanceContractRow> Rows);

public sealed record FinanceContractOverview(decimal UsdVndRate, List<FinanceContractDirection> Directions);

public sealed record FinanceExcludedCash(decimal Receipts, decimal Payments, int Projects);

public sealed record FinanceCashMonth(int Month, decimal Receipts, decimal Payments, FinanceExcludedCash Excluded);

public sealed record FinanceUnassignedCash(int ContractId, string ContractNumber, string Counterparty,
    decimal ReceiptsVnd, decimal PaymentsVnd);

public sealed record FinanceCashOverview(List<FinanceCashMonth> Months, List<FinanceUnassignedCash> Unassigned);
