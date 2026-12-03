using NihomeBackend.Models;

namespace NihomeBackend.Models.DTOs.Responses;

/// <summary>A catalogue item with its name in every language.</summary>
public interface IKpiNamed
{
    string NameKey { get; }
    Dictionary<string, string> Names { get; set; }
}

public class KpiUserOptionResponse
{
    public int UserId { get; set; }
    public string UserName { get; set; } = string.Empty;
    public string PositionCode { get; set; } = string.Empty;
    public string PositionNameKey { get; set; } = string.Empty;
    public string RoleCode { get; set; } = string.Empty;
    public string RoleName { get; set; } = string.Empty;
    public string? RoleLabelKey { get; set; }
    public int? DepartmentId { get; set; }
    public string? DepartmentLabelKey { get; set; }
}

public class KpiSettingsResponse
{
    public int QuantitativeSharePercent { get; set; }
    public decimal ScoreFloor { get; set; }
    public decimal ScoreCap { get; set; }
    public int LockDayOfMonth { get; set; }
    public bool AutoCalculationEnabled { get; set; }
    public bool RequireQuantitativeData { get; set; }
    public List<string> InternalRevisionReasonCodes { get; set; } = new();
    public int PaymentRunCutoffDay { get; set; }
    public int PaymentRunPayDay { get; set; }
    public int ComplaintDays { get; set; }
    public string RowVersion { get; set; } = string.Empty;
}

public class KpiDefinitionResponse : IKpiNamed
{
    public int Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string NameKey { get; set; } = string.Empty;
    public Dictionary<string, string> Names { get; set; } = new();
    public int SortOrder { get; set; }
    public string SourceModule { get; set; } = string.Empty;
    public string MetricCode { get; set; } = string.Empty;
    /// <summary>Unit of the raw value and the target: Percent, Hours, Days, Money, Count or Points.</summary>
    public string Unit { get; set; } = string.Empty;
    /// <summary>False while no calculation exists for the indicator's source.</summary>
    public bool HasSource { get; set; }
    public decimal Weight { get; set; }
    public decimal? TargetValue { get; set; }
    public decimal? ZeroScoreValue { get; set; }
    public decimal? MinimumAcceptableScore { get; set; }
    public KpiTargetDirection TargetDirection { get; set; }
    public int Version { get; set; }
    public bool IsActive { get; set; }
    public string RowVersion { get; set; } = string.Empty;
}

public class KpiPositionResponse : IKpiNamed
{
    public int Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string NameKey { get; set; } = string.Empty;
    public Dictionary<string, string> Names { get; set; } = new();
    public int SortOrder { get; set; }
    public bool IsActive { get; set; }
    public int? QuantitativeSharePercent { get; set; }
    public string EvaluatorRoleCode { get; set; } = string.Empty;
    public List<string> RoleCodes { get; set; } = new();
    public List<KpiDefinitionResponse> Indicators { get; set; } = new();
    public string RowVersion { get; set; } = string.Empty;
}

public class KpiManagerCriterionResponse : IKpiNamed
{
    public int Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string NameKey { get; set; } = string.Empty;
    public Dictionary<string, string> Names { get; set; } = new();
    public decimal Weight { get; set; }
    public int SortOrder { get; set; }
    public bool IsActive { get; set; }
    public string RowVersion { get; set; } = string.Empty;
}

public class KpiOptionResponse
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? LabelKey { get; set; }
}

public class KpiMetricResponse
{
    public string Code { get; set; } = string.Empty;
    public string Unit { get; set; } = string.Empty;
    public string SourceModule { get; set; } = string.Empty;
}

public class KpiConfigurationResponse
{
    public KpiSettingsResponse Settings { get; set; } = new();
    public List<KpiPositionResponse> Positions { get; set; } = new();
    public List<KpiManagerCriterionResponse> Criteria { get; set; } = new();
    /// <summary>Business roles that can be mapped to a position or chosen as evaluator.</summary>
    public List<KpiOptionResponse> Roles { get; set; } = new();
    /// <summary>Codes of the roles that may score a manager part.</summary>
    public List<string> EvaluatorRoleCodes { get; set; } = new();
    /// <summary>The calculations an indicator can use.</summary>
    public List<KpiMetricResponse> Metrics { get; set; } = new();
    /// <summary>Drawing revision reasons of the master data.</summary>
    public List<KpiOptionResponse> RevisionReasons { get; set; } = new();
}

public class KpiScoreResponse
{
    public long Id { get; set; }
    public int DefinitionId { get; set; }
    public string Code { get; set; } = string.Empty;
    public string NameKey { get; set; } = string.Empty;
    /// <summary>Name by language as it read when the month was locked; null while the month is open.</summary>
    public Dictionary<string, string>? Names { get; set; }
    public string SourceModule { get; set; } = string.Empty;
    public string Unit { get; set; } = string.Empty;
    /// <summary>How the evidence records become the value: Rate, Average or Sum.</summary>
    public string Aggregation { get; set; } = string.Empty;
    public decimal Weight { get; set; }
    /// <summary>Share of the quantitative score after indicators without data gave their weight away.</summary>
    public decimal? EffectiveWeight { get; set; }
    public decimal? TargetValue { get; set; }
    public decimal? ZeroScoreValue { get; set; }
    public KpiTargetDirection TargetDirection { get; set; }
    public decimal? MinimumAcceptableScore { get; set; }
    public decimal? RawValue { get; set; }
    public decimal? Numerator { get; set; }
    public decimal? Denominator { get; set; }
    public decimal? Score { get; set; }
    public decimal? WeightedScore { get; set; }
    public KpiScoreStatus Status { get; set; }
    public string EvidenceJson { get; set; } = "{}";
    public int DefinitionVersion { get; set; }
    public DateTime CalculatedAt { get; set; }
}

public class KpiCriterionScoreResponse
{
    public string Code { get; set; } = string.Empty;
    public string NameKey { get; set; } = string.Empty;
    public decimal Weight { get; set; }
    public decimal Score { get; set; }
}

public class KpiManagerReviewResponse
{
    public int ReviewerUserId { get; set; }
    public string ReviewerName { get; set; } = string.Empty;
    public decimal Score { get; set; }
    public string? Comment { get; set; }
    public DateTime ReviewedAt { get; set; }
    public List<KpiCriterionScoreResponse> Criteria { get; set; } = new();
    public string RowVersion { get; set; } = string.Empty;
}

public class KpiDashboardResponse
{
    public int PeriodId { get; set; }
    public int Year { get; set; }
    public int Month { get; set; }
    public string TimeZoneId { get; set; } = string.Empty;
    public KpiPeriodStatus PeriodStatus { get; set; }
    public string PeriodRowVersion { get; set; } = string.Empty;
    public DateTime? LockedAt { get; set; }
    public string? LockedByName { get; set; }
    public string? LockNote { get; set; }
    public int UserId { get; set; }
    public string UserName { get; set; } = string.Empty;
    public string RoleCode { get; set; } = string.Empty;
    public string? PositionCode { get; set; }
    public string? PositionNameKey { get; set; }
    /// <summary>Weighted mean of the scored indicators; null when none has data.</summary>
    public decimal? QuantitativeScore { get; set; }
    public decimal? ManagerScore { get; set; }
    /// <summary>The share in force: frozen for a locked period, the current setting for an open one.</summary>
    public int QuantitativeSharePercent { get; set; }
    public decimal? TotalScore { get; set; }
    public decimal AvailableWeight { get; set; }
    public DateTime? LastCalculatedAt { get; set; }
    public List<KpiScoreResponse> Scores { get; set; } = new();
    public KpiManagerReviewResponse? ManagerReview { get; set; }
    /// <summary>Active criteria a reviewer scores now, for a period without review.</summary>
    public List<KpiManagerCriterionResponse> Criteria { get; set; } = new();
    public bool CanReview { get; set; }
    /// <summary>Codes of what prevents locking this period; empty when it can be locked.</summary>
    public List<string> LockBlockers { get; set; } = new();
    public List<KpiExclusionResponse> Exclusions { get; set; } = new();
    public List<KpiComplaintResponse> Complaints { get; set; } = new();
    /// <summary>Reasons an exclusion may give (master data <c>kpi_exclusion_reason</c>).</summary>
    public List<KpiOptionResponse> ExclusionReasons { get; set; } = new();
    public bool CanRequestExclusion { get; set; }
    public bool CanComplain { get; set; }
    /// <summary>Last local day a complaint can be filed.</summary>
    public DateOnly ComplaintDeadline { get; set; }
    public bool CanResolveComplaints { get; set; }
    public KpiWorkTaskSummary WorkTasks { get; set; } = new();
}

public class KpiLockReadinessRow
{
    public int UserId { get; set; }
    public string UserName { get; set; } = string.Empty;
    public string PositionCode { get; set; } = string.Empty;
    public string PositionNameKey { get; set; } = string.Empty;
    /// <summary>Locked, Ready or Blocked.</summary>
    public string Status { get; set; } = string.Empty;
    public List<string> Blockers { get; set; } = new();
    public decimal? TotalScore { get; set; }
}

public class KpiLockReadinessResponse
{
    public int Year { get; set; }
    public int Month { get; set; }
    /// <summary>The configured lock day of the following month.</summary>
    public DateOnly LockDeadline { get; set; }
    public List<KpiLockReadinessRow> Rows { get; set; } = new();
}

public class KpiLockAllResponse
{
    public int LockedCount { get; set; }
    public int AlreadyLockedCount { get; set; }
    public List<KpiLockReadinessRow> Blocked { get; set; } = new();
}

public class KpiCalculateAllResponse
{
    public int CalculatedCount { get; set; }
    public int LockedCount { get; set; }
    public List<KpiCalculateFailure> Failed { get; set; } = new();
}

public class KpiCalculateFailure
{
    public int UserId { get; set; }
    public string UserName { get; set; } = string.Empty;
    public string Code { get; set; } = string.Empty;
}

/// <summary>One exclusion request with only what its decider needs, opened from its notification.</summary>
public class KpiExclusionDecisionResponse
{
    public KpiExclusionResponse Exclusion { get; set; } = new();
    public int UserId { get; set; }
    public string UserName { get; set; } = string.Empty;
    public int Year { get; set; }
    public int Month { get; set; }
}

public class KpiExclusionResponse
{
    public int Id { get; set; }
    public string IndicatorCode { get; set; } = string.Empty;
    public string IndicatorNameKey { get; set; } = string.Empty;
    public string RecordType { get; set; } = string.Empty;
    public int RecordId { get; set; }
    public string RecordCode { get; set; } = string.Empty;
    public string RecordName { get; set; } = string.Empty;
    public string ReasonCode { get; set; } = string.Empty;
    public string Note { get; set; } = string.Empty;
    public KpiAppealStatus Status { get; set; }
    public string RequestedByName { get; set; } = string.Empty;
    public DateTime RequestedAt { get; set; }
    public string? DecidedByName { get; set; }
    public DateTime? DecidedAt { get; set; }
    public string? DecisionNote { get; set; }
    /// <summary>Whether the caller may approve or reject it.</summary>
    public bool CanDecide { get; set; }
}

public class KpiComplaintResponse
{
    public int Id { get; set; }
    public string Content { get; set; } = string.Empty;
    public KpiAppealStatus Status { get; set; }
    public DateTime CreatedAt { get; set; }
    public string? ResolvedByName { get; set; }
    public DateTime? ResolvedAt { get; set; }
    public string? Resolution { get; set; }
}

/// <summary>The person's department work due in the month, for the manager scoring them.</summary>
public class KpiWorkTaskSummary
{
    public int OnTime { get; set; }
    public int Overdue { get; set; }
    /// <summary>Not done yet and not yet due.</summary>
    public int Open { get; set; }
}
