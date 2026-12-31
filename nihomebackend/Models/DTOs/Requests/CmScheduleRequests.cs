using System.ComponentModel.DataAnnotations;
namespace NihomeBackend.Models.DTOs.Requests;

public sealed class CmScheduleDraftRequest
{
    [Required, StringLength(2000, MinimumLength = 3)] public string ChangeReason { get; set; } = string.Empty;
    [Required, StringLength(1000, MinimumLength = 3)] public string WeightBasisNote { get; set; } = string.Empty;
    [Range(1, int.MaxValue)] public int SiteManagerUserId { get; set; }
    [Range(1, int.MaxValue)] public int? ScheduleExtensionRequestId { get; set; }
    [Range(1, int.MaxValue)] public int? VariationOrderId { get; set; }
    [Required, MinLength(1), MaxLength(7)] public List<int> WorkingDaysOfWeek { get; set; } = [1, 2, 3, 4, 5, 6];
    [Required, MaxLength(500)] public List<DateOnly> NonWorkingDates { get; set; } = [];
    [Required, MinLength(1), MaxLength(2000)] public List<CmSchedulePlanRequest> Items { get; set; } = [];
}
public sealed class CmSchedulePlanRequest
{
    [Range(1, int.MaxValue)] public int TaskId { get; set; }
    public DateOnly PlannedStart { get; set; }
    public DateOnly PlannedEnd { get; set; }
    [Range(typeof(decimal), "0", "100")] public decimal Weight { get; set; }
    public bool IsMilestone { get; set; }
}
public sealed class CmScheduleDecisionRequest
{
    [Required] public string RowVersion { get; set; } = string.Empty;
    public bool Approve { get; set; }
    [StringLength(2000)] public string? Note { get; set; }
}
public sealed class CmRecoveryRequest
{
    [Required] public string RowVersion { get; set; } = string.Empty;
    [Required, StringLength(2000, MinimumLength = 3)] public string Explanation { get; set; } = string.Empty;
    [Required, StringLength(4000, MinimumLength = 3)] public string RecoveryPlan { get; set; } = string.Empty;
    public DateOnly DueDate { get; set; }
}

public sealed class CmActualUpdateRequest
{
    [Required] public DateTime? ExpectedUpdatedAt { get; set; }
    [Required, Range(0, 100)] public int? ProgressPercent { get; set; }
    /// <summary>Omitted keeps the recorded start, or today at the first report.</summary>
    public DateOnly? ActualStart { get; set; }
    /// <summary>Read at 100% only; omitted means today.</summary>
    public DateOnly? ActualEnd { get; set; }
}

public sealed class CmScheduleSubmitRequest
{
    [Required] public string RowVersion { get; set; } = string.Empty;
    [Required] public string PreviewToken { get; set; } = string.Empty;
}
