using System.Text.Json.Serialization;
using NihomeBackend.Models;
namespace NihomeBackend.Models.DTOs.Responses;

/// <summary>
/// Where the money of a cost comes from, from firmest to weakest (007-finance FR-056). Anything but
/// <see cref="Contract"/> is flagged to the reader.
/// </summary>
public enum CostBasis
{
    /// <summary>Contract price before VAT.</summary>
    Contract,
    /// <summary>BOQ budget price, because the stock came in without a purchase contract line.</summary>
    BoqEstimate,
    /// <summary>The QS amount as recorded, VAT included, because the contract has no line for the item.</summary>
    VatInclusive,
    /// <summary>No price anywhere; counted as 0.</summary>
    Unpriced,
}

public enum ProfitDocumentKind { Revenue, SubcontractCost, MaterialCost }

public enum ProfitGapKind
{
    /// <summary>A signed sale contract with no approved QS batch, so it has no revenue yet.</summary>
    SaleContractWithoutQs,
    /// <summary>A paid request with no QS batch (advance, retention release, unmeasured work): not a cost here.</summary>
    PaymentWithoutQs,
    /// <summary>A receipt with no purchase contract line and no BOQ price: its goods are counted as 0.</summary>
    UnpricedReceipt,
}

/// <summary>All amounts are VND before VAT, except <see cref="VatInclusiveCost"/>.</summary>
public sealed record ProfitTotals(decimal Revenue, decimal SubcontractCost, decimal MaterialCost,
    decimal VatInclusiveCost, decimal EstimatedCost, int UnpricedDocumentCount, bool HasDocuments)
{
    public decimal Cost => SubcontractCost + MaterialCost;
    public decimal GrossProfit => Revenue - Cost;
    public decimal? MarginPercent => Revenue > 0
        ? Math.Round(GrossProfit / Revenue * 100, 2, MidpointRounding.AwayFromZero)
        : null;
}

public sealed record ProfitProject(int ProjectId, string ProjectCode, string ProjectName, ProfitTotals Year,
    ProfitTotals ToDate, int GapCount, decimal UsdVndRate);

public sealed record ProfitMonth(int Month, ProfitTotals Totals);

public sealed record ProfitDocument(DateOnly Date, ProfitDocumentKind Kind, CostBasis Basis, decimal AmountVnd,
    string? Counterparty, int? ContractId, string? ContractNumber, int SourceId, string SourceCode);

public sealed record ProfitGap(ProfitGapKind Kind, int? ContractId, string? ContractNumber, string? Counterparty,
    int? SourceId, string? SourceCode, decimal? AmountVnd);

public sealed record ProfitReport(ProfitProject Project, int Year, List<ProfitMonth> Months,
    List<ProfitDocument> Documents, List<ProfitGap> Gaps);

/// <summary>One BOQ item, in VND before VAT; a null budget means the BOQ has no price for it.</summary>
public sealed record ProjectCostLine(string ItemCode, string Description, string Unit, bool InBoq,
    decimal? OriginalBudget, decimal? CurrentBudget, decimal? UncountedVo, decimal Committed, decimal Actual,
    decimal InStock, decimal Projected, CostBasis Basis, bool PartialBudget)
{
    public decimal OriginalQuantity { get; init; }
    public decimal CurrentQuantity { get; init; }
    public decimal UnconfirmedQuantity { get; init; }
    public decimal BoughtQuantity { get; init; }

    /// <summary>Filled only for the cost plan, so the finance report does not send it.</summary>
    [JsonIgnore]
    public decimal PendingQuantity { get; init; }

    /// <summary>Who holds the quantity. Only the cost plan shows it, under its own permissions.</summary>
    [JsonIgnore]
    public IReadOnlyList<CostSource> Sources { get; init; } = [];

    public decimal? Remaining => CurrentBudget - Projected;
    public decimal? UsedPercent => CurrentBudget > 0
        ? Math.Round(Actual / CurrentBudget.Value * 100, 2, MidpointRounding.AwayFromZero)
        : null;
}

public sealed record CostSource(int ContractId, string ContractNumber, string Counterparty, ContractType Type,
    bool Signed, decimal Ordered, decimal Delivered)
{
    public bool Cancelled { get; init; }
}

/// <summary>Committed money with no BOQ line: a contract without lines, or approved appendices. VAT included.</summary>
public sealed record UnallocatedCommitment(int ContractId, string ContractNumber, string Counterparty,
    bool HasLines, decimal AmountVnd);

public sealed record ProjectCostTotals(decimal? OriginalBudget, decimal? CurrentBudget, decimal Committed,
    decimal Actual, decimal InStock, decimal Projected, decimal Unallocated, int OverBudgetLineCount,
    int NotInBoqLineCount, int NoBudgetPriceLineCount)
{
    public decimal? Remaining => CurrentBudget - Projected;
}

public sealed record ProjectCostReport(int ProjectId, string ProjectCode, string ProjectName, bool HasApprovedBoq,
    ProjectCostTotals Totals, List<ProjectCostLine> Lines, List<UnallocatedCommitment> Unallocated, decimal UsdVndRate);
