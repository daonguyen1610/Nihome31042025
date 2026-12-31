using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Authorization;
using NihomeBackend.Constants;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Services;
using NihomeBackend.Services.Audit;

namespace NihomeBackend.Controllers;

/// <summary>
/// M4 Punch List (Danh mục lỗi tồn đọng / NIH-146) endpoints — CRUD +
/// status transitions + bulk archive. Guarded by
/// <c>construction.punch.view</c> / <c>construction.punch.manage</c>;
/// the Verified and Cancelled transitions need the stricter
/// <c>construction.punch.verify</c> permission.
/// </summary>
[ApiController]
[Route("api/punch-items")]
[Route("api/v1/punch-items")]
[Authorize]
public class PunchItemsController(
    IPunchItemService svc,
    IPunchEvidenceService evidence,
    IProjectAccessService projectAccess,
    ISiteRecordArchiveService archive,
    IAuditLogger audit) : ControllerBase
{
    [HttpGet]
    [RequirePermission("construction.punch", "view")]
    public async Task<ActionResult<PunchItemListResponse>> List(
        [FromQuery] PunchItemListParams parameters, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        var accessibleIds = await projectAccess.GetAccessibleOperationalProjectIdsAsync(userId.Value, ct);
        if (parameters.OperationalProjectId is { } projectId && !accessibleIds.Contains(projectId)) return NotFound();
        return Ok(await svc.ListAsync(parameters, ct, accessibleIds));
    }

    [HttpGet("{id:int}")]
    [RequirePermission("construction.punch", "view")]
    public async Task<ActionResult<PunchItemResponse>> Get(int id, CancellationToken ct)
    {
        if (!await CanAccessAsync([id], ct)) return NotFound();
        var found = await svc.GetAsync(id, ct);
        return found is null ? NotFound() : Ok(found);
    }

    [HttpGet("assignable-users")]
    [RequirePermission("construction.punch", "manage")]
    public async Task<ActionResult<IReadOnlySet<int>>> AssignableUsers(
        [FromQuery] int? operationalProjectId, [FromQuery] int? designProjectId, CancellationToken ct) =>
        GetUserId() is { } userId
            ? await this.ConstructionAssigneesAsync(projectAccess, userId, operationalProjectId, designProjectId, ct)
            : Unauthorized();

    [HttpPost]
    [RequirePermission("construction.punch", "manage")]
    public async Task<ActionResult<PunchItemResponse>> Create(
        [FromBody] CreatePunchItemRequest request, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        if (await this.RefuseConstructionCreateAsync(
                projectAccess, userId.Value, request.OperationalProjectId, request.DesignProjectId, ct) is { } refusal)
            return refusal;
        try
        {
            var response = await svc.CreateAsync(request, userId.Value, ct);
            audit.Log(new AuditEvent
            {
                Action = "punch-item.create",
                ResourceType = EntityTypes.PunchItem,
                ResourceId = response.Id.ToString(),
                Message = $"Punch #{response.Id} ({response.PunchCode}) raised on project {response.OperationalProjectId}.",
                NewValue = response,
            });
            return CreatedAtAction(nameof(Get), new { id = response.Id }, response);
        }
        catch (ConstructionProjectKeyException exception)
        {
            return BadRequest(new { code = exception.Code, field = exception.Field, message = exception.Message });
        }
        catch (ConstructionCodeConflictException exception)
        {
            return Conflict(new { code = ConstructionCodeConflictException.ErrorCode, message = exception.Message });
        }
        catch (PunchItemOperationException ex)
        {
            return OperationFailure(ex);
        }
    }

    [HttpPut("{id:int}")]
    [RequirePermission("construction.punch", "manage")]
    public async Task<ActionResult<PunchItemResponse>> Update(
        int id, [FromBody] UpdatePunchItemRequest request, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        if (!await CanAccessAsync([id], ct)) return NotFound();
        try
        {
            var response = await svc.UpdateAsync(id, request, userId.Value, ct);
            if (response is null) return NotFound();
            audit.Log(new AuditEvent
            {
                Action = "punch-item.update",
                ResourceType = EntityTypes.PunchItem,
                ResourceId = id.ToString(),
                Message = $"Punch #{id} updated.",
                NewValue = response,
            });
            return Ok(response);
        }
        catch (ConstructionProjectKeyException exception)
        {
            return BadRequest(new { code = exception.Code, field = exception.Field, message = exception.Message });
        }
        catch (DbUpdateConcurrencyException)
        {
            return Changed();
        }
        catch (PunchItemOperationException ex)
        {
            return OperationFailure(ex);
        }
    }

    /// <summary>
    /// Moves a punch item to Open, InProgress or Fixed.
    /// </summary>
    [HttpPost("{id:int}/status")]
    [RequirePermission("construction.punch", "manage")]
    public async Task<ActionResult<PunchItemResponse>> TransitionStatus(
        int id, [FromBody] TransitionPunchStatusRequest request, CancellationToken ct)
    {
        if (Enum.TryParse<PunchStatus>(request.Status, true, out var status) &&
            status is PunchStatus.Verified or PunchStatus.Cancelled)
        {
            return BadRequest(new
            {
                code = "PUNCH_STATUS_REQUIRES_ACTION",
                message = "Dùng thao tác xác nhận hoặc huỷ lỗi tương ứng.",
            });
        }
        return await ApplyTransition(id, request, ct);
    }

    /// <summary>
    /// Site-verified sign-off. Gated by the stricter
    /// <c>construction.punch.verify</c> permission so ordinary crew
    /// can't close their own fixes.
    /// </summary>
    [HttpPost("{id:int}/verify")]
    [RequirePermission("construction.punch", "verify")]
    public async Task<ActionResult<PunchItemResponse>> Verify(
        int id, [FromBody] TransitionPunchStatusRequest? request, CancellationToken ct)
    {
        var body = request ?? new TransitionPunchStatusRequest();
        body.Status = nameof(PunchStatus.Verified);
        return await ApplyTransition(id, body, ct);
    }

    [HttpPost("{id:int}/cancel")]
    [RequirePermission("construction.punch", "view")]
    [RequirePermission("construction.punch", "manage")]
    [RequirePermission("construction.punch", "verify")]
    public async Task<ActionResult<PunchItemResponse>> Cancel(
        int id, [FromBody] TransitionPunchStatusRequest? request, CancellationToken ct)
    {
        var body = request ?? new TransitionPunchStatusRequest();
        body.Status = nameof(PunchStatus.Cancelled);
        return await ApplyTransition(id, body, ct);
    }

    private async Task<ActionResult<PunchItemResponse>> ApplyTransition(
        int id, TransitionPunchStatusRequest request, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        if (!await CanAccessAsync([id], ct)) return NotFound();
        try
        {
            var response = await svc.TransitionStatusAsync(id, request, userId.Value, ct);
            if (response is null) return NotFound();
            audit.Log(new AuditEvent
            {
                Action = "punch-item.status",
                ResourceType = EntityTypes.PunchItem,
                ResourceId = id.ToString(),
                Message = $"Punch #{id} -> {response.Status} (reopens={response.ReopenCount}).",
                NewValue = response,
            });
            return Ok(response);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Changed();
        }
        catch (PunchItemOperationException ex)
        {
            return OperationFailure(ex);
        }
    }


    [HttpPost("{id:int}/archive"), RequirePermission("construction.punch", "archive"), RequirePermission("construction.punch", "view")]
    public Task<IActionResult> ArchivePunchItem(int id, ArchiveRecordRequest request, CancellationToken ct) =>
        RunSiteArchive(id, async uid => await archive.ArchiveAsync<PunchItem>(null, id, uid, request.Reason, ct) ? new { id } : null, ct);

    [HttpPost("{id:int}/restore"), RequirePermission("construction.punch", "restore"), RequirePermission("construction.punch", "view")]
    public Task<IActionResult> RestorePunchItem(int id, CancellationToken ct) =>
        RunSiteArchive(id, async uid => await archive.RestoreAsync<PunchItem>(null, id, uid, ct) ? new { id } : null, ct);

    [HttpGet("{id:int}/deletion-impact"), RequirePermission("construction.punch", "purge"), RequirePermission("construction.punch", "view")]
    public Task<IActionResult> PunchItemImpact(int id, CancellationToken ct) =>
        RunSiteArchive(id, _ => archive.ImpactAsync<PunchItem>(null, id, ct), ct);

    [HttpDelete("{id:int}"), RequirePermission("construction.punch", "purge"), RequirePermission("construction.punch", "view")]
    public Task<IActionResult> PurgePunchItem(int id, ConfirmDeletionRequest request, CancellationToken ct) =>
        RunSiteArchive(id, async uid => await archive.PurgeAsync<PunchItem>(null, id, uid, request, ct) ? new { id } : null, ct);

    private async Task<IActionResult> RunSiteArchive<T>(int id, Func<int, Task<T?>> action, CancellationToken ct)
        where T : class
    {
        if (GetUserId() is not int uid) return Unauthorized();
        if (!(await CanAccessAsync([id], ct))) return NotFound();
        var response = await action(uid);
        return response is null ? NotFound() : Ok(response);
    }

    [HttpPost("bulk-archive"), RequirePermission("construction.punch", "archive"), RequirePermission("construction.punch", "view")]
    public async Task<IActionResult> BulkArchive(BulkArchiveRecordsRequest request, CancellationToken ct)
    {
        if (GetUserId() is not int uid) return Unauthorized();
        if (request.Ids.Count is 0 or > RecordArchiving.MaxBulk)
            throw new RecordArchiveException("Chọn từ 1 đến 100 hồ sơ.", "RECORD_ARCHIVE_BULK_LIMIT");
        if (!await projectAccess.CanAccessConstructionRecordsAsync(uid, ConstructionRecordType.PunchItem, request.Ids, ct))
            return NotFound();
        return Ok(await archive.BulkArchiveAsync<PunchItem>(uid, request, ct));
    }

    [HttpGet("{id:int}/evidence")]
    [RequirePermission("construction.punch", "view")]
    public async Task<ActionResult<PunchEvidenceResponse>> Evidence(int id, CancellationToken ct)
    {
        if (!await CanAccessAsync([id], ct)) return NotFound();
        var found = await evidence.GetAsync(id, await VisibleDossiersAsync(ct), ct);
        return found is null ? NotFound() : Ok(found);
    }

    [HttpPost("{id:int}/evidence")]
    [RequirePermission("construction.punch", "manage")]
    [RequestSizeLimit(ProjectDocumentStorageService.MaxFileSize + 1024 * 1024)]
    [Consumes("multipart/form-data")]
    [ReplayGuard(typeof(PunchItemReplayGuard))]
    public async Task<IActionResult> AddEvidence(
        int id, IFormFile? file, [FromForm] int? reopenCycle, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        if (!await CanAccessAsync([id], ct)) return NotFound();
        bool? added;
        try
        {
            added = await evidence.AddAsync(id, file, reopenCycle, userId.Value, ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Changed();
        }
        // The record or its drawing was deleted mid-request (547), or this request lost a deadlock (1205).
        catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: 547 })
        {
            return Changed();
        }
        catch (Exception ex) when (SqlErrors.IsDeadlock(ex))
        {
            return Changed();
        }
        catch (PunchItemOperationException ex)
        {
            return OperationFailure(ex);
        }
        catch (ProjectDocumentValidationException ex)
        {
            return BadRequest(new { code = PunchEvidenceService.FileInvalidCode, message = ex.Message });
        }
        if (added is null) return NotFound();
        // A retry of a saved file changes nothing, so it writes no audit entry.
        if (added == true) audit.Log(new AuditEvent
        {
            Action = "punch-item.evidence.add",
            ResourceType = EntityTypes.PunchItem,
            ResourceId = id.ToString(),
            Message = $"Evidence added to punch #{id}.",
        });
        return NoContent();
    }

    [HttpGet("{id:int}/evidence/{evidenceId:int}/content")]
    [RequirePermission("construction.punch", "view")]
    public async Task<IActionResult> EvidenceContent(int id, int evidenceId, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        if (!await CanAccessAsync([id], ct)) return NotFound();
        try
        {
            var file = await evidence.DownloadAsync(id, evidenceId, userId.Value, ct);
            if (file is null) return NotFound();
            Response.ContentType = file.ContentType;
            await file.WriteToAsync(Response.Body, ct);
            return new EmptyResult();
        }
        catch (ProjectDocumentConflictException ex)
        {
            Response.ContentType = null;
            return Conflict(new { code = "PUNCH_EVIDENCE_MISSING", message = ex.Message });
        }
        catch (Google.GoogleApiException ex) when (
            ex.HttpStatusCode == System.Net.HttpStatusCode.NotFound && !Response.HasStarted)
        {
            // A preset file content type would leave no formatter for the JSON body.
            Response.ContentType = null;
            return Conflict(new { code = "DRIVE_FILE_MISSING", message = new ProjectDocumentFileMissingException().Message });
        }
    }

    [HttpPost("{id:int}/pins")]
    [RequirePermission("construction.punch", "manage")]
    public async Task<IActionResult> Pin(int id, [FromBody] SetPunchPinRequest request, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        if (!await CanAccessAsync([id], ct)) return NotFound();
        bool? added;
        try
        {
            added = await evidence.PinAsync(id, request, userId.Value, await VisibleDossiersAsync(ct), ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Changed();
        }
        // The record or its drawing was deleted mid-request (547), or this request lost a deadlock (1205).
        catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: 547 })
        {
            return Changed();
        }
        catch (Exception ex) when (SqlErrors.IsDeadlock(ex))
        {
            return Changed();
        }
        catch (PunchItemOperationException ex)
        {
            return OperationFailure(ex);
        }
        if (added is null) return NotFound();
        if (added == true) audit.Log(new AuditEvent
        {
            Action = "punch-item.pin",
            ResourceType = EntityTypes.PunchItem,
            ResourceId = id.ToString(),
            Message = $"Punch #{id} pinned on IFC item {request.IfcReleaseItemId}, page {request.Page}.",
            NewValue = request,
        });
        return NoContent();
    }

    [HttpGet("{id:int}/plans/{itemId:int}/content")]
    [RequirePermission("construction.punch", "view")]
    public async Task<IActionResult> PlanContent(int id, int itemId, CancellationToken ct)
    {
        if (!await CanAccessAsync([id], ct)) return NotFound();
        try
        {
            var plan = await evidence.OpenPlanAsync(id, itemId, await VisibleDossiersAsync(ct), ct);
            return plan is null ? NotFound() : File(plan.Content, plan.ContentType, plan.FileName);
        }
        catch (PunchItemOperationException ex)
        {
            return Conflict(new { code = ex.Code, message = ex.Message });
        }
    }

    private async Task<IReadOnlySet<int>> VisibleDossiersAsync(CancellationToken ct) =>
        (await projectAccess.GetAccessibleDesignProjectIdsAsync(GetUserId()!.Value, ct)).ToHashSet();

    private ConflictObjectResult Changed() => Conflict(new
    {
        code = "PUNCH_CHANGED",
        message = "Lỗi này vừa được người khác cập nhật. Tải lại danh sách rồi thử lại.",
    });

    private BadRequestObjectResult OperationFailure(PunchItemOperationException exception) => exception.Code is null
        ? BadRequest(new { message = exception.Message })
        : BadRequest(new { code = exception.Code, field = exception.Field, message = exception.Message });

    private async Task<bool> CanAccessAsync(IEnumerable<int> ids, CancellationToken ct) =>
        GetUserId() is { } userId &&
        await projectAccess.CanAccessConstructionRecordsAsync(userId, ConstructionRecordType.PunchItem, ids, ct);

    private int? GetUserId()
    {
        var raw = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");
        return int.TryParse(raw, out var id) ? id : null;
    }
}
