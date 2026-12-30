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
/// M4 Construction schedule (Tiến độ Gantt / NIH-141) endpoints — CRUD
/// on <see cref="Models.ConstructionTask"/>, progress updates, dependency
/// wiring and bulk archive. Guarded by <c>construction.tasks.view</c> /
/// <c>construction.tasks.manage</c>.
/// </summary>
[ApiController]
[Route("api/construction-tasks")]
[Route("api/v1/construction-tasks")]
[Authorize]
public class ConstructionTasksController(
    IConstructionTaskService svc,
    IProjectAccessService projectAccess,
    IPermissionService permissions,
    ISiteRecordArchiveService archive,
    IAuditLogger audit) : ControllerBase
{
    [HttpGet]
    [RequirePermission("construction.tasks", "view")]
    public async Task<ActionResult<ConstructionTaskListResponse>> List(
        [FromQuery] ConstructionTaskListParams parameters, CancellationToken ct)
    {
        var userId = GetUserId();
        if (!userId.HasValue) return Unauthorized();
        var accessibleIds = await projectAccess.GetAccessibleOperationalProjectIdsAsync(userId.Value, ct);
        if (parameters.OperationalProjectId.HasValue && !accessibleIds.Contains(parameters.OperationalProjectId.Value))
            return NotFound();
        try
        {
            return Ok(await svc.ListAsync(parameters, ct, accessibleIds));
        }
        catch (ConstructionTaskOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpGet("{id:int}")]
    [RequirePermission("construction.tasks", "view")]
    public async Task<ActionResult<ConstructionTaskResponse>> Get(int id, CancellationToken ct)
    {
        var userId = GetUserId();
        if (!userId.HasValue || !await CanAccessResourceAsync(userId.Value, id, ct)) return NotFound();
        var found = await svc.GetAsync(id, ct);
        return found is null ? NotFound() : Ok(found);
    }

    [HttpGet("assignable-users")]
    [RequirePermission("construction.tasks", "manage")]
    public async Task<ActionResult<IReadOnlySet<int>>> AssignableUsers(
        [FromQuery] int? operationalProjectId, [FromQuery] int? designProjectId, CancellationToken ct) =>
        GetUserId() is { } userId
            ? await this.ConstructionAssigneesAsync(projectAccess, userId, operationalProjectId, designProjectId, ct,
                list: projectId => projectAccess.GetConstructionTaskAssigneeIdsAsync(projectId, ct))
            : Unauthorized();

    [HttpPost]
    [RequirePermission("construction.tasks", "manage")]
    public async Task<ActionResult<ConstructionTaskResponse>> Create(
        [FromBody] CreateConstructionTaskRequest request, CancellationToken ct)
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
                Action = "construction-task.create",
                ResourceType = EntityTypes.ConstructionTask,
                ResourceId = response.Id.ToString(),
                Message = $"Construction task #{response.Id} ({response.TaskCode}) created on project {response.OperationalProjectId}.",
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
        catch (ConstructionTaskOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPut("{id:int}")]
    [RequirePermission("construction.tasks", "manage")]
    public async Task<ActionResult<ConstructionTaskResponse>> Update(
        int id, [FromBody] UpdateConstructionTaskRequest request, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        if (!await CanAccessResourceAsync(userId.Value, id, ct)) return NotFound();
        try
        {
            var response = await svc.UpdateAsync(id, request, userId.Value, ct);
            if (response is null) return NotFound();
            audit.Log(new AuditEvent
            {
                Action = "construction-task.update",
                ResourceType = EntityTypes.ConstructionTask,
                ResourceId = id.ToString(),
                Message = $"Construction task #{id} updated.",
                NewValue = response,
            });
            return Ok(response);
        }
        catch (ConstructionProjectKeyException exception)
        {
            return BadRequest(new { code = exception.Code, field = exception.Field, message = exception.Message });
        }
        catch (ConstructionTaskOperationException ex)
        {
            return BadRequest(new { code = ex.Code, message = ex.Message });
        }
        catch (CrmConcurrencyException ex)
        {
            return Conflict(new { message = ex.Message });
        }
    }

    [HttpGet("{id:int}/priority-history")]
    [RequirePermission("construction.tasks", "view")]
    public async Task<ActionResult<IReadOnlyList<TaskPriorityChangeResponse>>> GetPriorityHistory(
        int id, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        if (!await CanAccessResourceAsync(userId.Value, id, ct)) return NotFound();
        return Ok(await svc.GetPriorityHistoryAsync(id, ct));
    }

    [HttpPut("{id:int}/priority")]
    [RequirePermission("construction.tasks", "view")]
    public async Task<ActionResult<ConstructionTaskResponse>> SetPriority(
        int id, [FromBody] SetTaskPriorityRequest request, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        if (!await CanAccessResourceAsync(userId.Value, id, ct)) return NotFound();
        try
        {
            var canManage = await permissions.HasAsync(userId.Value, "construction.tasks.manage", ct);
            var response = await svc.SetPriorityAsync(id, request, userId.Value, canManage, ct);
            if (response is null) return NotFound();
            audit.Log(new AuditEvent
            {
                Action = "construction-task.priority",
                ResourceType = EntityTypes.ConstructionTask,
                ResourceId = id.ToString(),
                Message = $"Construction task #{id} priority -> {response.Priority}.",
                NewValue = response,
            });
            return Ok(response);
        }
        catch (ConstructionTaskOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPatch("{id:int}/progress")]
    [RequirePermission("construction.tasks", "manage")]
    public async Task<ActionResult<ConstructionTaskResponse>> UpdateProgress(
        int id, [FromBody] UpdateConstructionTaskProgressRequest request, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        if (!await CanAccessResourceAsync(userId.Value, id, ct)) return NotFound();
        try
        {
            var response = await svc.UpdateProgressAsync(id, request, userId.Value, ct);
            if (response is null) return NotFound();
            audit.Log(new AuditEvent
            {
                Action = "construction-task.progress",
                ResourceType = EntityTypes.ConstructionTask,
                ResourceId = id.ToString(),
                Message = $"Construction task #{id} progress -> {response.ProgressPercent}% ({response.Status}).",
                NewValue = response,
            });
            return Ok(response);
        }
        catch (ConstructionTaskOperationException ex)
        {
            return BadRequest(new { code = ex.Code, message = ex.Message });
        }
    }

    [HttpPut("{id:int}/predecessors")]
    [RequirePermission("construction.tasks", "manage")]
    public async Task<ActionResult<ConstructionTaskResponse>> SetPredecessors(
        int id, [FromBody] SetConstructionTaskPredecessorsRequest request, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        if (!await CanAccessResourceAsync(userId.Value, id, ct)) return NotFound();
        try
        {
            var response = await svc.SetPredecessorsAsync(id, request, userId.Value, ct);
            audit.Log(new AuditEvent
            {
                Action = "construction-task.predecessors",
                ResourceType = EntityTypes.ConstructionTask,
                ResourceId = id.ToString(),
                Message = $"Construction task #{id} predecessors set ({response.Predecessors.Count} edge(s)).",
                NewValue = response,
            });
            return Ok(response);
        }
        catch (ConstructionTaskOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpGet("{id:int}/drawings")]
    [RequirePermission("construction.tasks", "view")]
    public async Task<ActionResult<ConstructionTaskDrawingsResponse>> GetDrawings(int id, CancellationToken ct)
    {
        var userId = GetUserId();
        if (!userId.HasValue || !await CanAccessResourceAsync(userId.Value, id, ct)) return NotFound();
        var visibleDossierIds = await projectAccess.GetAccessibleDesignProjectIdsAsync(userId.Value, ct);
        var response = await svc.GetDrawingsAsync(id, visibleDossierIds, ct);
        return response is null ? NotFound() : Ok(response);
    }

    [HttpPut("{id:int}/drawings")]
    [RequirePermission("construction.tasks", "manage")]
    public async Task<ActionResult<ConstructionTaskDrawingsResponse>> SetDrawings(int id,
        [FromBody] SetConstructionTaskDrawingsRequest request, CancellationToken ct)
    {
        var userId = GetUserId();
        if (!userId.HasValue || !await CanAccessResourceAsync(userId.Value, id, ct)) return NotFound();
        try
        {
            var visibleDossierIds = await projectAccess.GetAccessibleDesignProjectIdsAsync(userId.Value, ct);
            var response = await svc.SetDrawingsAsync(id, request, userId.Value, visibleDossierIds, ct);
            if (response is null) return NotFound();
            audit.Log(new AuditEvent
            {
                Action = "construction-task.drawings",
                ResourceType = EntityTypes.ConstructionTask,
                ResourceId = id.ToString(),
                NewValue = response.Linked,
                Message = $"Construction task #{id} drawing links updated.",
            });
            return Ok(response);
        }
        catch (ConstructionTaskOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (CrmConcurrencyException ex)
        {
            return Conflict(new { message = ex.Message });
        }
    }

    [HttpGet("{id:int}/drawings/{itemId:int}/content")]
    [RequirePermission("construction.tasks", "view")]
    public async Task<IActionResult> GetDrawingContent(int id, int itemId,
        [FromServices] IShopDrawingService drawings, CancellationToken ct)
    {
        var userId = GetUserId();
        if (!userId.HasValue || !await CanAccessResourceAsync(userId.Value, id, ct)) return NotFound();
        var visibleDossierIds = await projectAccess.GetAccessibleDesignProjectIdsAsync(userId.Value, ct);
        var links = await svc.GetDrawingsAsync(id, visibleDossierIds, ct);
        var drawing = links?.Linked.FirstOrDefault(x => x.IfcReleaseItemId == itemId);
        if (drawing is null) return NotFound();
        var content = await drawings.GetContentAsync(drawing.ShopDrawingId, ct);
        return content is null ? NotFound() :
            PhysicalFile(content.FullPath, content.ContentType, content.OriginalFileName, enableRangeProcessing: true);
    }


    [HttpPost("{id:int}/archive"), RequirePermission("construction.tasks", "archive"), RequirePermission("construction.tasks", "view")]
    public Task<IActionResult> ArchiveConstructionTask(int id, ArchiveRecordRequest request, CancellationToken ct) =>
        RunSiteArchive(id, async uid => await archive.ArchiveAsync<ConstructionTask>(null, id, uid, request.Reason, ct) ? new { id } : null, ct);

    [HttpPost("{id:int}/restore"), RequirePermission("construction.tasks", "restore"), RequirePermission("construction.tasks", "view")]
    public Task<IActionResult> RestoreConstructionTask(int id, CancellationToken ct) =>
        RunSiteArchive(id, async uid => await archive.RestoreAsync<ConstructionTask>(null, id, uid, ct) ? new { id } : null, ct);

    [HttpGet("{id:int}/deletion-impact"), RequirePermission("construction.tasks", "purge"), RequirePermission("construction.tasks", "view")]
    public Task<IActionResult> ConstructionTaskImpact(int id, CancellationToken ct) =>
        RunSiteArchive(id, _ => archive.ImpactAsync<ConstructionTask>(null, id, ct), ct);

    [HttpDelete("{id:int}"), RequirePermission("construction.tasks", "purge"), RequirePermission("construction.tasks", "view")]
    public Task<IActionResult> PurgeConstructionTask(int id, ConfirmDeletionRequest request, CancellationToken ct) =>
        RunSiteArchive(id, async uid => await archive.PurgeAsync<ConstructionTask>(null, id, uid, request, ct) ? new { id } : null, ct);

    private async Task<IActionResult> RunSiteArchive<T>(int id, Func<int, Task<T?>> action, CancellationToken ct)
        where T : class
    {
        if (GetUserId() is not int uid) return Unauthorized();
        if (!(await CanAccessResourceAsync(uid, id, ct))) return NotFound();
        var response = await action(uid);
        return response is null ? NotFound() : Ok(response);
    }

    [HttpPost("bulk-archive"), RequirePermission("construction.tasks", "archive"), RequirePermission("construction.tasks", "view")]
    public async Task<IActionResult> BulkArchive(BulkArchiveRecordsRequest request, CancellationToken ct)
    {
        if (GetUserId() is not int uid) return Unauthorized();
        if (request.Ids.Count is 0 or > RecordArchiving.MaxBulk)
            throw new RecordArchiveException("Chọn từ 1 đến 100 hồ sơ.", "RECORD_ARCHIVE_BULK_LIMIT");
        if (!await projectAccess.CanAccessConstructionRecordsAsync(uid, ConstructionRecordType.ConstructionTask, request.Ids, ct))
            return NotFound();
        return Ok(await archive.BulkArchiveAsync<ConstructionTask>(uid, request, ct));
    }

    private int? GetUserId()
    {
        var raw = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");
        return int.TryParse(raw, out var id) ? id : null;
    }

    private Task<bool> CanAccessResourceAsync(int userId, int resourceId, CancellationToken ct) =>
        projectAccess.CanAccessConstructionRecordsAsync(userId, ConstructionRecordType.ConstructionTask, [resourceId], ct);
}
