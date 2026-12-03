using System.ComponentModel.DataAnnotations;
using NihomeBackend.Models;

namespace NihomeBackend.Models.DTOs.Requests;

/// <summary>Numbers are nullable so a blank box is refused on its own field instead of read as 0.</summary>
public class UpdateKpiSettingsRequest : IConcurrencyRequest
{
    public int? QuantitativeSharePercent { get; set; }
    public decimal? ScoreFloor { get; set; }
    public decimal? ScoreCap { get; set; }
    public int? LockDayOfMonth { get; set; }
    public bool AutoCalculationEnabled { get; set; }
    public bool RequireQuantitativeData { get; set; } = true;
    public List<string> InternalRevisionReasonCodes { get; set; } = new();
    /// <summary>Day of the week, 0 = Sunday.</summary>
    public int? PaymentRunCutoffDay { get; set; }
    public int? PaymentRunPayDay { get; set; }
    public int? ComplaintDays { get; set; }
    public string? RowVersion { get; set; }
}

/// <summary>Adds a position, indicator or manager criterion, or renames and moves an existing one.</summary>
public class SaveKpiCatalogueItemRequest
{
    public KpiCatalogueKind Kind { get; set; }
    /// <summary>Empty for a new item.</summary>
    public int? Id { get; set; }
    /// <summary>New indicators only: the position they belong to and the calculation they use.</summary>
    public int? PositionId { get; set; }
    public string? MetricCode { get; set; }
    public int SortOrder { get; set; }
    /// <summary>Name by language. Vietnamese is required; the others are translated in Content translations.</summary>
    public Dictionary<string, string?> Names { get; set; } = new();
    /// <summary>Required for an existing item: the version the form was opened with.</summary>
    public string? RowVersion { get; set; }
}

public enum KpiCatalogueKind
{
    Position,
    Indicator,
    Criterion,
}

/// <summary>Saves one position: its rules, the roles scored with it and its indicators, together.</summary>
public class UpdateKpiPositionRequest : IConcurrencyRequest
{
    public bool IsActive { get; set; }
    public int? QuantitativeSharePercent { get; set; }
    [Required, StringLength(50)]
    public string EvaluatorRoleCode { get; set; } = string.Empty;
    public List<string> RoleCodes { get; set; } = new();
    public List<UpdateKpiIndicatorRequest> Indicators { get; set; } = new();
    public string? RowVersion { get; set; }
}

public class UpdateKpiIndicatorRequest : IConcurrencyRequest
{
    public int Id { get; set; }
    public decimal? Weight { get; set; }
    public decimal? TargetValue { get; set; }
    public decimal? ZeroScoreValue { get; set; }
    public decimal? MinimumAcceptableScore { get; set; }
    public KpiTargetDirection TargetDirection { get; set; }
    public bool IsActive { get; set; }
    public string? RowVersion { get; set; }
}

public class UpdateKpiManagerCriteriaRequest
{
    public List<UpdateKpiManagerCriterionRequest> Criteria { get; set; } = new();
}

public class UpdateKpiManagerCriterionRequest : IConcurrencyRequest
{
    public int Id { get; set; }
    public decimal Weight { get; set; }
    public bool IsActive { get; set; }
    public string? RowVersion { get; set; }
}

public class SaveKpiManagerReviewRequest : IConcurrencyRequest
{
    public int UserId { get; set; }
    public List<KpiCriterionScoreRequest> Scores { get; set; } = new();
    [StringLength(2000)]
    public string? Comment { get; set; }
    /// <summary>The review being replaced; empty for the first review of the period.</summary>
    public string? RowVersion { get; set; }
}

public class KpiCriterionScoreRequest
{
    public string Code { get; set; } = string.Empty;
    public decimal Score { get; set; }
}

public class CalculateKpiPeriodRequest
{
    [Range(2020, 2100)]
    public int Year { get; set; }
    [Range(1, 12)]
    public int Month { get; set; }
    public int? UserId { get; set; }
}

public class LockKpiPeriodRequest : IConcurrencyRequest
{
    public int? UserId { get; set; }

    [Required, StringLength(1000, MinimumLength = 3)]
    public string Note { get; set; } = string.Empty;
    public string? RowVersion { get; set; }
}

public class LockAllKpiPeriodsRequest
{
    [Required, StringLength(1000, MinimumLength = 3)]
    public string Note { get; set; } = string.Empty;
}

public class RequestKpiExclusionRequest
{
    public int UserId { get; set; }
    [Required, StringLength(80)]
    public string IndicatorCode { get; set; } = string.Empty;
    [Required, StringLength(60)]
    public string RecordType { get; set; } = string.Empty;
    public int RecordId { get; set; }
    [Required, StringLength(50)]
    public string ReasonCode { get; set; } = string.Empty;
    [Required, StringLength(1000, MinimumLength = 3)]
    public string Note { get; set; } = string.Empty;
}

public class DecideKpiExclusionRequest
{
    public bool Approve { get; set; }
    [Required, StringLength(1000, MinimumLength = 3)]
    public string Note { get; set; } = string.Empty;
}

public class FileKpiComplaintRequest
{
    [Required, StringLength(2000, MinimumLength = 3)]
    public string Content { get; set; } = string.Empty;
}

public class ResolveKpiComplaintRequest
{
    [Required, StringLength(2000, MinimumLength = 3)]
    public string Resolution { get; set; } = string.Empty;
}
