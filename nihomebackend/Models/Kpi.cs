namespace NihomeBackend.Models;

/// <summary>
/// Company-wide KPI rules NICON may change (PRD v2 section 6, QT-11). One row, seeded once,
/// then owned by the administrator.
/// </summary>
public class KpiSettings : IConcurrencyTracked
{
    public int Id { get; set; }
    /// <summary>Share of the monthly total taken by the quantitative indicators, in percent.</summary>
    public int QuantitativeSharePercent { get; set; }
    public decimal ScoreFloor { get; set; }
    public decimal ScoreCap { get; set; }
    /// <summary>Day of the next month by which HCNS locks the previous month.</summary>
    public int LockDayOfMonth { get; set; }
    /// <summary>Whether the daily job recalculates the current and the previous open month for every employee.</summary>
    public bool AutoCalculationEnabled { get; set; }
    /// <summary>Whether a month without any quantitative data cannot be locked.</summary>
    public bool RequireQuantitativeData { get; set; } = true;
    /// <summary>Drawing revision reasons (master data codes, comma separated) that count as the designer's own error.</summary>
    public string InternalRevisionReasonCodes { get; set; } = string.Empty;
    /// <summary>Weekly payment run: last day a checked request joins the run, and the day it is paid (0 = Sunday).</summary>
    public int PaymentRunCutoffDay { get; set; }
    public int PaymentRunPayDay { get; set; }
    /// <summary>Hour of the cut-off day (company time) from which a checked request joins the next run.</summary>
    public int PaymentRunCutoffHour { get; set; } = DefaultPaymentRunCutoffHour;
    public const int DefaultPaymentRunCutoffHour = 17;
    /// <summary>Days after the month ends during which the employee can still complain.</summary>
    public int ComplaintDays { get; set; } = 2;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    /// <summary>Last change to a setting that changes scores; others do not ask for a recalculation.</summary>
    public DateTime ScoringUpdatedAt { get; set; } = DateTime.UtcNow;
    public int? UpdatedByUserId { get; set; }
    public byte[] RowVersion { get; set; } = [];
}

/// <summary>One of the KPI positions of PRD v2 section 6.</summary>
public class KpiPosition : IConcurrencyTracked
{
    public int Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string NameKey { get; set; } = string.Empty;
    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;
    /// <summary>Overrides <see cref="KpiSettings.QuantitativeSharePercent"/> for this position.</summary>
    public int? QuantitativeSharePercent { get; set; }
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public int? UpdatedByUserId { get; set; }
    public byte[] RowVersion { get; set; } = [];
    public List<KpiPositionRole> Roles { get; set; } = new();
    public List<KpiDefinition> Definitions { get; set; } = new();
}

/// <summary>A role whose holders are scored with the position's indicators. A role maps to one position.</summary>
public class KpiPositionRole
{
    public int Id { get; set; }
    public int KpiPositionId { get; set; }
    public KpiPosition KpiPosition { get; set; } = null!;
    public string RoleCode { get; set; } = string.Empty;
}

public class KpiDefinition : IConcurrencyTracked
{
    public int Id { get; set; }
    public string Code { get; set; } = string.Empty;
    /// <summary>Set for every catalogue row once the seeder has run.</summary>
    public int? KpiPositionId { get; set; }
    public KpiPosition? KpiPosition { get; set; }
    public int SortOrder { get; set; }
    public string NameKey { get; set; } = string.Empty;
    public string SourceModule { get; set; } = string.Empty;
    public string MetricCode { get; set; } = string.Empty;
    public decimal Weight { get; set; }
    public decimal? TargetValue { get; set; }
    /// <summary>Lower-is-better only: the value that scores 0. Empty means twice the target.</summary>
    public decimal? ZeroScoreValue { get; set; }
    public decimal? MinimumAcceptableScore { get; set; }
    public KpiTargetDirection TargetDirection { get; set; } = KpiTargetDirection.HigherIsBetter;
    public int Version { get; set; } = 1;
    public bool IsActive { get; set; } = true;
    public DateTime EffectiveFrom { get; set; } = DateTime.UtcNow;
    public DateTime? EffectiveTo { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public int CreatedByUserId { get; set; }
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public int UpdatedByUserId { get; set; }
    public byte[] RowVersion { get; set; } = [];
    public List<KpiScoreSnapshot> ScoreSnapshots { get; set; } = new();
}

/// <summary>One of the criteria the direct manager scores (QT-11 step 4).</summary>
public class KpiManagerCriterion : IConcurrencyTracked
{
    public int Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string NameKey { get; set; } = string.Empty;
    public decimal Weight { get; set; }
    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public int? UpdatedByUserId { get; set; }
    public byte[] RowVersion { get; set; } = [];
}

/// <summary>The direct manager's score of one employee for one month.</summary>
public class KpiManagerReview : IConcurrencyTracked
{
    public int Id { get; set; }
    public int KpiPeriodId { get; set; }
    public KpiPeriod KpiPeriod { get; set; } = null!;
    public int ReviewerUserId { get; set; }
    public ApplicationUser ReviewerUser { get; set; } = null!;
    public decimal Score { get; set; }
    /// <summary>Each criterion's code, name key, weight and score as scored, so a locked period is reproducible.</summary>
    public string CriteriaJson { get; set; } = "[]";
    public string? Comment { get; set; }
    public DateTime ReviewedAt { get; set; } = DateTime.UtcNow;
    public byte[] RowVersion { get; set; } = [];
}

public class KpiPeriod : IConcurrencyTracked
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public ApplicationUser User { get; set; } = null!;
    public int Year { get; set; }
    public int Month { get; set; }
    public string TimeZoneId { get; set; } = string.Empty;
    public KpiPeriodStatus Status { get; set; } = KpiPeriodStatus.Open;
    public DateTime PeriodStartUtc { get; set; }
    public DateTime PeriodEndUtc { get; set; }
    /// <summary>Position and department scored for this month; kept when the employee changes role later.</summary>
    public int? KpiPositionId { get; set; }
    public KpiPosition? KpiPosition { get; set; }
    public int? DepartmentRoleGroupId { get; set; }
    /// <summary>Frozen when the period is locked; an open period uses the current setting.</summary>
    public int? QuantitativeSharePercent { get; set; }
    public DateTime? LockedAt { get; set; }
    public int? LockedByUserId { get; set; }
    public ApplicationUser? LockedByUser { get; set; }
    public string? LockNote { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public byte[] RowVersion { get; set; } = [];
    public List<KpiScoreSnapshot> ScoreSnapshots { get; set; } = new();
    public KpiManagerReview? ManagerReview { get; set; }
    public List<KpiExclusion> Exclusions { get; set; } = new();
    public List<KpiComplaint> Complaints { get; set; } = new();
}

public enum KpiAppealStatus
{
    Open,
    Approved,
    Rejected,
    Resolved,
}

/// <summary>
/// A source record left out of one indicator of one month for a listed reason, once someone
/// other than the requester approves it (PRD v2 "loại trừ có duyệt").
/// </summary>
public class KpiExclusion : IConcurrencyTracked
{
    public int Id { get; set; }
    public int KpiPeriodId { get; set; }
    public KpiPeriod KpiPeriod { get; set; } = null!;
    public int KpiDefinitionId { get; set; }
    public KpiDefinition KpiDefinition { get; set; } = null!;
    public string RecordType { get; set; } = string.Empty;
    public int RecordId { get; set; }
    /// <summary>Code and name of the record when it was requested, so the list reads without the source.</summary>
    public string RecordCode { get; set; } = string.Empty;
    public string RecordName { get; set; } = string.Empty;
    /// <summary>Master data code of category <c>kpi_exclusion_reason</c>.</summary>
    public string ReasonCode { get; set; } = string.Empty;
    public string Note { get; set; } = string.Empty;
    public KpiAppealStatus Status { get; set; } = KpiAppealStatus.Open;
    public int RequestedByUserId { get; set; }
    public ApplicationUser RequestedByUser { get; set; } = null!;
    public DateTime RequestedAt { get; set; } = DateTime.UtcNow;
    public int? DecidedByUserId { get; set; }
    public ApplicationUser? DecidedByUser { get; set; }
    public DateTime? DecidedAt { get; set; }
    public string? DecisionNote { get; set; }
    public byte[] RowVersion { get; set; } = [];
}

/// <summary>The employee's objection to a month's result (QT-11). While open, the month cannot be locked.</summary>
public class KpiComplaint : IConcurrencyTracked
{
    public int Id { get; set; }
    public int KpiPeriodId { get; set; }
    public KpiPeriod KpiPeriod { get; set; } = null!;
    public string Content { get; set; } = string.Empty;
    public KpiAppealStatus Status { get; set; } = KpiAppealStatus.Open;
    public int CreatedByUserId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public int? ResolvedByUserId { get; set; }
    public ApplicationUser? ResolvedByUser { get; set; }
    public DateTime? ResolvedAt { get; set; }
    public string? Resolution { get; set; }
    public byte[] RowVersion { get; set; } = [];
}

public class KpiScoreSnapshot
{
    public long Id { get; set; }
    public int KpiPeriodId { get; set; }
    public KpiPeriod KpiPeriod { get; set; } = null!;
    public int KpiDefinitionId { get; set; }
    public KpiDefinition KpiDefinition { get; set; } = null!;
    public int UserId { get; set; }
    public ApplicationUser User { get; set; } = null!;
    public int DefinitionVersion { get; set; }
    public string DefinitionCode { get; set; } = string.Empty;
    public string DefinitionNameKey { get; set; } = string.Empty;
    /// <summary>The indicator's name in each language when the month was locked; empty while open.</summary>
    public string? DefinitionNamesJson { get; set; }
    public string SourceModule { get; set; } = string.Empty;
    public string MetricCode { get; set; } = string.Empty;
    public decimal DefinitionWeight { get; set; }
    public decimal? TargetValue { get; set; }
    public decimal? ZeroScoreValue { get; set; }
    public decimal? MinimumAcceptableScore { get; set; }
    public KpiTargetDirection TargetDirection { get; set; }
    public decimal? RawValue { get; set; }
    public decimal? Numerator { get; set; }
    public decimal? Denominator { get; set; }
    public decimal? Score { get; set; }
    public decimal? WeightedScore { get; set; }
    public KpiScoreStatus Status { get; set; }
    public string EvidenceJson { get; set; } = "{}";
    public DateTime CalculatedAt { get; set; } = DateTime.UtcNow;
}

public enum KpiTargetDirection
{
    HigherIsBetter = 0,
    LowerIsBetter = 1,
}

public enum KpiPeriodStatus
{
    Open = 0,
    Locked = 1,
}

public enum KpiScoreStatus
{
    /// <summary>Scored from source records.</summary>
    Available = 0,
    /// <summary>The source has no qualifying record in the period: skipped, weight shared out.</summary>
    MissingData = 1,
    /// <summary>The indicator has no target: blocks locking until the administrator sets one.</summary>
    MissingConfiguration = 2,
    /// <summary>Source records contradict each other: blocks locking until the data is corrected.</summary>
    DataError = 3,
    /// <summary>No calculation exists for this indicator yet: skipped, weight shared out.</summary>
    SourceUnavailable = 4,
}
