using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NihomeBackend.Authorization;
using NihomeBackend.Constants;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Services;
using NihomeBackend.Services.Audit;

namespace NihomeBackend.Controllers;

/// <summary>
/// M2 IFC Release endpoints (NIH-118): header CRUD, item / recipient
/// management, per-recipient acknowledgement and the approval chain whose
/// last step releases the packet.
/// </summary>
[ApiController]
[Route("api/ifc-releases")]
[Route("api/v1/ifc-releases")]
[Authorize]
public class IfcReleasesController(
    IIfcReleaseService svc,
    IDesignRecordDeletionService deletion,
    IProjectAccessService projectAccess,
    IAuditLogger audit, ProcurementIfcService procurementInbox,
    IApprovalDelegationService delegations,
    ILogger<IfcReleasesController> logger) : ControllerBase
{
    [HttpGet("procurement-recipients"), RequirePermission("design.ifc", "view")]
    public async Task<IActionResult> ProcurementRecipients([FromQuery] int designProjectId, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        if (!await projectAccess.HasDesignProjectPermissionAsync(userId.Value, designProjectId, DesignProjectAction.Update, ct)) return NotFound();
        return Ok(await procurementInbox.CandidatesAsync(designProjectId, ct));
    }
    [HttpGet]
    [RequirePermission("design.ifc", "view")]
    public async Task<ActionResult<IfcReleaseListResponse>> List(
        [FromQuery] IfcReleaseListParams parameters, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        if (!parameters.DesignProjectId.HasValue)
            return BadRequest(new { message = "Hãy chọn Hồ Sơ Thiết Kế cần xem (thiếu designProjectId)." });
        if (!await projectAccess.CanViewDesignProjectAsync(userId.Value, parameters.DesignProjectId.Value, ct))
            return NotFound();
        if (await projectAccess.GetAccessibleDesignDisciplinesAsync(
            userId.Value, parameters.DesignProjectId.Value, ct) is not null)
            return NotFound();

        var result = await svc.ListAsync(parameters, ct, userId);
        return Ok(result);
    }

    [HttpGet("{id:int}")]
    [RequirePermission("design.ifc", "view")]
    public async Task<ActionResult<IfcReleaseResponse>> Get(int id, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        if (!await projectAccess.CanViewIfcReleaseAsync(userId.Value, id, ct)) return NotFound();

        var found = await svc.GetAsync(id, ct, userId);
        return found is null ? NotFound() : Ok(found);
    }

    [HttpPost]
    [RequirePermission("design.ifc", "view")]
    public async Task<ActionResult<IfcReleaseResponse>> Create(
        [FromBody] CreateIfcReleaseRequest request, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        if (!await projectAccess.HasDesignProjectPermissionAsync(
            userId.Value, request.DesignProjectId, DesignProjectAction.Create, ct))
            return NotFound();
        try
        {
            var response = await svc.CreateAsync(request, userId.Value, ct);
            audit.Log(new AuditEvent
            {
                Action = "ifc-release.create",
                ResourceType = EntityTypes.IfcRelease,
                ResourceId = response.Id.ToString(),
                Message = $"IFC release #{response.Id} ({response.ReleaseNumber}) created for project {response.DesignProjectId}.",
                NewValue = response,
            });
            return CreatedAtAction(nameof(Get), new { id = response.Id }, response);
        }
        catch (IfcReleaseOperationException ex)
        {
            return Refused(ex);
        }
    }

    [HttpPut("{id:int}")]
    [RequirePermission("design.ifc", "view")]
    public async Task<ActionResult<IfcReleaseResponse>> Update(
        int id, [FromBody] UpdateIfcReleaseRequest request, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        if (!await CanAccessAsync(userId.Value, id, DesignProjectAction.Update, ct)) return NotFound();
        try
        {
            var response = await svc.UpdateAsync(id, request, userId.Value, ct);
            if (response is null) return NotFound();
            audit.Log(new AuditEvent
            {
                Action = "ifc-release.update",
                ResourceType = EntityTypes.IfcRelease,
                ResourceId = id.ToString(),
                Message = $"IFC release #{id} updated.",
                NewValue = response,
            });
            return Ok(response);
        }
        catch (IfcReleaseOperationException ex)
        {
            return Refused(ex);
        }
    }

    [HttpGet("{id:int}/deletion-impact")]
    [RequirePermission("design.records", "hard-delete")]
    public async Task<ActionResult<DeletionImpactResponse>> GetDeletionImpact(int id, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        if (!await CanAccessAsync(userId.Value, id, DesignProjectAction.Delete, ct)) return NotFound();
        var impact = await deletion.GetImpactAsync(DesignProjectResourceType.IfcRelease, id, ct);
        return impact is null ? NotFound() : Ok(impact);
    }

    [HttpDelete("{id:int}")]
    [RequirePermission("design.records", "hard-delete")]
    public async Task<IActionResult> Delete(
        int id, [FromBody] ConfirmDeletionRequest request, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        if (!await CanAccessAsync(userId.Value, id, DesignProjectAction.Delete, ct)) return NotFound();

        try
        {
            var removed = await deletion.DeleteAsync(
                DesignProjectResourceType.IfcRelease, id, request, ct);
            if (!removed) return NotFound();
            audit.Log(new AuditEvent
            {
                Action = "ifc-release.delete",
                ResourceType = EntityTypes.IfcRelease,
                ResourceId = id.ToString(),
                Message = $"IFC release #{id} deleted.",
            });
            return NoContent();
        }
        catch (IfcReleaseOperationException ex)
        {
            return Refused(ex);
        }
        catch (DesignRecordDeletionException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (DeletionPlanChangedException ex)
        {
            return Conflict(new { message = ex.Message });
        }
    }

    [HttpPost("{id:int}/items")]
    [RequirePermission("design.ifc", "view")]
    public async Task<ActionResult<IfcReleaseResponse>> AddItems(
        int id, [FromBody] AddIfcReleaseItemsRequest request, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        var projectId = await GetManagedProjectIdAsync(userId.Value, id, ct);
        if (!projectId.HasValue) return NotFound();
        var drawingIds = request.ShopDrawingIds.Distinct().ToList();
        var drawingProjects = await projectAccess.ResolveDesignProjectIdsAsync(
            DesignProjectResourceType.ShopDrawing, drawingIds, ct);
        if (drawingProjects.Count != drawingIds.Count ||
            drawingProjects.Values.Any(drawingProjectId => drawingProjectId != projectId.Value))
            return NotFound();
        try
        {
            var response = await svc.AddItemsAsync(id, request, userId.Value, ct);
            audit.Log(new AuditEvent
            {
                Action = "ifc-release.add-items",
                ResourceType = EntityTypes.IfcRelease,
                ResourceId = id.ToString(),
                Message = $"Added {request.ShopDrawingIds.Count} drawing(s) to IFC release #{id}.",
                NewValue = response,
            });
            return Ok(response);
        }
        catch (IfcReleaseOperationException ex)
        {
            return Refused(ex);
        }
    }

    [HttpDelete("{id:int}/items/{itemId:int}")]
    [RequirePermission("design.ifc", "view")]
    public async Task<ActionResult<IfcReleaseResponse>> RemoveItem(
        int id, int itemId, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        var projectId = await GetManagedProjectIdAsync(userId.Value, id, ct);
        if (!projectId.HasValue || !await IsInProjectAsync(
            DesignProjectResourceType.IfcReleaseItem, itemId, projectId.Value, ct))
            return NotFound();
        try
        {
            var response = await svc.RemoveItemAsync(id, itemId, userId.Value, ct);
            return Ok(response);
        }
        catch (IfcReleaseOperationException ex)
        {
            return Refused(ex);
        }
    }

    [HttpPost("{id:int}/recipients")]
    [RequirePermission("design.ifc", "view")]
    public async Task<ActionResult<IfcReleaseResponse>> AddRecipient(
        int id, [FromBody] AddIfcReleaseRecipientRequest request, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        if (!await CanAccessAsync(userId.Value, id, DesignProjectAction.Update, ct)) return NotFound();
        try
        {
            var response = await svc.AddRecipientAsync(id, request, userId.Value, ct);
            return Ok(response);
        }
        catch (IfcReleaseOperationException ex)
        {
            return Refused(ex);
        }
    }

    [HttpDelete("{id:int}/recipients/{recipientId:int}")]
    [RequirePermission("design.ifc", "view")]
    public async Task<ActionResult<IfcReleaseResponse>> RemoveRecipient(
        int id, int recipientId, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        var projectId = await GetManagedProjectIdAsync(userId.Value, id, ct);
        if (!projectId.HasValue || !await IsInProjectAsync(
            DesignProjectResourceType.IfcReleaseRecipient, recipientId, projectId.Value, ct))
            return NotFound();
        try
        {
            var response = await svc.RemoveRecipientAsync(id, recipientId, userId.Value, ct);
            return Ok(response);
        }
        catch (IfcReleaseOperationException ex)
        {
            return Refused(ex);
        }
    }

    [HttpPost("{id:int}/recipients/{recipientId:int}/acknowledge")]
    [RequirePermission("design.ifc", "view")]
    public async Task<ActionResult<IfcReleaseResponse>> AcknowledgeRecipient(
        int id, int recipientId,
        [FromBody] AcknowledgeIfcReleaseRecipientRequest request, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        var projectId = await GetManagedProjectIdAsync(userId.Value, id, ct);
        if (!projectId.HasValue || !await IsInProjectAsync(
            DesignProjectResourceType.IfcReleaseRecipient, recipientId, projectId.Value, ct))
            return NotFound();
        try
        {
            var response = await svc.AcknowledgeRecipientAsync(id, recipientId, request, userId.Value, ct);
            audit.Log(new AuditEvent
            {
                Action = "ifc-release.acknowledge",
                ResourceType = EntityTypes.IfcRelease,
                ResourceId = id.ToString(),
                Message = $"Recipient #{recipientId} of IFC release #{id} acknowledged receipt.",
            });
            return Ok(response);
        }
        catch (IfcReleaseOperationException ex)
        {
            return Refused(ex);
        }
    }

    [HttpGet("{id:int}/approval-chain")]
    [RequirePermission("design.ifc", "view")]
    public async Task<ActionResult<IfcReleaseApprovalChainResponse>> ApprovalChain(int id, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        if (!(await GetManagedProjectIdAsync(userId.Value, id, ct)).HasValue) return NotFound();
        var chain = await svc.ApprovalChainAsync(id, userId.Value, ct);
        return chain is null ? NotFound() : Ok(chain);
    }

    [HttpGet("{id:int}/items/{itemId:int}/content")]
    [RequirePermission("design.ifc", "view")]
    public async Task<IActionResult> ItemContent(int id, int itemId, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        if (!await projectAccess.CanViewIfcReleaseAsync(userId.Value, id, ct)) return NotFound();
        try
        {
            var content = await svc.GetItemContentAsync(id, itemId, ct);
            return content is null
                ? NotFound()
                : PhysicalFile(content.FullPath, content.ContentType, content.OriginalFileName);
        }
        catch (IfcReleaseOperationException ex)
        {
            return Refused(ex);
        }
    }

    [HttpPost("{id:int}/submit")]
    [RequirePermission("design.ifc", "view")]
    public async Task<ActionResult<IfcReleaseResponse>> Submit(
        int id, [FromBody] SubmitIfcReleaseRequest request, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        if (!(await GetManagedProjectIdAsync(userId.Value, id, ct)).HasValue) return NotFound();
        return await ChainActionAsync(id, userId.Value, "submit", null, () =>
        {
            request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion);
            return svc.SubmitAsync(id, request, userId.Value, ct);
        });
    }

    [HttpPost("{id:int}/approve")]
    [RequirePermission("design.ifc", "view")]
    [DelegableDecision(PendingApprovalSources.IfcRelease)]
    public async Task<ActionResult<IfcReleaseResponse>> Approve(
        int id, [FromBody] IfcReleaseDecisionRequest request, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        if (!await CanReachDecisionAsync(userId.Value, id, ct)) return NotFound();
        return await ChainActionAsync(id, userId.Value, "approve", null, () =>
        {
            request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion);
            return delegations.DecideAsync(userId.Value, PendingApprovalSources.IfcRelease, id,
                ApprovalDelegationActions.Approve,
                holder => svc.ApproveAsync(id, request, holder, userId.Value, ct), ct);
        });
    }

    [HttpPost("{id:int}/return")]
    [RequirePermission("design.ifc", "view")]
    [DelegableDecision(PendingApprovalSources.IfcRelease)]
    public async Task<ActionResult<IfcReleaseResponse>> Return(
        int id, [FromBody] IfcReleaseDecisionRequest request, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        if (!await CanReachDecisionAsync(userId.Value, id, ct)) return NotFound();
        return await ChainActionAsync(id, userId.Value, "return", request.Reason?.Trim(), () =>
        {
            request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion);
            return delegations.DecideAsync(userId.Value, PendingApprovalSources.IfcRelease, id,
                ApprovalDelegationActions.Return,
                holder => svc.ReturnAsync(id, request, holder, userId.Value, ct), ct);
        });
    }

    [HttpPost("{id:int}/withdraw")]
    [RequirePermission("design.ifc", "view")]
    public async Task<ActionResult<IfcReleaseResponse>> Withdraw(
        int id, [FromBody] WithdrawIfcReleaseRequest request, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        // The service lets only the creator or last sender withdraw, so reading the packet is enough here.
        if (!await CanReachDecisionAsync(userId.Value, id, ct)) return NotFound();
        return await ChainActionAsync(id, userId.Value, "withdraw", null, () =>
        {
            request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion);
            return svc.WithdrawAsync(id, request, userId.Value, ct);
        });
    }

    [HttpPost("{id:int}/cancel")]
    [RequirePermission("design.ifc", "view")]
    public async Task<ActionResult<IfcReleaseResponse>> Cancel(int id, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        var projectId = await GetManagedProjectIdAsync(userId.Value, id, ct);
        if (!projectId.HasValue ||
            !await projectAccess.CanApproveDesignProjectAsync(userId.Value, projectId.Value, ct))
            return NotFound();
        try
        {
            var response = await svc.CancelAsync(id, userId.Value, ct);
            audit.Log(new AuditEvent
            {
                Action = "ifc-release.cancel",
                ResourceType = EntityTypes.IfcRelease,
                ResourceId = id.ToString(),
                Message = $"IFC release #{id} cancelled.",
            });
            return Ok(response);
        }
        catch (IfcReleaseOperationException ex)
        {
            return Refused(ex);
        }
    }

    /// <summary>Whoever may read the packet may try to decide it; the service says whether the step is theirs.</summary>
    private async Task<bool> CanReachDecisionAsync(int userId, int id, CancellationToken ct)
    {
        var projectId = await projectAccess.ResolveDesignProjectIdAsync(DesignProjectResourceType.IfcRelease, id, ct);
        return projectId.HasValue &&
            !await projectAccess.IsDesignDossierClosedAsync(projectId.Value, ct) &&
            await projectAccess.CanViewIfcReleaseAsync(userId, id, ct);
    }

    private async Task<ActionResult<IfcReleaseResponse>> ChainActionAsync(int id, int userId, string operation,
        string? reason, Func<Task<IfcReleaseResponse>> run)
    {
        try
        {
            var response = await run();
            var onBehalf = operation is "approve" or "return" ? response.Decisions.LastOrDefault()?.OnBehalfOfName : null;
            audit.Log(new AuditEvent
            {
                Action = $"ifc-release.{operation}",
                ResourceType = EntityTypes.IfcRelease,
                ResourceId = id.ToString(),
                Message = $"IFC release #{id} {operation} → {response.Status}." +
                    (onBehalf is null ? "" : $" Duyệt thay {onBehalf}.") +
                    (string.IsNullOrEmpty(reason) ? "" : $" Lý do: {reason}"),
            });
            if (operation == "approve" && response.Status == nameof(IfcReleaseStatus.Released))
                audit.Log(new AuditEvent
                {
                    Action = "ifc-release.release",
                    ResourceType = EntityTypes.IfcRelease,
                    ResourceId = id.ToString(),
                    Message = $"IFC release #{id} shipped with {response.Items.Count} drawing(s).",
                    NewValue = response,
                });
            CrmConcurrency.SetResponseEntityTag(Response, response.RowVersion);
            return Ok(response);
        }
        catch (IfcReleaseOperationException ex)
        {
            logger.LogWarning("IFC release {Id} {Operation} refused for user {UserId}: {Code} (trace {TraceId})",
                id, operation, userId, ex.Code, HttpContext.TraceIdentifier);
            return Refused(ex);
        }
        catch (CrmConcurrencyTokenException ex)
        {
            return BadRequest(new { code = "INVALID_ROW_VERSION", message = ex.Message });
        }
        catch (CrmConcurrencyException ex)
        {
            logger.LogWarning("IFC release {Id} {Operation} conflicted for user {UserId} (trace {TraceId})",
                id, operation, userId, HttpContext.TraceIdentifier);
            return Conflict(new { code = "CONCURRENCY_CONFLICT", message = ex.Message });
        }
    }

    private BadRequestObjectResult Refused(IfcReleaseOperationException ex) =>
        BadRequest(new { code = ex.Code, drawingCode = ex.DrawingCode, message = ex.Message, @params = ex.Context });

    private int? GetUserId()
    {
        var raw = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");
        return int.TryParse(raw, out var id) ? id : null;
    }

    private async Task<bool> CanAccessAsync(
        int userId, int id, DesignProjectAction action, CancellationToken ct)
    {
        var projectId = await projectAccess.ResolveDesignProjectIdAsync(
            DesignProjectResourceType.IfcRelease, id, ct);
        if (!projectId.HasValue) return false;
        return action == DesignProjectAction.View
            ? await projectAccess.CanViewDesignResourceAsync(
                userId, DesignProjectResourceType.IfcRelease, id, ct)
            : await projectAccess.CanWriteDesignResourceAsync(
                userId, DesignProjectResourceType.IfcRelease, id, action, ct);
    }

    private async Task<int?> GetManagedProjectIdAsync(int userId, int id, CancellationToken ct)
    {
        var projectId = await projectAccess.ResolveDesignProjectIdAsync(
            DesignProjectResourceType.IfcRelease, id, ct);
        return projectId.HasValue &&
            await projectAccess.HasDesignProjectPermissionAsync(
                userId, projectId.Value, DesignProjectAction.Update, ct)
            ? projectId
            : null;
    }

    private async Task<bool> IsInProjectAsync(
        DesignProjectResourceType resourceType,
        int resourceId,
        int projectId,
        CancellationToken ct) =>
        await projectAccess.ResolveDesignProjectIdAsync(resourceType, resourceId, ct) == projectId;
}
