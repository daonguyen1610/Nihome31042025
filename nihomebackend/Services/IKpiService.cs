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
    Task<IReadOnlyList<KpiUserOptionResponse>> ListEligibleUsersAsync(int callerUserId, CancellationToken ct = default);
    Task<KpiConfigurationResponse> GetConfigurationAsync(CancellationToken ct = default);
    Task<KpiSettingsResponse> UpdateSettingsAsync(UpdateKpiSettingsRequest request, int callerUserId, CancellationToken ct = default);
    Task<KpiPositionResponse?> UpdatePositionAsync(int id, UpdateKpiPositionRequest request, int callerUserId, CancellationToken ct = default);
    Task<IReadOnlyList<KpiManagerCriterionResponse>> UpdateManagerCriteriaAsync(UpdateKpiManagerCriteriaRequest request, int callerUserId, CancellationToken ct = default);
    Task<KpiDashboardResponse> CalculateAsync(int year, int month, int userId, int callerUserId, CancellationToken ct = default);
    Task<KpiDashboardResponse?> GetDashboardAsync(int year, int month, int userId, int callerUserId, CancellationToken ct = default);
    Task<bool> CanViewAsync(int callerUserId, int userId, CancellationToken ct = default);
    Task<KpiDashboardResponse> ReviewAsync(int year, int month, SaveKpiManagerReviewRequest request, int callerUserId, CancellationToken ct = default);
    Task<KpiDashboardResponse?> LockAsync(int year, int month, LockKpiPeriodRequest request, int callerUserId, CancellationToken ct = default);
    Task<KpiLockReadinessResponse> GetLockReadinessAsync(int year, int month, CancellationToken ct = default);
    Task<KpiLockAllResponse> LockAllAsync(int year, int month, LockAllKpiPeriodsRequest request, int callerUserId, CancellationToken ct = default);
}
