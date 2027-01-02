using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;

namespace NihomeBackend.Services;

/// <summary>
/// M4 Site Diary (Nhật ký công trình / NIH-142) service — owns CRUD,
/// the Draft → Submitted → Confirmed lifecycle, and bulk delete.
/// </summary>
public interface ISiteDiaryService
{
    Task<SiteDiaryListResponse> ListAsync(SiteDiaryListParams parameters, CancellationToken ct = default,
        IReadOnlySet<int>? accessibleProjectIds = null);
    Task<SiteDiaryPhotoResponse?> UploadPhotoAsync(int id, UploadSiteDiaryPhotoRequest request, int actor, CancellationToken ct);
    Task<ProjectDocumentDownload?> DownloadPhotoAsync(int id, int photoId, int actor, CancellationToken ct);
    Task<bool> RemovePhotoAsync(int id, int photoId, int actor, CancellationToken ct);
    Task<SiteDiaryReportResponse> ReportAsync(int projectId, string period, DateOnly? anchor, bool showProgress, CancellationToken ct);
    Task<SiteDiaryResponse?> GetAsync(int id, CancellationToken ct = default);
    Task<SiteDiaryResponse> CreateAsync(CreateSiteDiaryRequest request, int callerUserId, CancellationToken ct = default);
    Task<SiteDiaryResponse?> UpdateAsync(int id, UpdateSiteDiaryRequest request, int callerUserId, CancellationToken ct = default);
    Task<SiteDiaryResponse> SubmitAsync(int id, int callerUserId, CancellationToken ct = default);
    Task<SiteDiaryResponse> ConfirmAsync(int id, int callerUserId, CancellationToken ct = default);
    Task<SiteDiaryResponse> ReopenAsync(int id, int callerUserId, CancellationToken ct = default);
    Task<bool> ArchiveAsync(int id, string reason, int callerUserId, bool hasConfirm, CancellationToken ct = default);
    Task<SiteDiaryBulkArchiveResponse> BulkArchiveAsync(
        IReadOnlyList<int> ids, string reason, int callerUserId, bool hasConfirm, CancellationToken ct = default);
    Task<SiteDiaryResponse?> RestoreAsync(int id, int callerUserId, bool hasConfirm, CancellationToken ct = default);
    Task<DeletionImpactResponse?> GetDeletionImpactAsync(int id, CancellationToken ct = default);
    /// <summary>Permanent delete of an archived diary, confirmed against the recomputed plan.</summary>
    Task<bool> PurgeAsync(int id, ConfirmDeletionRequest request, int callerUserId, CancellationToken ct = default);
}

public class SiteDiaryOperationException(string message, string? code = null) : Exception(message)
{
    /// <summary>A stable code the UI maps to a translated message; null for older rules.</summary>
    public string? Code { get; } = code;
}
