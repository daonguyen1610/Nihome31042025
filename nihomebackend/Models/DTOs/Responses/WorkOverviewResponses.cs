namespace NihomeBackend.Models.DTOs.Responses;

/// <summary>Whose work a ring of the work overview counts (009-reports-kpi FR-025).</summary>
public enum WorkOverviewScope { Company, Department, Mine }

public sealed record OverviewSegment(string Key, decimal Value);

/// <summary>One project behind a ring, with the numbers used to draw it (FR-030). Only the cost ring carries money.</summary>
public sealed record OverviewRow(int ProjectId, string ProjectCode, string ProjectName)
{
    public string? Status { get; init; }
    public decimal? Percent { get; init; }
    public decimal? PlanPercent { get; init; }
    public decimal? DelayPercent { get; init; }
    public bool IsDelayed { get; init; }
    public DateOnly? SnapshotDate { get; init; }
    public decimal? Actual { get; init; }
    public decimal? Budget { get; init; }
    public string? Reason { get; init; }
    public int UnmatchedCodeCount { get; init; }
    public IReadOnlyList<OverviewSegment>? Segments { get; init; }
}

public sealed record WorkOverviewResponse
{
    public const string Ready = "Ready";
    public const string NoProjects = "NoProjects";
    public const string NoData = "NoData";

    public required string State { get; init; }
    public decimal? Percent { get; init; }
    public decimal? PlanPercent { get; init; }
    public decimal? DelayPercent { get; init; }
    public IReadOnlyList<OverviewSegment> Segments { get; init; } = [];
    public int IncludedCount { get; init; }
    public int TotalCount { get; init; }
    public int DelayedCount { get; init; }
    public DateOnly? OldestSnapshot { get; init; }
    public int UnpricedProjectCount { get; init; }
    public int? ContractCount { get; init; }
    public decimal? ActualTotal { get; init; }
    public decimal? BudgetTotal { get; init; }
    public IReadOnlyList<OverviewRow> Rows { get; init; } = [];
}

public sealed record OverviewDepartment(string Key, string Kind, string? LabelKey);
