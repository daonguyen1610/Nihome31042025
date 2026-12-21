using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;

namespace NihomeBackend.Services;

public sealed class RollingPlanException(string code, string message, string? field = null, object? parameters = null) : Exception(message)
{
    public string Code { get; } = code;
    public string? Field { get; } = field;
    /// <summary>Values the localized message needs, sent as <c>params</c> in the error body.</summary>
    public object? Parameters { get; } = parameters;
}

public static class RollingPlanCodes
{
    public const string WeekInvalid = "ROLLING_PLAN_WEEK_INVALID";
    public const string NoBaseline = "ROLLING_PLAN_NO_BASELINE";
    public const string Exists = "ROLLING_PLAN_EXISTS";
    public const string LineInvalid = "ROLLING_PLAN_LINE_INVALID";
    public const string CauseRequired = "ROLLING_PLAN_CAUSE_REQUIRED";
    public const string Closed = "ROLLING_PLAN_CLOSED";
    public const string CauseNotAllowed = "ROLLING_PLAN_CAUSE_NOT_ALLOWED";
    public const string LineLocked = "ROLLING_PLAN_LINE_LOCKED";
    public const string TaskInRollingPlan = "CONSTRUCTION_TASK_IN_ROLLING_PLAN";
}

/// <summary>The two-week look-ahead plan of a Project's site team (spec 005, User Story 10).</summary>
public interface IRollingPlanService
{
    Task<List<RollingPlanSummaryResponse>> ListAsync(int projectId, CancellationToken ct, ConstructionProjectPage? page = null);
    /// <summary>Suggested lines for a week; without <paramref name="weekStart"/> the current week of the site time zone.</summary>
    Task<RollingPlanPrefillResponse> PrefillAsync(int projectId, DateOnly? weekStart, CancellationToken ct);
    Task<RollingPlanResponse?> GetAsync(int projectId, int id, CancellationToken ct);
    Task<RollingPlanResponse> CreateAsync(int projectId, RollingPlanCreateRequest request, int userId, CancellationToken ct);
    Task<RollingPlanResponse?> UpdateAsync(int projectId, int id, RollingPlanUpdateRequest request, int userId, CancellationToken ct);
    Task<RollingPlanResponse?> SetLateCauseAsync(int projectId, int id, int lineId, RollingPlanLateCauseRequest request, int userId, CancellationToken ct);
    /// <summary>Fixes the actual % and the delay threshold of every plan whose week is over. Safe to call again and from two places at once.</summary>
    Task FreezeDueAsync(int? projectId, CancellationToken ct);
}
