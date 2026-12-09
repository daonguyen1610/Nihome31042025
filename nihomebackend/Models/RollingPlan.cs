namespace NihomeBackend.Models;

/// <summary>The two-week look-ahead plan of one Project for one week (spec 005, User Story 10).</summary>
public sealed class RollingPlan : IConcurrencyTracked
{
    public const int MaxTextLength = 1000;

    public int Id { get; set; }
    public int OperationalProjectId { get; set; }
    public OperationalProject OperationalProject { get; set; } = null!;
    /// <summary>The Monday the plan starts; the window runs to <c>WeekStart + 13</c>.</summary>
    public DateOnly WeekStart { get; set; }
    /// <summary>The published CM schedule the plan was made from; edits check tasks against this version.</summary>
    public int BaselineId { get; set; }
    public CmScheduleBaseline Baseline { get; set; } = null!;
    public int CreatedByUserId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public int UpdatedByUserId { get; set; }
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    /// <summary>Set once when the week is over: the actual % and the delay threshold are then fixed.</summary>
    public DateTime? FrozenAt { get; set; }
    public decimal? ThresholdPercent { get; set; }
    public byte[] RowVersion { get; set; } = [];
    public List<RollingPlanLine> Lines { get; set; } = [];

    public bool IsClosed => FrozenAt.HasValue;
}

public sealed class RollingPlanLine
{
    public int Id { get; set; }
    public int RollingPlanId { get; set; }
    public RollingPlan RollingPlan { get; set; } = null!;
    public int TaskId { get; set; }
    public ConstructionTask Task { get; set; } = null!;
    public int ResponsibleUserId { get; set; }
    public decimal ExpectedWeek1Percent { get; set; }
    public decimal ExpectedWeek2Percent { get; set; }
    public string? Obstacle { get; set; }
    public string? LateCause { get; set; }
    public int? LateCauseByUserId { get; set; }
    public DateTime? LateCauseAt { get; set; }
    /// <summary>The task's actual % when the plan closed; null when no actual report existed.</summary>
    public int? ActualPercentFrozen { get; set; }
}
