using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NihomeBackend.Authorization;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Services;

namespace NihomeBackend.Controllers;

/// <summary>Machines and tools: history card, transfers (BB-09), repair and calibration requests (PH-13), service dates (M-12).</summary>
[ApiController, Authorize]
[Route("api/equipment")]
[Route("api/v1/equipment")]
public sealed class EquipmentController(
    IEquipmentService equipment, IEquipmentTransferService transfers, IEquipmentRequestService requests,
    IEquipmentAttachmentService attachments, IApprovalDelegationService delegations) : ControllerBase
{
    private const string Module = EquipmentRules.Module;
    // The file limit of the storage service plus room for the form fields.
    private const long UploadBodyLimit = BusinessDocumentStorageService.MaxFileSize + 1024 * 1024;

    private static readonly Dictionary<string, int> StatusByCode = new()
    {
        ["EQUIPMENT_NOT_CONFIRMER"] = StatusCodes.Status403Forbidden,
        ["EQUIPMENT_NOT_OWNER"] = StatusCodes.Status403Forbidden,
        ["EQUIPMENT_NOT_REQUESTER"] = StatusCodes.Status403Forbidden,
        ["EQUIPMENT_HANDLER_IS_REQUESTER"] = StatusCodes.Status403Forbidden,
        ["EQUIPMENT_CODE_DUPLICATE"] = StatusCodes.Status409Conflict,
        ["EQUIPMENT_STATE_INVALID"] = StatusCodes.Status409Conflict,
        ["EQUIPMENT_RETIRED"] = StatusCodes.Status409Conflict,
        ["EQUIPMENT_IN_SERVICE"] = StatusCodes.Status409Conflict,
        ["EQUIPMENT_TRANSFER_PENDING"] = StatusCodes.Status409Conflict,
        ["EQUIPMENT_REQUEST_OPEN"] = StatusCodes.Status409Conflict,
        ["EQUIPMENT_HAS_OPEN_DOCUMENT"] = StatusCodes.Status409Conflict,
        ["EQUIPMENT_ATTACHMENT_CLEANUP_FAILED"] = StatusCodes.Status409Conflict,
    };

    [HttpGet, RequirePermission(Module, "view")]
    public async Task<IActionResult> List([FromQuery] EquipmentListParams query, CancellationToken ct) => Ok(await equipment.ListAsync(query, ct));

    [HttpGet("{id:int}"), RequirePermission(Module, "view")]
    public Task<IActionResult> Get(int id, CancellationToken ct) => Run(uid => equipment.GetAsync(id, uid, ct));

    [HttpGet("places"), RequirePermission(Module, "view")]
    public async Task<IActionResult> Places(CancellationToken ct) => Ok(await equipment.ListPlacesAsync(ct));

    /// <summary>Every active user, for the holder field of the register form.</summary>
    [HttpGet("holders"), RequirePermission(Module, "manage")]
    public async Task<IActionResult> Holders(CancellationToken ct) => Ok(await equipment.ListHoldersAsync(ct));

    /// <summary>People who may confirm a receipt, never the sender (Principle X).</summary>
    [HttpGet("confirmers"), RequirePermission(Module, "transfer")]
    public Task<IActionResult> Confirmers(CancellationToken ct) =>
        Run(async uid => await equipment.ListConfirmersAsync(uid, ct));

    [HttpPost, RequirePermission(Module, "manage"), Idempotency("proc.equipment.create", requireKey: true)]
    public Task<IActionResult> Create(EquipmentCreateRequest request, CancellationToken ct) =>
        Run(uid => equipment.CreateAsync(request, uid, ct), created: true);

    [HttpPut("{id:int}"), RequirePermission(Module, "manage"), Idempotency("proc.equipment.update", requireKey: true)]
    public Task<IActionResult> Update(int id, EquipmentUpdateRequest request, CancellationToken ct)
    {
        request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion);
        return Run(uid => equipment.UpdateAsync(id, request, uid, ct));
    }

    [HttpPost("{id:int}/retire"), RequirePermission(Module, "manage"), Idempotency("proc.equipment.retire", requireKey: true)]
    public Task<IActionResult> Retire(int id, EquipmentVersionRequest request, CancellationToken ct) =>
        Run(uid => equipment.RetireAsync(id, Versioned(request), uid, ct));

    [HttpPost("{id:int}/reactivate"), RequirePermission(Module, "manage"), Idempotency("proc.equipment.reactivate", requireKey: true)]
    public Task<IActionResult> Reactivate(int id, EquipmentVersionRequest request, CancellationToken ct) =>
        Run(uid => equipment.ReactivateAsync(id, Versioned(request), uid, ct));

    [HttpPost("{id:int}/service-logs"), RequirePermission(Module, "manage"), Idempotency("proc.equipment.service-log", requireKey: true)]
    public Task<IActionResult> RecordService(int id, EquipmentServiceLogRequest request, CancellationToken ct)
    {
        request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion);
        return Run(uid => equipment.RecordServiceAsync(id, request, uid, ct));
    }

    [HttpPost("{id:int}/documents"), RequirePermission(Module, "manage"), Idempotency("proc.equipment.document.upload", requireKey: true)]
    [Consumes("multipart/form-data"), RequestSizeLimit(UploadBodyLimit), RequestFormLimits(MultipartBodyLengthLimit = UploadBodyLimit)]
    public Task<IActionResult> UploadDocument(int id, IFormFile? file, CancellationToken ct) =>
        Run(uid => attachments.UploadAsync(id, file, uid, ct), created: true);

    [HttpGet("{id:int}/documents/{attachmentId:long}/content"), RequirePermission(Module, "view")]
    public async Task<IActionResult> DownloadDocument(int id, long attachmentId, CancellationToken ct)
    {
        var content = await attachments.DownloadAsync(id, attachmentId, ct);
        return content is null ? NotFound() : PhysicalFile(content.FullPath, content.ContentType, content.OriginalFileName, enableRangeProcessing: true);
    }

    [HttpDelete("{id:int}/documents/{attachmentId:long}"), RequirePermission(Module, "manage")]
    public Task<IActionResult> DeleteDocument(int id, long attachmentId, CancellationToken ct) =>
        Run(uid => attachments.DeleteAsync(id, attachmentId, uid, ct));

    [HttpPost("{id:int}/transfers"), RequirePermission(Module, "transfer"), Idempotency("proc.equipment.transfer.create", requireKey: true)]
    public Task<IActionResult> CreateTransfer(int id, EquipmentTransferCreateRequest request, CancellationToken ct) =>
        Run(uid => transfers.CreateAsync(id, request, uid, ct));

    // A delegate confirms for the picked person, so the service checks the confirm right of the person decided for.
    [HttpPost("transfers/{transferId:int}/confirm"), RequirePermission(Module, "view"), Idempotency("proc.equipment.transfer.confirm", requireKey: true)]
    [ReplayGuard(typeof(EquipmentTransferReplayGuard), Operation = "Confirm")]
    [DelegableDecision(PendingApprovalSources.EquipmentTransfer)]
    public Task<IActionResult> ConfirmTransfer(int transferId, EquipmentTransferConfirmRequest request, CancellationToken ct)
    {
        request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion);
        return Run(caller => delegations.DecideAsync(caller, PendingApprovalSources.EquipmentTransfer, transferId,
            ApprovalDelegationActions.Approve, actor => transfers.ConfirmAsync(transferId, request, actor, ct, caller), ct));
    }

    // The service allows the sender and people who manage equipment, so the permission here is only the right to see it.
    [HttpPost("transfers/{transferId:int}/cancel"), RequirePermission(Module, "view"), Idempotency("proc.equipment.transfer.cancel", requireKey: true)]
    [ReplayGuard(typeof(EquipmentTransferReplayGuard))]
    public Task<IActionResult> CancelTransfer(int transferId, EquipmentVersionRequest request, CancellationToken ct) =>
        Run(uid => transfers.CancelAsync(transferId, Versioned(request), uid, ct));

    [HttpPost("{id:int}/requests"), RequirePermission(Module, "request"), Idempotency("proc.equipment.request.create", requireKey: true)]
    public Task<IActionResult> CreateRequest(int id, EquipmentRequestCreateRequest request, CancellationToken ct) =>
        Run(uid => requests.CreateAsync(id, request, uid, ct));

    [HttpPost("requests/{requestId:int}/accept"), RequirePermission(Module, "handle"), Idempotency("proc.equipment.request.accept", requireKey: true)]
    [ReplayGuard(typeof(EquipmentRequestReplayGuard), Operation = "Accept")]
    public Task<IActionResult> AcceptRequest(int requestId, EquipmentVersionRequest request, CancellationToken ct) =>
        Run(uid => requests.AcceptAsync(requestId, Versioned(request), uid, ct));

    // Only the person who raised the request may close it; the service checks that.
    [HttpPost("requests/{requestId:int}/complete"), RequirePermission(Module, "view"), Idempotency("proc.equipment.request.complete", requireKey: true)]
    [ReplayGuard(typeof(EquipmentRequestReplayGuard), Operation = "Complete")]
    public Task<IActionResult> CompleteRequest(int requestId, EquipmentRequestCompleteRequest request, CancellationToken ct)
    {
        request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion);
        return Run(uid => requests.CompleteAsync(requestId, request, uid, ct));
    }

    [HttpPost("requests/{requestId:int}/cancel"), RequirePermission(Module, "view"), Idempotency("proc.equipment.request.cancel", requireKey: true)]
    [ReplayGuard(typeof(EquipmentRequestReplayGuard))]
    public Task<IActionResult> CancelRequest(int requestId, EquipmentVersionRequest request, CancellationToken ct) =>
        Run(uid => requests.CancelAsync(requestId, Versioned(request), uid, ct));

    private EquipmentVersionRequest Versioned(EquipmentVersionRequest request)
    {
        request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion);
        return request;
    }

    private async Task<IActionResult> Run<T>(Func<int, Task<T>> action, bool created = false)
    {
        if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub"), out var userId)) return Unauthorized();
        try
        {
            var value = await action(userId);
            if (value is null) return NotFound();
            return created ? StatusCode(StatusCodes.Status201Created, value) : Ok(value);
        }
        catch (EquipmentException ex)
        {
            return StatusCode(StatusByCode.GetValueOrDefault(ex.Code, StatusCodes.Status400BadRequest), new { code = ex.Code, message = ex.Message });
        }
    }
}
