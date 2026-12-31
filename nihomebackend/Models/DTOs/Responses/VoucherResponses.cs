namespace NihomeBackend.Models.DTOs.Responses;

/// <summary>One receipt, fine collection, paid request or reversal (007-finance FR-070).</summary>
public sealed record VoucherLine(DateOnly Date, string Kind, string Counterparty, int ContractId,
    string ContractNumber, int? ProjectId, string? ProjectCode, string? ProjectName, decimal Amount, string Currency,
    decimal AmountVnd, bool Unverified, bool BeforeOpening, int SourceId, string SourceCode);

/// <summary>A contract a new voucher may start from (007-finance FR-071).</summary>
public sealed record VoucherContractOption(int ContractId, string ContractNumber, string Counterparty,
    string? ProjectCode);

public sealed record BudgetPositionRow(string ItemCode, string Description, string Unit, decimal? Budget,
    decimal Projected, decimal? Remaining, bool Over);

/// <summary>The project figures of the items on one contract (007-finance FR-072).</summary>
public sealed record BudgetPositionResponse(string State, int? ProjectId, List<BudgetPositionRow> Rows)
{
    public const string Ok = "Ok";
    public const string NoPermission = "NoPermission";
    public const string NotLinked = "NotLinked";
    public const string NoBudget = "NoBudget";
}
