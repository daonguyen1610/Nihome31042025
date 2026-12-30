namespace NihomeBackend.Models.DTOs.Responses;

/// <summary>The cost plan of one project (spec 006 FR-066 to FR-071). Money is VND before VAT.</summary>
public sealed record CostPlanReport(string State, string ProjectCode, string ProjectName, decimal? OriginalAmount,
    decimal? CurrentAmount, decimal? UnconfirmedAmount, decimal? ProjectedAmount, decimal UsdVndRate,
    bool StaleMrBoq, IReadOnlyList<CostPlanLine> Lines, IReadOnlyList<CostPlanUnallocated> Unallocated);

/// <summary>Signed purchase money that no quantity line shows: a contract without lines, or an appendix not tied to
/// lines.</summary>
public sealed record CostPlanUnallocated(int? ContractId, string? ContractNumber, string? Counterparty, bool HasLines,
    decimal? Amount);

/// <summary>Where a line is listed: under its BOQ sheet, as added by VOs, or outside the plan.</summary>
public static class CostPlanLineKinds
{
    public const string Boq = "Boq";
    public const string Variation = "Variation";
    public const string Outside = "Outside";
}

/// <summary>One item code and unit. A null projected amount or contract list means the viewer may not see it.</summary>
public sealed record CostPlanLine(string ItemCode, string Description, string Unit, string? SheetName,
    string? GroupName, string Kind, decimal OriginalQuantity, decimal CurrentQuantity, decimal UnconfirmedQuantity,
    decimal? UnitPrice, decimal? CurrentAmount, decimal BoughtQuantity, decimal PendingQuantity, decimal? Percent,
    decimal? ProjectedAmount, bool OverPlan, bool MixedSources, bool PartialPrice,
    IReadOnlyList<CostPlanContract>? Contracts)
{
    /// <summary>How the projected amount was priced, when it is not all at contract price before VAT.</summary>
    public string? Basis { get; init; }
}

public sealed record CostPlanContract(int ContractId, string ContractNumber, string Counterparty, bool Signed,
    decimal Ordered, decimal Delivered)
{
    public bool Cancelled { get; init; }
}

public sealed record CostPlanExport(byte[] Content, string FileName);
