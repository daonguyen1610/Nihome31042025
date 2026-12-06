using NihomeBackend.Models;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NihomeBackend.Authorization;
using NihomeBackend.Constants;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Services;
using NihomeBackend.Services.Audit;

namespace NihomeBackend.Controllers;

/// <summary>
/// M2 Shop Drawing endpoints (NIH-116). Slice 1: metadata + state
/// transitions + bulk delete of drafts. File uploads + cross-review
/// workflow + IFC bundle bridge (NIH-118) ship in slice 2.
/// </summary>
[ApiController]
[Route("api/shop-drawings")]
[Route("api/v1/shop-drawings")]
[Authorize]
public class ShopDrawingsController(
    IShopDrawingService svc,
    IDesignRecordDeletionService deletion,
    IPermissionService permissions,
    IProjectAccessService projectAccess,
    IAuditLogger audit,
    SiteSettingsService settings) : ControllerBase
{
    [HttpGet]
    [RequirePermission("design.shop", "view")]
    public async Task<ActionResult<ShopDrawingListResponse>> List(
        [FromQuery] ShopDrawingListParams parameters, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        if (!parameters.DesignProjectId.HasValue)
            return BadRequest(new { message = "Hãy chọn Hồ Sơ Thiết Kế cần xem (thiếu designProjectId)." });
        if (!await projectAccess.CanViewDesignProjectAsync(userId.Value, parameters.DesignProjectId.Value, ct))
            return NotFound();

        var disciplines = await projectAccess.GetAccessibleDesignDisciplinesAsync(
            userId.Value, parameters.DesignProjectId.Value, ct);
        var result = await svc.ListAsync(parameters, ct, disciplines);
        return Ok(result);
    }

    [HttpGet("{id:int}")]
    [RequirePermission("design.shop", "view")]
    public async Task<ActionResult<ShopDrawingResponse>> Get(int id, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        if (!await projectAccess.CanViewDesignResourceAsync(userId.Value, DesignProjectResourceType.ShopDrawing, id, ct)) return NotFound();

        var found = await svc.GetAsync(id, ct);
        return found is null ? NotFound() : Ok(found);
    }

    [HttpGet("{id:int}/content")]
    [RequirePermission("design.shop", "view")]
    public async Task<IActionResult> GetContent(int id, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        if (!await projectAccess.CanViewDesignResourceAsync(userId.Value, DesignProjectResourceType.ShopDrawing, id, ct)) return NotFound();

        var content = await svc.GetContentAsync(id, ct);
        return content is null
            ? NotFound()
            : PhysicalFile(content.FullPath, content.ContentType, content.OriginalFileName, enableRangeProcessing: true);
    }

    [HttpPost]
    [RequirePermission("design.shop", "view")]
    public async Task<ActionResult<ShopDrawingResponse>> Create(
        [FromBody] CreateShopDrawingRequest request, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        if (!await projectAccess.HasDesignProjectPermissionAsync(
            userId.Value, request.DesignProjectId, DesignProjectAction.Create, ct, request.DisciplineCode))
            return NotFound();
        try
        {
            var response = await svc.CreateAsync(request, userId.Value, ct);
            audit.Log(new AuditEvent
            {
                Action = "shop-drawing.create",
                ResourceType = EntityTypes.ShopDrawing,
                ResourceId = response.Id.ToString(),
                Message = $"Shop-drawing #{response.Id} ({response.DrawingCode}) created for project {response.DesignProjectId}.",
                NewValue = response,
            });
            return CreatedAtAction(nameof(Get), new { id = response.Id }, response);
        }
        catch (ShopDrawingOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPut("{id:int}")]
    [RequirePermission("design.shop", "view")]
    public async Task<ActionResult<ShopDrawingResponse>> Update(
        int id, [FromBody] UpdateShopDrawingRequest request, CancellationToken ct)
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
                Action = "shop-drawing.update",
                ResourceType = EntityTypes.ShopDrawing,
                ResourceId = id.ToString(),
                Message = $"Shop-drawing #{id} updated.",
                NewValue = response,
            });
            return Ok(response);
        }
        catch (ShopDrawingOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPost("{id:int}/revisions")]
    [RequirePermission("design.shop", "view")]
    public async Task<ActionResult<ShopDrawingResponse>> CreateRevision(
        int id, [FromBody] CreateShopDrawingRevisionRequest request, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        if (!await CanAccessAsync(userId.Value, id, DesignProjectAction.Update, ct)) return NotFound();
        try
        {
            var response = await svc.CreateRevisionAsync(id, request, userId.Value, ct);
            if (response is null) return NotFound();
            audit.Log(new AuditEvent
            {
                Action = "shop-drawing.revision.create",
                ResourceType = EntityTypes.ShopDrawing,
                ResourceId = id.ToString(),
                Message = $"Shop-drawing #{id} got new Rev R{response.RevisionNumber} (#{response.Id}).",
                NewValue = response,
            });
            return Created($"api/shop-drawings/{response.Id}", response);
        }
        catch (ShopDrawingOperationException ex)
        {
            var body = new { code = ex.Code, message = ex.Message };
            return ex.Code is "SHOP_REV_NOT_RELEASED" or "SHOP_REV_SUPERSEDED" or "SHOP_REV_OPEN_EXISTS"
                ? Conflict(body) : BadRequest(body);
        }
    }

    [HttpGet("{id:int}/deletion-impact")]
    [RequirePermission("design.records", "hard-delete")]
    public async Task<ActionResult<DeletionImpactResponse>> GetDeletionImpact(int id, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        if (!await CanAccessAsync(userId.Value, id, DesignProjectAction.Delete, ct)) return NotFound();
        var impact = await deletion.GetImpactAsync(DesignProjectResourceType.ShopDrawing, id, ct);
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
                DesignProjectResourceType.ShopDrawing, id, request, ct);
            if (!removed) return NotFound();
            audit.Log(new AuditEvent
            {
                Action = "shop-drawing.delete",
                ResourceType = EntityTypes.ShopDrawing,
                ResourceId = id.ToString(),
                Message = $"Shop-drawing #{id} deleted.",
            });
            return NoContent();
        }
        catch (ShopDrawingOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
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

    /// <summary>
    /// Bulk-delete drafts. Returns partial success — the FE bulk-select
    /// hook can toast per-row failures without blowing up the whole
    /// operation when one row has left the Drafting state.
    /// </summary>
    [HttpPost("bulk-delete")]
    [RequirePermission("design.shop", "view")]
    public ActionResult<ShopDrawingBulkDeleteResponse> BulkDelete(
        [FromBody] BulkDeleteShopDrawingsRequest request, CancellationToken ct)
    {
        return BadRequest(new
        {
            message = "Xóa hàng loạt không được hỗ trợ. Vui lòng xem ảnh hưởng và xác nhận từng hồ sơ.",
        });
    }

    /// <summary>
    /// Transition status. Baseline manage gate keeps read-only roles out;
    /// <c>Approved</c> requires the stricter
    /// <c>design.shop.approve</c> permission (Design Lead's final review).
    /// </summary>
    [HttpPost("{id:int}/status")]
    [RequirePermission("design.shop", "view")]
    public async Task<ActionResult<ShopDrawingResponse>> Transition(
        int id, [FromBody] TransitionShopDrawingStatusRequest request, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        var projectId = await projectAccess.ResolveDesignProjectIdAsync(
            DesignProjectResourceType.ShopDrawing, id, ct);
        if (!projectId.HasValue ||
            !await projectAccess.CanWriteDesignResourceAsync(
                userId.Value, DesignProjectResourceType.ShopDrawing, id, DesignProjectAction.Update, ct))
            return NotFound();

        if (string.Equals(request.Status, "Approved", StringComparison.OrdinalIgnoreCase) &&
            !await projectAccess.CanApproveDesignResourceAsync(
                userId.Value, DesignProjectResourceType.ShopDrawing, id, ct))
        {
            return NotFound();
        }
        if (string.Equals(request.Status, "Approved", StringComparison.OrdinalIgnoreCase) &&
            !await permissions.HasAsync(userId.Value, "design.shop.approve", ct))
        {
            return Forbid();
        }

        try
        {
            var response = await svc.TransitionStatusAsync(id, request, userId.Value, ct);
            if (response is null) return NotFound();
            audit.Log(new AuditEvent
            {
                Action = "shop-drawing.transition",
                ResourceType = EntityTypes.ShopDrawing,
                ResourceId = id.ToString(),
                Message = $"Shop-drawing #{id} transitioned to {response.Status}.",
                NewValue = response,
            });
            return Ok(response);
        }
        catch (ShopDrawingOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    /// <summary>
    /// Upload a file and attach it to an existing shop drawing.
    /// </summary>
    [HttpPost("{id:int}/upload")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(ProjectDocumentStorageService.MultipartBodyLengthLimit)]
    [RequestFormLimits(MultipartBodyLengthLimit = ProjectDocumentStorageService.MaxFileSize)]
    [RequirePermission("design.shop", "view")]
    public async Task<ActionResult<ShopDrawingResponse>> UploadFile(
        int id, [FromForm] IFormFile file, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        if (!await CanAccessAsync(userId.Value, id, DesignProjectAction.Update, ct)) return NotFound();

        if (BusinessFileRules.Problem(file, await settings.GetUploadLimitMbAsync(UploadLimitKind.Design, ct)) is { } problem)
            return BadRequest(new { message = problem });

        try
        {
            var response = await svc.UploadFileAsync(id, file, userId.Value, ct);
            if (response is null) return NotFound();
            audit.Log(new AuditEvent
            {
                Action = "shop-drawing.upload",
                ResourceType = EntityTypes.ShopDrawing,
                ResourceId = id.ToString(),
                Message = $"File uploaded to shop-drawing #{id}: {file.FileName}",
                NewValue = response,
            });
            return Ok(response);
        }
        catch (ShopDrawingOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    private int? GetUserId()
    {
        var raw = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");
        return int.TryParse(raw, out var id) ? id : null;
    }

    private async Task<bool> CanAccessAsync(
        int userId, int id, DesignProjectAction action, CancellationToken ct)
    {
        var projectId = await projectAccess.ResolveDesignProjectIdAsync(
            DesignProjectResourceType.ShopDrawing, id, ct);
        if (!projectId.HasValue) return false;
        return await projectAccess.CanWriteDesignResourceAsync(
            userId, DesignProjectResourceType.ShopDrawing, id, action, ct);
    }

    private async Task<bool> AllViewableAsync(int userId, IEnumerable<int> ids, CancellationToken ct)
    {
        foreach (var id in ids)
        {
            if (!await projectAccess.CanViewDesignResourceAsync(
                    userId, DesignProjectResourceType.ShopDrawing, id, ct)) return false;
        }
        return true;
    }
}
