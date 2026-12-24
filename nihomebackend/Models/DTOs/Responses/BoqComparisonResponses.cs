namespace NihomeBackend.Models.DTOs.Responses;

public sealed record BoqComparisonGroupResponse(int ContractId, string? Code);

public sealed record BoqComparisonBatchResponse(int Id, string Code, DateTime PeriodTo, decimal Quantity, decimal WaitingVo);

public sealed record BoqComparisonLineResponse(string ItemCode, string Description, string Unit, decimal Original,
    decimal Current, decimal UncountedVo, decimal DoneInMonth, decimal DoneToDate, decimal WaitingVo, decimal? Percent,
    decimal? PercentOfOriginal, bool OverBoq, string? Issue,
    IReadOnlyList<BoqComparisonBatchResponse> Batches, decimal? PlanInMonth, decimal? PlanToDate, decimal? PlanTotal,
    decimal? PlanPercent, decimal? Variance);

public sealed record BoqComparisonMonthResponse(string Month, decimal? PlanPercent, decimal? DonePercent,
    decimal? Variance, decimal? AllPercent, decimal? PlanValue, decimal? DoneValue, bool Backdated);

/// <summary>Money fields are VND, and null for a caller without <c>proc.boq.view</c>.</summary>
public sealed class BoqComparisonResponse
{
    public IReadOnlyList<BoqComparisonGroupResponse> Groups { get; set; } = [];
    public int ContractId { get; set; }
    public string Month { get; set; } = string.Empty;
    /// <summary>NoApprovedBoq, NoData or Ready.</summary>
    public string State { get; set; } = "NoApprovedBoq";
    public bool BaselineFrozen { get; set; }
    public decimal? Percent { get; set; }
    public int ExcludedLineCount { get; set; }
    public int PendingCmBatchCount { get; set; }
    public int UnassignedBatchCount { get; set; }
    public bool ShowMoney { get; set; }
    public int? PlanVersion { get; set; }
    public decimal? PlanPercent { get; set; }
    public decimal? PlanDonePercent { get; set; }
    public decimal? PlanVariance => PlanDonePercent - PlanPercent;
    public int UnplannedLineCount { get; set; }
    public IReadOnlyList<BoqComparisonMonthResponse> Months { get; set; } = [];
    public decimal? OriginalValue { get; set; }
    public decimal? CurrentValue { get; set; }
    public decimal? CertifiedValue { get; set; }
    public IReadOnlyList<BoqComparisonLineResponse> Lines { get; set; } = [];
}
