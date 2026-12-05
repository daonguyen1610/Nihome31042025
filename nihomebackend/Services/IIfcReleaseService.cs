using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;

namespace NihomeBackend.Services;

/// <summary>
/// M2 IFC Release service (NIH-118 slice 1). Owns the release aggregate:
/// header CRUD, item/recipient management, per-recipient acknowledgement,
/// and the approval chain whose last step (<see cref="ApproveAsync"/>) flips every
/// bundled <see cref="Models.ShopDrawing"/> to
/// <see cref="Models.ShopDrawingStatus.Released"/>, the only writer for
/// that state.
/// </summary>
public interface IIfcReleaseService
{
    Task<IfcReleaseListResponse> ListAsync(IfcReleaseListParams parameters, CancellationToken ct = default,
        int? viewerUserId = null);
    Task<IfcReleaseResponse?> GetAsync(int id, CancellationToken ct = default, int? viewerUserId = null);
    Task<IfcReleaseResponse> CreateAsync(CreateIfcReleaseRequest request, int callerUserId, CancellationToken ct = default);
    Task<IfcReleaseResponse?> UpdateAsync(int id, UpdateIfcReleaseRequest request, int callerUserId, CancellationToken ct = default);
    Task<bool> DeleteAsync(int id, CancellationToken ct = default);
    Task<IfcReleaseResponse> AddItemsAsync(int id, AddIfcReleaseItemsRequest request, int callerUserId, CancellationToken ct = default);
    Task<IfcReleaseResponse> RemoveItemAsync(int id, int itemId, int callerUserId, CancellationToken ct = default);
    Task<IfcReleaseResponse> AddRecipientAsync(int id, AddIfcReleaseRecipientRequest request, int callerUserId, CancellationToken ct = default);
    Task<IfcReleaseResponse> RemoveRecipientAsync(int id, int recipientId, int callerUserId, CancellationToken ct = default);
    Task<IfcReleaseResponse> AcknowledgeRecipientAsync(int id, int recipientId, AcknowledgeIfcReleaseRecipientRequest request, int callerUserId, CancellationToken ct = default);
    Task<IfcReleaseApprovalChainResponse?> ApprovalChainAsync(int id, int callerUserId, CancellationToken ct = default);
    Task<IfcReleaseResponse> SubmitAsync(int id, SubmitIfcReleaseRequest request, int callerUserId, CancellationToken ct = default);
    Task<IfcReleaseResponse> ApproveAsync(int id, IfcReleaseDecisionRequest request, int holderUserId, int clickerUserId, CancellationToken ct = default);
    Task<IfcReleaseResponse> ReturnAsync(int id, IfcReleaseDecisionRequest request, int holderUserId, int clickerUserId, CancellationToken ct = default);
    Task<IfcReleaseResponse> WithdrawAsync(int id, WithdrawIfcReleaseRequest request, int callerUserId, CancellationToken ct = default);
    Task<ManagedDocumentContent?> GetItemContentAsync(int id, int itemId, CancellationToken ct = default);
    Task<IfcReleaseResponse> CancelAsync(int id, int callerUserId, CancellationToken ct = default);
}

public class IfcReleaseOperationException(string message, string? code = null, string? drawingCode = null,
    IReadOnlyDictionary<string, object>? context = null) : Exception(message)
{
    public string? Code { get; } = code;
    public string? DrawingCode { get; } = drawingCode;
    /// <summary>What the message names (step, person, drawings, recipient), for the localized text.</summary>
    public IReadOnlyDictionary<string, object> Context { get; } = context ?? new Dictionary<string, object>();
}
