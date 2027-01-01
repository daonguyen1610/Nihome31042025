using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Services.HardDelete;

namespace NihomeBackend.Services;

/// <summary>
/// Thrown for expected business-rule violations in the Tender workflow —
/// deadline in the past, editing locked fields on a submitted tender, etc.
/// Controller converts to HTTP 400.
/// </summary>
public class TenderOperationException(string message, string? code = null, string? field = null, int status = 400) : Exception(message)
{
    public int Status { get; } = status;
    public string? Code { get; } = code;
    public string? Field { get; } = field;
}

public sealed record TenderChecklistFileReference(
    string FilePath,
    string OriginalFileName);

/// <summary>
/// Tender (Gói thầu) service — CRUD, auto-generated preparation checklist
/// on create, and status-aware edit rules. Result-transition workflow
/// (Mark Won / Mark Lost + auto-create Contract) ships with the detail
/// slice (NIH-97).
/// </summary>
public interface ITenderService
{
    /// <summary>Refuses an archived tender before an upload is stored.</summary>
    Task EnsureNotArchivedAsync(int tenderId, CancellationToken ct = default);

    Task<TenderStatisticsResponse> StatisticsAsync(TenderStatisticsParams parameters, CancellationToken ct = default);
    Task<IReadOnlyList<TenderAssigneeOptionResponse>> ListReportPreparersAsync(CancellationToken ct = default);
    Task<IReadOnlyList<TenderCustomerOptionResponse>> ListReportCustomersAsync(CancellationToken ct = default);

    Task<TenderListResponse> ListAsync(TenderListParams parameters, CancellationToken ct = default);

    Task<TenderResponse?> GetAsync(int id, CancellationToken ct = default);

    Task<IReadOnlyList<TenderAssigneeOptionResponse>> ListAssigneeOptionsAsync(
        CancellationToken ct = default);

    Task<TenderResponse> CreateAsync(CreateTenderRequest request, int callerUserId, CancellationToken ct = default);

    Task<TenderResponse?> UpdateAsync(int id, UpdateTenderRequest request, int callerUserId,
        CancellationToken ct = default, Func<int, Task<bool>>? canViewNewProject = null);

    Task<DeletionImpactResponse?> GetDeletionImpactAsync(int id, CancellationToken ct = default);

    Task<HardDeleteOperationResult?> DeleteAsync(
        int id,
        ConfirmDeletionRequest request,
        int callerUserId,
        CancellationToken ct = default);

    // ------------- NIH-97 Detail-page workflow -------------

    /// <summary>
    /// Inline-edit a single checklist row (status / owner / deadline). Only
    /// non-null fields on the request are applied; explicit clears are opted
    /// in via the <c>Clear*</c> flags. Returns the refreshed tender detail
    /// or <c>null</c> when either the tender or the checklist item is
    /// missing (or does not belong to the tender).
    /// </summary>
    Task<TenderResponse?> UpdateChecklistItemAsync(int tenderId, int itemId,
        UpdateTenderChecklistItemRequest request, int callerUserId, CancellationToken ct = default, string? rowVersion = null);

    Task<TenderResponse?> CreateChecklistItemAsync(int tenderId,
        CreateTenderChecklistItemRequest request, int callerUserId, CancellationToken ct = default, string? rowVersion = null);

    Task<TenderResponse?> DeleteChecklistItemAsync(int tenderId, int itemId,
        int callerUserId, CancellationToken ct = default, string? rowVersion = null);

    /// <summary>
    /// Attach an uploaded file to one checklist row. File writing is handled
    /// by the controller; this method only persists metadata + flips the
    /// item to <see cref="TenderChecklistItemStatus.Done"/> when the row is
    /// still un-started/preparing. Returns the refreshed tender or null on
    /// missing tender/item.
    /// </summary>
    Task<TenderResponse?> AttachChecklistFileAsync(int tenderId, int itemId,
        string filePath, string originalFileName, long fileSize, string contentType,
        string sha256, int callerUserId, CancellationToken ct = default, string? rowVersion = null);

    Task<TenderResponse?> AttachChecklistFileAsync(int tenderId, int itemId,
        string filePath, string originalFileName, int callerUserId, CancellationToken ct = default, string? rowVersion = null);

    /// <summary>
    /// Returns the file metadata for one checklist row, or null when the
    /// tender, row, or file reference is missing.
    /// </summary>
    Task<TenderChecklistFileReference?> GetChecklistFileAsync(
        int tenderId, int itemId, CancellationToken ct = default);

    Task<bool> IsChecklistFileAttachedAsync(
        int tenderId, int itemId, string filePath, CancellationToken ct = default);

    Task<TenderResponse?> AttachInvitationDocumentAsync(int tenderId, string filePath,
        string originalFileName, long fileSize, string contentType, string sha256,
        int callerUserId, CancellationToken ct = default);

    Task<TenderChecklistFileReference?> GetInvitationDocumentAsync(
        int tenderId, int documentId, CancellationToken ct = default);

    Task<bool> IsInvitationDocumentAttachedAsync(
        int tenderId, string filePath, CancellationToken ct = default);

    /// <summary>
    /// Attach the fixed <c>TemplateCode=capability</c> checklist row to a
    /// <c>capability_documents</c> library entry. Project-specific rows must
    /// use direct uploads. The library file path is copied onto the checklist
    /// row and the row moves to <see cref="TenderChecklistItemStatus.Done"/>.
    /// Returns the refreshed tender, or null when the tender is missing.
    /// Throws <see cref="TenderOperationException"/> on validation failures
    /// (unknown item / document, non-capability item, or an item that doesn't
    /// belong to the tender).
    /// </summary>
    Task<TenderResponse?> AttachChecklistFromLibraryAsync(int tenderId,
        AttachTenderChecklistFromLibraryRequest request, int callerUserId, CancellationToken ct = default, string? rowVersion = null);

    /// <summary>
    /// Sales-Manager transition to <see cref="TenderStatus.Won"/>. Requires
    /// a linked opportunity. Sets <c>ClosedAt = now</c>. Throws when the
    /// current status is terminal or the opportunity is unknown.
    /// </summary>
    Task<TenderResponse?> MarkWonAsync(int tenderId, MarkTenderWonRequest request,
        int callerUserId, CancellationToken ct = default);

    /// <summary>
    /// Sales-Manager transition to <see cref="TenderStatus.Lost"/>. Requires
    /// a reason code from master-data category <c>opportunity_lost_reason</c>.
    /// Sets <c>ClosedAt = now</c>. Throws when the current status is terminal.
    /// </summary>
    Task<TenderResponse?> MarkLostAsync(int tenderId, MarkTenderLostRequest request,
        int callerUserId, CancellationToken ct = default);

    Task<TenderResponse?> TransitionAsync(int tenderId, TransitionTenderRequest request,
        int callerUserId, CancellationToken ct = default);

    /// <summary>People who may approve finishing the current stage (role from Luồng duyệt), excluding the caller and preparer.</summary>
    Task<TenderStageApproverOptionsResponse?> ListStageApproverOptionsAsync(int tenderId, int callerUserId,
        CancellationToken ct = default);

    Task<TenderResponse?> RequestStageApprovalAsync(int tenderId, RequestTenderStageApprovalRequest request,
        int callerUserId, CancellationToken ct = default);

    /// <summary>Only the assigned approver, who is neither the requester nor the preparer, advances the stage.</summary>
    Task<TenderResponse?> ApproveStageAsync(int tenderId, TenderStageDecisionRequest request,
        int callerUserId, CancellationToken ct = default, int? actedByUserId = null);

    /// <summary>The assigned approver sends the stage back with a required reason; the stage stays.</summary>
    Task<TenderResponse?> ReturnStageAsync(int tenderId, TenderStageDecisionRequest request,
        int callerUserId, CancellationToken ct = default, int? actedByUserId = null);

    Task<TenderReadinessResponse?> GetReadinessAsync(int tenderId, int callerUserId,
        CancellationToken ct = default);

    Task<TenderResponse?> SubmitAsync(int tenderId, SubmitTenderRequest request,
        int callerUserId, CancellationToken ct = default);

    /// <summary>
    /// Ordered (newest-first) audit-log slice for the History tab.
    /// Returns <c>null</c> when the tender doesn't exist so the controller
    /// can 404 without leaking existence.
    /// </summary>
    Task<List<TenderTimelineEvent>?> GetTimelineAsync(int tenderId, int limit, CancellationToken ct = default);
}
