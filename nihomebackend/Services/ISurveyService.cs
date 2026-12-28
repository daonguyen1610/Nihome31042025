using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;

namespace NihomeBackend.Services;

/// <summary>
/// Thrown for expected business-rule violations in the Survey workflow.
/// Controller converts to HTTP 400.
/// </summary>
public class SurveyOperationException(string message, string? code = null, object? parameters = null) : Exception(message)
{
    public const string GateEvidenceCode = "SURVEY_GATE1_EVIDENCE";
    public string? Code { get; } = code;
    public object? Parameters { get; } = parameters;
}

/// <summary>
/// Survey CRUD, filtering, detail projection, and timeline service.
/// </summary>
public interface ISurveyService
{
    Task<SurveyListResponse> ListAsync(
        SurveyListParams parameters, int callerUserId, bool canViewAll,
        CancellationToken ct = default);

    Task<SurveyResponse?> GetAsync(
        int id, int callerUserId, bool canViewAll, CancellationToken ct = default);

    Task<SurveyResponse> CreateAsync(
        CreateSurveyRequest request, int callerUserId, bool canManageAll = false,
        CancellationToken ct = default);

    /// <summary>
    /// Update a survey. Every text field on the request is applied; the
    /// caller is expected to send the full projection. Media / drive-sync
    /// fields are managed by NIH-101 endpoints, not by this write path.
    /// Returns <c>null</c> when the row does not exist.
    /// </summary>
    Task<SurveyResponse?> UpdateAsync(
        int id, UpdateSurveyRequest request, int callerUserId, bool canManageAll = false,
        CancellationToken ct = default);

    /// <summary>
    /// Deletes a survey after all managed media has been removed through its
    /// resource-bound endpoint. Returns <c>false</c> when the row does not exist.
    /// </summary>
    /// <summary>
    /// Records that the survey took place (or reopens it). Null when the survey is
    /// missing or outside the caller's scope.
    /// </summary>
    Task<SurveyResponse?> SetCompletedAsync(
        int id, bool completed, int callerUserId, bool canManageAll = false, CancellationToken ct = default);

    Task<bool> DeleteAsync(
        int id, int callerUserId, bool canManageAll, CancellationToken ct = default);

    /// <summary>
    /// Ordered (newest-first) audit-log slice for the NIH-101 History tab.
    /// Returns <c>null</c> when the survey does not exist so the controller
    /// can 404 without leaking existence.
    /// </summary>
    Task<List<SurveyTimelineEvent>?> GetTimelineAsync(
        int id, int limit, int callerUserId, bool canViewAll,
        CancellationToken ct = default);

    Task<bool> CanAccessAsync(
        int id, int callerUserId, bool canAccessAll, CancellationToken ct = default);
}
