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

[ApiController]
[Route("api/operational-projects/{projectId:int}/hse-violations")]
[Route("api/v1/operational-projects/{projectId:int}/hse-violations")]
[Authorize]
public sealed class HseViolationsController(
    IHseViolationService service,
    IHseViolationEvidenceService evidence,
    IProjectAccessService access,
    IPermissionService permissions,
    ISiteRecordArchiveService archive,
    IAuditLogger audit,
    ILogger<HseViolationsController> logger) : ControllerBase
{
    [HttpGet]
    [RequirePermission("construction.hse", "view")]
    public async Task<ActionResult<HseViolationListResponse>> List(
        int projectId,
        [FromQuery] HseViolationListParams parameters,
        CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        if (!await access.CanViewOperationalProjectAsync(userId.Value, projectId, ct)) return NotFound();
        var result = await service.ListAsync(projectId, parameters, await CanViewSensitiveAsync(userId.Value, ct), ct);
        await FilterFineDocumentsAsync(result.Items, userId.Value, ct);
        return Ok(result);
    }

    [HttpGet("{id:int}")]
    [RequirePermission("construction.hse", "view")]
    public async Task<ActionResult<HseViolationResponse>> Get(int projectId, int id, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        if (!await access.CanViewOperationalProjectAsync(userId.Value, projectId, ct)) return NotFound();
        var result = await service.GetAsync(projectId, id, await CanViewSensitiveAsync(userId.Value, ct), ct);
        if (result is null) return NotFound();
        await FilterFineDocumentsAsync([result], userId.Value, ct);
        CrmConcurrency.SetResponseEntityTag(Response, result.RowVersion);
        return Ok(result);
    }

    [HttpPost]
    [RequirePermission("construction.hse", "manage")]
    [Idempotency("construction.hse.create", requireKey: true)]
    public async Task<ActionResult<HseViolationResponse>> Create(
        int projectId,
        [FromBody] CreateHseViolationRequest request,
        CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        if (!await access.CanViewOperationalProjectAsync(userId.Value, projectId, ct)) return NotFound();
        return await ExecuteAsync(projectId, null, "hse-violation.create", async () =>
            await service.CreateAsync(projectId, request, userId.Value, ct), true);
    }

    [HttpPut("{id:int}")]
    [RequirePermission("construction.hse", "manage")]
    [Idempotency("construction.hse.update", requireKey: true)]
    public async Task<ActionResult<HseViolationResponse>> Update(
        int projectId,
        int id,
        [FromBody] UpdateHseViolationRequest request,
        CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        if (!await access.CanViewOperationalProjectAsync(userId.Value, projectId, ct)) return NotFound();
        request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion);
        return await ExecuteAsync(projectId, id, "hse-violation.update", () =>
            service.UpdateAsync(projectId, id, request, userId.Value, ct));
    }

    [HttpPost("{id:int}/report")]
    [RequirePermission("construction.hse", "manage")]
    [Idempotency("construction.hse.report", requireKey: true)]
    public Task<ActionResult<HseViolationResponse>> Report(int projectId, int id, [FromBody] TransitionHseViolationRequest request, CancellationToken ct) =>
        Transition(projectId, id, HseViolationStatus.Reported, request, "hse-violation.report", ct);

    [HttpPost("{id:int}/confirm")]
    [RequirePermission("construction.hse", "confirm")]
    [Idempotency("construction.hse.confirm", requireKey: true)]
    public Task<ActionResult<HseViolationResponse>> Confirm(int projectId, int id, [FromBody] TransitionHseViolationRequest request, CancellationToken ct) =>
        Transition(projectId, id, HseViolationStatus.Confirmed, request, "hse-violation.confirm", ct);

    [HttpPost("{id:int}/reject")]
    [RequirePermission("construction.hse", "confirm")]
    [Idempotency("construction.hse.reject", requireKey: true)]
    public Task<ActionResult<HseViolationResponse>> Reject(int projectId, int id, [FromBody] TransitionHseViolationRequest request, CancellationToken ct) =>
        Transition(projectId, id, HseViolationStatus.Rejected, request, "hse-violation.reject", ct);

    [HttpPost("{id:int}/remediate")]
    [RequirePermission("construction.hse", "manage")]
    [Idempotency("construction.hse.remediate", requireKey: true)]
    public Task<ActionResult<HseViolationResponse>> Remediate(int projectId, int id, [FromBody] TransitionHseViolationRequest request, CancellationToken ct) =>
        Transition(projectId, id, HseViolationStatus.Remediated, request, "hse-violation.remediate", ct);

    [HttpPost("{id:int}/cancel")]
    [RequirePermission("construction.hse", "confirm")]
    [Idempotency("construction.hse.cancel", requireKey: true)]
    public Task<ActionResult<HseViolationResponse>> Cancel(int projectId, int id, [FromBody] TransitionHseViolationRequest request, CancellationToken ct) =>
        Transition(projectId, id, HseViolationStatus.Cancelled, request, "hse-violation.cancel", ct);

    [HttpPost("{id:int}/close")]
    [RequirePermission("construction.hse", "close")]
    [Idempotency("construction.hse.close", requireKey: true)]
    public Task<ActionResult<HseViolationResponse>> Close(int projectId, int id, [FromBody] TransitionHseViolationRequest request, CancellationToken ct) =>
        Transition(projectId, id, HseViolationStatus.Closed, request, "hse-violation.close", ct);

    [HttpPost("{id:int}/corrections")]
    [RequirePermission("construction.hse", "confirm")]
    [Idempotency("construction.hse.correct", requireKey: true)]
    public async Task<ActionResult<HseViolationResponse>> Correct(
        int projectId,
        int id,
        [FromBody] CorrectHseViolationRequest request,
        CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        if (!await access.CanViewOperationalProjectAsync(userId.Value, projectId, ct)) return NotFound();
        request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion);
        return await ExecuteAsync(projectId, id, "hse-violation.correct", () =>
            service.CorrectAsync(projectId, id, request, userId.Value, ct));
    }


    [HttpPost("{id:int}/reopen")]
    [RequirePermission("construction.hse", "confirm")]
    [Idempotency("construction.hse.reopen", requireKey: true)]
    public async Task<ActionResult<HseViolationResponse>> Reopen(int projectId, int id, [FromBody] TransitionHseViolationRequest request, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        if (!await access.CanViewOperationalProjectAsync(userId.Value, projectId, ct)) return NotFound();
        request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion);
        return await ExecuteAsync(projectId, id, "hse-violation.reopen", () =>
            service.ReopenAsync(projectId, id, request, userId.Value, ct));
    }

    [HttpPost("{id:int}/declarations")]
    [RequirePermission("construction.hse", "manage")]
    [Idempotency("construction.hse.declaration", requireKey: true)]
    public async Task<ActionResult<HseViolationResponse>> RecordDeclaration(
        int projectId, int id, [FromBody] RecordHseDeclarationRequest request, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        if (!await access.CanViewOperationalProjectAsync(userId.Value, projectId, ct)) return NotFound();
        return await ExecuteAsync(projectId, id, "hse-violation.declaration", () =>
            service.RecordDeclarationAsync(projectId, id, request, userId.Value, ct));
    }

    [HttpPost("{id:int}/alert")]
    [RequirePermission("construction.hse", "manage")]
    [Idempotency("construction.hse.alert", requireKey: true)]
    public async Task<ActionResult<HseViolationResponse>> ResendAlert(int projectId, int id, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        if (!await access.CanViewOperationalProjectAsync(userId.Value, projectId, ct)) return NotFound();
        return await ExecuteAsync(projectId, id, "hse-violation.alert", () => service.ResendAlertAsync(projectId, id, ct));
    }

    [HttpPost("{id:int}/evidence")]
    [RequirePermission("construction.hse", "manage")]
    [RequestSizeLimit(ProjectDocumentStorageService.MaxFileSize + 1024 * 1024)]
    [Consumes("multipart/form-data")]
    public async Task<ActionResult<HseViolationResponse>> AddEvidence(
        int projectId, int id, IFormFile? file, [FromForm] int? round, [FromForm] string? kind, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        if (!await access.CanViewOperationalProjectAsync(userId.Value, projectId, ct)) return NotFound();
        try
        {
            if (Enum.TryParse<HseEvidenceKind>(kind, true, out var parsed) && parsed == HseEvidenceKind.FineDocument &&
                !HseFineService.CanRead(await permissions.GetForUserAsync(userId.Value, ct))) return Forbid();
            bool? added = null;
            return await ExecuteAsync(projectId, id, "hse-violation.evidence.add", async () =>
            {
                added = await evidence.AddAsync(projectId, id, file, round, kind, userId.Value, ct);
                return added is null ? null : await service.GetAsync(projectId, id, true, ct);
            }, changed: () => added == true);
        }
        catch (ProjectDocumentValidationException ex)
        {
            return BadRequest(new { code = HseViolationEvidenceService.FileInvalidCode, message = ex.Message });
        }
    }

    [HttpGet("{id:int}/evidence/{documentId:long}/content")]
    [RequirePermission("construction.hse", "view")]
    public async Task<IActionResult> EvidenceContent(int projectId, int id, long documentId, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        if (!await access.CanViewOperationalProjectAsync(userId.Value, projectId, ct)) return NotFound();
        try
        {
            var file = await evidence.DownloadAsync(projectId, id, documentId, userId.Value, ct);
            if (file is null) return NotFound();
            Response.ContentType = file.ContentType;
            await file.WriteToAsync(Response.Body, ct);
            return new EmptyResult();
        }
        catch (ProjectDocumentConflictException ex)
        {
            Response.ContentType = null;
            return Conflict(new { code = "HSE_EVIDENCE_MISSING", message = ex.Message });
        }
        catch (Google.GoogleApiException ex) when (
            ex.HttpStatusCode == System.Net.HttpStatusCode.NotFound && !Response.HasStarted)
        {
            // A preset file content type would leave no formatter for the JSON body.
            Response.ContentType = null;
            return Conflict(new { code = "DRIVE_FILE_MISSING", message = new ProjectDocumentFileMissingException().Message });
        }
    }

    [HttpPost("{id:int}/archive"), RequirePermission("construction.hse", "archive"), RequirePermission("construction.hse", "view")]
    public Task<IActionResult> ArchiveHseViolation(int projectId, int id, ArchiveRecordRequest request, CancellationToken ct) =>
        RunSiteArchive(projectId, async uid => await archive.ArchiveAsync<HseViolation>(projectId, id, uid, request.Reason, ct) ? new { id } : null, ct);

    [HttpPost("{id:int}/restore"), RequirePermission("construction.hse", "restore"), RequirePermission("construction.hse", "view")]
    public Task<IActionResult> RestoreHseViolation(int projectId, int id, CancellationToken ct) =>
        RunSiteArchive(projectId, async uid => await archive.RestoreAsync<HseViolation>(projectId, id, uid, ct) ? new { id } : null, ct);

    [HttpGet("{id:int}/deletion-impact"), RequirePermission("construction.hse", "purge"), RequirePermission("construction.hse", "view")]
    public Task<IActionResult> HseViolationImpact(int projectId, int id, CancellationToken ct) =>
        RunSiteArchive(projectId, _ => archive.ImpactAsync<HseViolation>(projectId, id, ct), ct);

    [HttpDelete("{id:int}"), RequirePermission("construction.hse", "purge"), RequirePermission("construction.hse", "view")]
    public Task<IActionResult> PurgeHseViolation(int projectId, int id, ConfirmDeletionRequest request, CancellationToken ct) =>
        RunSiteArchive(projectId, async uid => await archive.PurgeAsync<HseViolation>(projectId, id, uid, request, ct) ? new { id } : null, ct);

    private async Task<IActionResult> RunSiteArchive<T>(int projectId, Func<int, Task<T?>> action, CancellationToken ct)
        where T : class
    {
        if (GetUserId() is not int uid) return Unauthorized();
        if (!(await access.CanViewOperationalProjectAsync(uid, projectId, ct))) return NotFound();
        var response = await action(uid);
        return response is null ? NotFound() : Ok(response);
    }

    private async Task<ActionResult<HseViolationResponse>> Transition(
        int projectId,
        int id,
        HseViolationStatus next,
        TransitionHseViolationRequest request,
        string action,
        CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        if (!await access.CanViewOperationalProjectAsync(userId.Value, projectId, ct)) return NotFound();
        request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion);
        return await ExecuteAsync(projectId, id, action, () =>
            service.TransitionAsync(projectId, id, next, request, userId.Value, ct));
    }

    private async Task<ActionResult<HseViolationResponse>> ExecuteAsync(
        int projectId,
        int? id,
        string action,
        Func<Task<HseViolationResponse?>> operation,
        bool created = false,
        Func<bool>? changed = null)
    {
        try
        {
            var result = await operation();
            if (result is null) return NotFound();
            await FilterFineDocumentsAsync([result], GetUserId()!.Value, HttpContext.RequestAborted);
            // A retry that saved nothing writes no audit entry.
            if (changed?.Invoke() ?? true) audit.Log(new AuditEvent
            {
                Action = action,
                ResourceType = EntityTypes.HseViolation,
                ResourceId = result.Id.ToString(),
                Message = $"HSE violation {result.Code} changed in operational project #{projectId}.",
                NewValue = result,
            });
            CrmConcurrency.SetResponseEntityTag(Response, result.RowVersion);
            return created
                ? CreatedAtAction(nameof(Get), new { projectId, id = result.Id }, result)
                : Ok(result);
        }
        catch (HseViolationOperationException exception)
        {
            if (exception.Code is not null)
            {
                logger.LogWarning(
                    "HSE operation {Operation} rejected for project {ProjectId}, violation {ViolationId}, actor {ActorId}: {ErrorCode}. CorrelationId: {CorrelationId}",
                    action, projectId, id, GetUserId(), exception.Code, HttpContext.TraceIdentifier);
                return BadRequest(new
                {
                    code = exception.Code,
                    message = exception.Message,
                    operation = action,
                    projectId,
                    violationId = id,
                });
            }
            return BadRequest(new { message = exception.Message });
        }
    }

    private int? GetUserId()
    {
        var raw = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");
        return int.TryParse(raw, out var id) ? id : null;
    }

    private async Task FilterFineDocumentsAsync(List<HseViolationResponse> rows, int userId, CancellationToken ct)
    {
        if (rows.Any(x => x.Evidence.Any(e => e.Kind == nameof(HseEvidenceKind.FineDocument))) &&
            !HseFineService.CanRead(await permissions.GetForUserAsync(userId, ct)))
            foreach (var row in rows) row.Evidence.RemoveAll(e => e.Kind == nameof(HseEvidenceKind.FineDocument));
    }

    private async Task<bool> CanViewSensitiveAsync(int userId, CancellationToken ct) =>
        await permissions.HasAsync(userId, "construction.hse.manage", ct) ||
        await permissions.HasAsync(userId, "construction.hse.confirm", ct) ||
        await permissions.HasAsync(userId, "construction.hse.close", ct);
}
