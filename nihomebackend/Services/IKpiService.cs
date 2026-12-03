using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;

namespace NihomeBackend.Services;

/// <summary>A refused KPI operation with a stable code, the field it concerns and whether it is a permission refusal.</summary>
public sealed class KpiOperationException(string code, string message, string? field = null, bool forbidden = false)
    : Exception(message)
{
    public string Code { get; } = code;
    public string? Field { get; } = field;
    public bool Forbidden { get; } = forbidden;
}

public interface IKpiService
{
    /// <summary>Employees of the month; without a month, the people with a KPI position today.</summary>
    Task<IReadOnlyList<KpiUserOptionResponse>> ListEligibleUsersAsync(int? year, int? month, int callerUserId, CancellationToken ct = default);
    Task<KpiConfigurationResponse> GetConfigurationAsync(CancellationToken ct = default);
    Task<KpiSettingsResponse> UpdateSettingsAsync(UpdateKpiSettingsRequest request, int callerUserId, CancellationToken ct = default);
    Task<int> SaveCatalogueItemAsync(SaveKpiCatalogueItemRequest request, int callerUserId, CancellationToken ct = default);
    Task<KpiPositionResponse?> UpdatePositionAsync(int id, UpdateKpiPositionRequest request, int callerUserId, CancellationToken ct = default);
    Task<IReadOnlyList<KpiManagerCriterionResponse>> UpdateManagerCriteriaAsync(UpdateKpiManagerCriteriaRequest request, int callerUserId, CancellationToken ct = default);
    Task<KpiDashboardResponse> CalculateAsync(int year, int month, int userId, int callerUserId, CancellationToken ct = default);
    /// <summary>Calculates every open period of the month the caller may see.</summary>
    Task<KpiCalculateAllResponse> CalculateAllAsync(int year, int month, int callerUserId, CancellationToken ct = default);
    /// <summary>Daily job: records this month's positions and, when enabled, scores this and the previous open month.</summary>
    Task RunDailyAsync(CancellationToken ct = default);
    Task<KpiDashboardResponse?> GetDashboardAsync(int year, int month, int userId, int callerUserId, CancellationToken ct = default);
    Task<KpiDashboardResponse> RequestExclusionAsync(int year, int month, RequestKpiExclusionRequest request, int callerUserId, CancellationToken ct = default);
    Task<KpiExclusionDecisionResponse> GetExclusionAsync(int id, int callerUserId, CancellationToken ct = default);
    Task<KpiDashboardResponse?> DecideExclusionAsync(int id, DecideKpiExclusionRequest request, int callerUserId, CancellationToken ct = default);
    Task<KpiDashboardResponse> FileComplaintAsync(int year, int month, FileKpiComplaintRequest request, int callerUserId, CancellationToken ct = default);
    Task<KpiDashboardResponse> ResolveComplaintAsync(int id, ResolveKpiComplaintRequest request, int callerUserId, CancellationToken ct = default);
    Task<bool> CanViewAsync(int year, int month, int callerUserId, int userId, CancellationToken ct = default);
    Task<KpiDashboardResponse> ReviewAsync(int year, int month, SaveKpiManagerReviewRequest request, int callerUserId, CancellationToken ct = default);
    Task<KpiDashboardResponse?> LockAsync(int year, int month, LockKpiPeriodRequest request, int callerUserId, CancellationToken ct = default);
    Task<KpiLockReadinessResponse> GetLockReadinessAsync(int year, int month, int callerUserId, CancellationToken ct = default);
    Task<KpiLockAllResponse> LockAllAsync(int year, int month, LockAllKpiPeriodsRequest request, int callerUserId, CancellationToken ct = default);
}
