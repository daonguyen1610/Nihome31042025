namespace NihomeBackend.Models.DTOs.Responses;

public sealed record RollingPlanSummaryResponse(int Id, DateOnly WeekStart, bool IsClosed, int LineCount, int LateLineCount, string? CreatedByName);

public sealed record RollingPlanLineResponse(int Id, int TaskId, string? Wbs, string TaskName, int ResponsibleUserId, string? ResponsibleName,
    decimal ExpectedWeek1Percent, decimal ExpectedWeek2Percent, string? Obstacle, string? LateCause,
    int? ActualPercent, bool IsActualFrozen, bool HasActual, decimal? Deviation, bool IsLate, bool NeedsCause, bool IsCancelledTask);

public sealed record RollingPlanResponse(int Id, int OperationalProjectId, DateOnly WeekStart, DateOnly WindowEnd, bool IsClosed,
    decimal ThresholdPercent, string RowVersion, bool NextWeekPlanExists, List<RollingPlanLineResponse> Lines);

public sealed record RollingPlanSuggestedLine(int TaskId, string? Wbs, string TaskName, DateOnly PlannedStart, DateOnly PlannedEnd, int ProgressPercent, bool CarriedOver);

public sealed record RollingPlanMember(int UserId, string Name);

public sealed record RollingPlanMissingCause(int LineId, string TaskName, decimal Deviation);

public sealed record RollingPlanPrefillResponse(DateOnly WeekStart, decimal ThresholdPercent, List<RollingPlanSuggestedLine> Lines,
    List<RollingPlanMember> Members, List<RollingPlanMissingCause> MissingCauses);
