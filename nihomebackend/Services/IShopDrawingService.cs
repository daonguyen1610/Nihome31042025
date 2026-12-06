using Microsoft.AspNetCore.Http;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;

namespace NihomeBackend.Services;

/// <summary>
/// M2 Shop Drawing service (NIH-116 slice 1). Owns CRUD + state-machine
/// enforcement + per-discipline auto document-code allocation + bulk
/// delete for drafts. IFC bundle bridge lands in NIH-118.
/// </summary>
public interface IShopDrawingService
{
    Task<ShopDrawingListResponse> ListAsync(
        ShopDrawingListParams parameters,
        CancellationToken ct = default,
        IReadOnlySet<string>? accessibleDisciplines = null);
    Task<ShopDrawingResponse?> GetAsync(int id, CancellationToken ct = default);
    Task<ShopDrawingResponse> CreateAsync(CreateShopDrawingRequest request, int callerUserId, CancellationToken ct = default);
    Task<ShopDrawingResponse?> UpdateAsync(int id, UpdateShopDrawingRequest request, int callerUserId, CancellationToken ct = default);
    /// <summary>Starts a new Rev of a released drawing; the released one stays in force until the new Rev is released.</summary>
    Task<ShopDrawingResponse?> CreateRevisionAsync(int id, CreateShopDrawingRevisionRequest request, int callerUserId, CancellationToken ct = default);
    Task<bool> DeleteAsync(int id, CancellationToken ct = default);
    Task<ShopDrawingBulkDeleteResponse> BulkDeleteAsync(IReadOnlyList<int> ids, CancellationToken ct = default);
    Task<ShopDrawingResponse?> TransitionStatusAsync(int id, TransitionShopDrawingStatusRequest request, int callerUserId, CancellationToken ct = default);

    /// <summary>Upload a file and attach it to an existing shop drawing.</summary>
    Task<ShopDrawingResponse?> UploadFileAsync(int id, IFormFile file, int callerUserId, CancellationToken ct = default);

    // Resolve an already-loaded drawing with the same managed-path rules used by downloads.
    ManagedDocumentContent? ResolvePrimaryContent(ShopDrawing drawing);
    Task<ManagedDocumentContent?> GetContentAsync(int id, CancellationToken ct = default);
}

/// <summary>
/// Domain-level operation failure — controllers translate to 400.
/// Mirrors the pattern from <see cref="BasicDesignDocOperationException"/>.
/// </summary>
public class ShopDrawingOperationException(string message, string? code = null) : Exception(message)
{
    /// <summary>Stable code for the client, set on the new-Rev errors.</summary>
    public string? Code { get; } = code;
}
