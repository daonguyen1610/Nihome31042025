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
/// M4 Site Diary (Nhật ký công trình / NIH-142) endpoints — CRUD on
/// <see cref="Models.SiteDiary"/> plus the Draft → Submitted → Confirmed
/// workflow. Guarded by <c>construction.diary.view</c> /
/// <c>construction.diary.manage</c>; the confirm action needs the
/// stricter <c>construction.diary.confirm</c> permission.
/// </summary>
[ApiController]
[Route("api/site-diaries")]
[Route("api/v1/site-diaries")]
[Authorize]
public class SiteDiariesController(
    ISiteDiaryService svc,
    IProjectAccessService projectAccess,
    IPermissionService permissions,
    IAuditLogger audit) : ControllerBase
{
    [HttpGet]
    [RequirePermission("construction.diary", "view")]
    public async Task<ActionResult<SiteDiaryListResponse>> List(
        [FromQuery] SiteDiaryListParams parameters, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        var accessibleIds = await projectAccess.GetAccessibleOperationalProjectIdsAsync(userId.Value, ct);
        if (parameters.OperationalProjectId is { } projectId && !accessibleIds.Contains(projectId)) return NotFound();
        return Ok(await svc.ListAsync(parameters, ct, accessibleIds));
    }

    [HttpGet("{id:int}")]
    [RequirePermission("construction.diary", "view")]
    public async Task<ActionResult<SiteDiaryResponse>> Get(int id, CancellationToken ct)
    {
        if (!await CanAccessAsync([id], ct)) return NotFound();
        var found = await svc.GetAsync(id, ct);
        return found is null ? NotFound() : Ok(found);
    }

    [HttpGet("report")]
    [RequirePermission("construction.diary", "view")]
    public async Task<IActionResult> Report(int operationalProjectId, string period, DateOnly? anchor, CancellationToken ct)
    {
        if (GetUserId() is not int actor) return Unauthorized();
        var projects = await projectAccess.GetAccessibleOperationalProjectIdsAsync(actor, ct);
        if (!projects.Contains(operationalProjectId)) return NotFound();
        var showProgress = await permissions.HasAsync(actor, "construction.tasks.view", ct);
        try { return Ok(await svc.ReportAsync(operationalProjectId, period, anchor, showProgress, ct)); }
        catch (SiteDiaryOperationException ex) { return Rejected(ex); }
    }

    [HttpPost("{id:int}/photos")]
    [RequirePermission("construction.diary", "manage")]
    [RequestSizeLimit(ProjectDocumentStorageService.MultipartBodyLengthLimit)]
    [RequestFormLimits(MultipartBodyLengthLimit = ProjectDocumentStorageService.MultipartBodyLengthLimit)]
    public Task<IActionResult> UploadPhoto(int id, [FromForm] UploadSiteDiaryPhotoRequest request, CancellationToken ct) =>
        RunPhotoMutation(id, async actor => await svc.UploadPhotoAsync(id, request, actor, ct) is { } photo
            ? Ok(photo) : NotFound(), ct);

    [HttpGet("{id:int}/photos/{photoId:int}/content")]
    [RequirePermission("construction.diary", "view")]
    public async Task<IActionResult> PhotoContent(int id, int photoId, CancellationToken ct)
    {
        if (!await CanAccessAsync([id], ct)) return NotFound();
        try
        {
            var file = await svc.DownloadPhotoAsync(id, photoId, GetUserId()!.Value, ct);
            if (file is null) return NotFound();
            Response.ContentType = file.ContentType;
            Response.Headers["Cache-Control"] = "private, no-store";
            Response.Headers["X-Content-Type-Options"] = "nosniff";
            await file.WriteToAsync(Response.Body, ct);
            return new EmptyResult();
        }
        catch (ProjectDocumentFileMissingException ex)
        {
            return Conflict(new { code = "DRIVE_FILE_MISSING", message = ex.Message });
        }
    }

    [HttpDelete("{id:int}/photos/{photoId:int}")]
    [RequirePermission("construction.diary", "manage")]
    public Task<IActionResult> RemovePhoto(int id, int photoId, CancellationToken ct) =>
        RunPhotoMutation(id, async actor => await svc.RemovePhotoAsync(id, photoId, actor, ct)
            ? NoContent() : NotFound(), ct);

    private async Task<IActionResult> RunPhotoMutation(int id, Func<int, Task<IActionResult>> action, CancellationToken ct)
    {
        if (GetUserId() is not int actor) return Unauthorized();
        if (!await CanAccessAsync([id], ct)) return NotFound();
        try { return await action(actor); }
        catch (SiteDiaryOperationException ex) { return Rejected(ex); }
        catch (ProjectDocumentValidationException ex) { return BadRequest(new { code = "SITE_DIARY_PHOTO_INVALID", message = ex.Message }); }
        catch (ProjectDocumentConflictException) { return Retry(); }
        catch (Exception ex) when (SqlErrors.IsDeadlock(ex)) { return Retry(); }
    }

    [HttpPost]
    [RequirePermission("construction.diary", "manage")]
    public async Task<ActionResult<SiteDiaryResponse>> Create(
        [FromBody] CreateSiteDiaryRequest request, CancellationToken ct)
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
                Action = "site-diary.create",
                ResourceType = EntityTypes.SiteDiary,
                ResourceId = response.Id.ToString(),
                Message = $"Site diary #{response.Id} created for project {response.OperationalProjectId} on {response.DiaryDate:yyyy-MM-dd}.",
                NewValue = response,
            });
            return CreatedAtAction(nameof(Get), new { id = response.Id }, response);
        }
        catch (ConstructionProjectKeyException exception)
        {
            return BadRequest(new { code = exception.Code, field = exception.Field, message = exception.Message });
        }
        catch (SiteDiaryOperationException ex)
        {
            return BadRequest(new { message = ex.Message, code = ex.Code });
        }
    }

    [HttpPut("{id:int}")]
    [RequirePermission("construction.diary", "manage")]
    public async Task<ActionResult<SiteDiaryResponse>> Update(
        int id, [FromBody] UpdateSiteDiaryRequest request, CancellationToken ct)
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
                Action = "site-diary.update",
                ResourceType = EntityTypes.SiteDiary,
                ResourceId = id.ToString(),
                Message = $"Site diary #{id} updated.",
                NewValue = response,
            });
            return Ok(response);
        }
        catch (SiteDiaryOperationException ex)
        {
            return BadRequest(new { message = ex.Message, code = ex.Code });
        }
    }

    [HttpPost("{id:int}/submit")]
    [RequirePermission("construction.diary", "manage")]
    public async Task<ActionResult<SiteDiaryResponse>> Submit(int id, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        if (!await CanAccessAsync([id], ct)) return NotFound();
        try
        {
            var response = await svc.SubmitAsync(id, userId.Value, ct);
            audit.Log(new AuditEvent
            {
                Action = "site-diary.submit",
                ResourceType = EntityTypes.SiteDiary,
                ResourceId = id.ToString(),
                Message = $"Site diary #{id} submitted for confirmation.",
                NewValue = response,
            });
            return Ok(response);
        }
        catch (SiteDiaryOperationException ex)
        {
            return BadRequest(new { message = ex.Message, code = ex.Code });
        }
    }

    [HttpPost("{id:int}/confirm")]
    [RequirePermission("construction.diary", "confirm")]
    public async Task<ActionResult<SiteDiaryResponse>> Confirm(int id, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        if (!await CanAccessAsync([id], ct)) return NotFound();
        try
        {
            var response = await svc.ConfirmAsync(id, userId.Value, ct);
            audit.Log(new AuditEvent
            {
                Action = "site-diary.confirm",
                ResourceType = EntityTypes.SiteDiary,
                ResourceId = id.ToString(),
                Message = $"Site diary #{id} confirmed.",
                NewValue = response,
            });
            return Ok(response);
        }
        catch (SiteDiaryOperationException ex)
        {
            return BadRequest(new { message = ex.Message, code = ex.Code });
        }
    }

    [HttpPost("{id:int}/reopen")]
    [RequirePermission("construction.diary", "confirm")]
    public async Task<ActionResult<SiteDiaryResponse>> Reopen(int id, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        if (!await CanAccessAsync([id], ct)) return NotFound();
        try
        {
            var response = await svc.ReopenAsync(id, userId.Value, ct);
            audit.Log(new AuditEvent
            {
                Action = "site-diary.reopen",
                ResourceType = EntityTypes.SiteDiary,
                ResourceId = id.ToString(),
                Message = $"Site diary #{id} reopened to Draft.",
                NewValue = response,
            });
            return Ok(response);
        }
        catch (SiteDiaryOperationException ex)
        {
            return BadRequest(new { message = ex.Message, code = ex.Code });
        }
    }

    [HttpPost("{id:int}/archive")]
    [RequirePermission("construction.diary", "archive")]
    public async Task<IActionResult> Archive(int id, [FromBody] ArchiveSiteDiaryRequest request, CancellationToken ct)
    {
        if (!await CanAccessAsync([id], ct)) return NotFound();
        if (GetUserId() is not { } userId) return Unauthorized();
        try
        {
            if (!await svc.ArchiveAsync(id, request.Reason, userId, await HasConfirmAsync(userId, ct), ct))
                return NotFound();
            await LogArchiveAsync("site-diary.archive", id);
            return NoContent();
        }
        catch (SiteDiaryOperationException ex)
        {
            return Rejected(ex);
        }
    }

    [HttpPost("bulk-archive")]
    [RequirePermission("construction.diary", "archive")]
    public async Task<ActionResult<SiteDiaryBulkArchiveResponse>> BulkArchive(
        [FromBody] BulkArchiveSiteDiariesRequest request, CancellationToken ct)
    {
        if (!await CanAccessAsync(request.Ids ?? [], ct)) return NotFound();
        if (GetUserId() is not { } userId) return Unauthorized();
        try
        {
            var result = await svc.BulkArchiveAsync(
                request.Ids ?? [], request.Reason, userId, await HasConfirmAsync(userId, ct), ct);
            foreach (var id in result.ArchivedIds) await LogArchiveAsync("site-diary.archive", id);
            return Ok(result);
        }
        catch (SiteDiaryOperationException ex)
        {
            return Rejected(ex);
        }
    }

    [HttpPost("{id:int}/restore")]
    [RequirePermission("construction.diary", "restore")]
    public async Task<ActionResult<SiteDiaryResponse>> Restore(int id, CancellationToken ct)
    {
        if (!await CanAccessAsync([id], ct)) return NotFound();
        if (GetUserId() is not { } userId) return Unauthorized();
        try
        {
            var archived = await svc.GetAsync(id, ct);
            var restored = await svc.RestoreAsync(id, userId, await HasConfirmAsync(userId, ct), ct);
            if (restored is null) return NotFound();
            audit.Log(new AuditEvent
            {
                Action = "site-diary.restore",
                ResourceType = EntityTypes.SiteDiary,
                ResourceId = id.ToString(),
                Message = $"Site diary #{id} restored.",
                OldValue = archived,
            });
            return Ok(restored);
        }
        catch (SiteDiaryOperationException ex)
        {
            return Rejected(ex);
        }
        catch (Exception ex) when (SqlErrors.IsDeadlock(ex))
        {
            return Retry();
        }
    }

    [HttpGet("{id:int}/deletion-impact")]
    [RequirePermission("construction.diary", "purge")]
    public async Task<ActionResult<DeletionImpactResponse>> DeletionImpact(int id, CancellationToken ct)
    {
        if (!await CanAccessAsync([id], ct)) return NotFound();
        try
        {
            var impact = await svc.GetDeletionImpactAsync(id, ct);
            return impact is null ? NotFound() : Ok(impact);
        }
        catch (SiteDiaryOperationException ex)
        {
            return Rejected(ex);
        }
    }

    [HttpDelete("{id:int}")]
    [RequirePermission("construction.diary", "purge")]
    public async Task<IActionResult> Delete(int id, [FromBody] ConfirmDeletionRequest request, CancellationToken ct)
    {
        if (GetUserId() is not { } userId) return Unauthorized();
        if (!await CanAccessAsync([id], ct)) return NotFound();
        try
        {
            var snapshot = await svc.GetAsync(id, ct);
            if (snapshot is null || !await svc.PurgeAsync(id, request, userId, ct)) return NotFound();
            audit.Log(new AuditEvent
            {
                Action = "site-diary.purge",
                ResourceType = EntityTypes.SiteDiary,
                ResourceId = id.ToString(),
                Message = $"Site diary #{id} permanently deleted.",
                OldValue = snapshot,
            });
            return NoContent();
        }
        catch (SiteDiaryOperationException ex)
        {
            return Rejected(ex);
        }
        catch (DeletionPlanChangedException ex)
        {
            return Conflict(new { message = ex.Message, code = SiteDiaryService.DeletionPlanChangedCode });
        }
        catch (Exception ex) when (SqlErrors.IsDeadlock(ex))
        {
            return Retry();
        }
    }

    // The response carries the reason, the restore deadline and the status the diary keeps.
    // Runs after the commit, so it ignores the request token.
    private async Task LogArchiveAsync(string action, int id) => audit.Log(new AuditEvent
    {
        Action = action,
        ResourceType = EntityTypes.SiteDiary,
        ResourceId = id.ToString(),
        Message = $"Site diary #{id} archived.",
        NewValue = await svc.GetAsync(id, CancellationToken.None),
    });

    private ConflictObjectResult Retry() => Conflict(new { code = SqlErrors.RetryCode, message = SqlErrors.RetryMessage });

    private Task<bool> HasConfirmAsync(int userId, CancellationToken ct) =>
        permissions.HasAsync(userId, "construction.diary.confirm", ct);

    private ObjectResult Rejected(SiteDiaryOperationException ex) =>
        ex.Code == SiteDiaryService.LockedNeedsConfirmCode
            ? StatusCode(StatusCodes.Status403Forbidden, new { message = ex.Message, code = ex.Code })
        : ex.Code is SiteDiaryService.RestoreExpiredCode or SiteDiaryService.RestoreDateTakenCode
            or SiteDiaryService.AlreadyArchivedCode
            ? Conflict(new { message = ex.Message, code = ex.Code })
            : BadRequest(new { message = ex.Message, code = ex.Code });

    private async Task<bool> CanAccessAsync(IEnumerable<int> ids, CancellationToken ct) =>
        GetUserId() is { } userId &&
        await projectAccess.CanAccessConstructionRecordsAsync(userId, ConstructionRecordType.SiteDiary, ids, ct);

    private int? GetUserId()
    {
        var raw = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");
        return int.TryParse(raw, out var id) ? id : null;
    }
}
