using NihomeBackend.Models;
using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using NihomeBackend.Authorization;
using NihomeBackend.Constants;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Services;
using NihomeBackend.Services.Audit;
using NihomeBackend.Services.HardDelete;

namespace NihomeBackend.Controllers;

/// <summary>
/// CRM Tender (Gói thầu) endpoints — list / detail / CRUD plus the
/// NIH-97 detail-page workflow (checklist inline-edit, capability-doc
/// library attach, Mark Won / Mark Lost, timeline).
/// </summary>
[ApiController]
[Route("api/tenders")]
[Route("api/v1/tenders")]
[Authorize]
public class TendersController(
    ITenderService svc,
    IWebHostEnvironment env,
    IAuditLogger audit,
    IPermissionService permissions,
    SiteSettingsService settings,
    IApprovalDelegationService delegations) : ControllerBase
{
    // File types and the per-file limit follow BusinessFileRules and the
    // administrator's setting (Cài đặt → Giới hạn tệp gói thầu). Physical files
    // land under wwwroot/files/tenders and are served only through the
    // resource-bound content endpoint below.
    private const string StorageSubfolder = "tenders";

    [HttpGet]
    [RequirePermission("crm.tenders", "view")]
    public async Task<ActionResult<TenderListResponse>> List([FromQuery] TenderListParams parameters, CancellationToken ct)
    {
        var result = await svc.ListAsync(parameters, ct);
        return Ok(result);
    }

    [HttpGet("{id:int}")]
    [RequirePermission("crm.tenders", "view")]
    public async Task<ActionResult<TenderResponse>> Get(int id, CancellationToken ct)
    {
        var found = await svc.GetAsync(id, ct);
        return found is null ? NotFound() : Ok(found);
    }

    [HttpGet("statistics")]
    [RequirePermission("crm.tenders", "view")]
    public async Task<ActionResult<TenderStatisticsResponse>> Statistics(
        [FromQuery] TenderStatisticsParams parameters, CancellationToken ct)
        => Ok(await svc.StatisticsAsync(parameters, ct));

    [HttpGet("report-preparers")]
    [RequirePermission("crm.tenders", "view")]
    public async Task<ActionResult<IReadOnlyList<TenderAssigneeOptionResponse>>> ReportPreparers(CancellationToken ct)
        => Ok(await svc.ListReportPreparersAsync(ct));

    [HttpGet("report-customers")]
    [RequirePermission("crm.tenders", "view")]
    public async Task<ActionResult<IReadOnlyList<TenderCustomerOptionResponse>>> ReportCustomers(CancellationToken ct)
        => Ok(await svc.ListReportCustomersAsync(ct));

    [HttpGet("{id:int}/readiness")]
    [RequirePermission("crm.tenders", "view")]
    public async Task<ActionResult<TenderReadinessResponse>> Readiness(int id, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        var readiness = await svc.GetReadinessAsync(id, userId.Value, ct);
        return readiness is null ? NotFound() : Ok(readiness);
    }

    [HttpGet("plan-sections")]
    [RequirePermission("crm.tenders", "view")]
    public async Task<ActionResult<List<MasterDataOptionResponse>>> GetPlanSections(
        [FromServices] MasterDataService masterData, [FromQuery] string lang = "vi",
        CancellationToken ct = default) =>
        Ok(await masterData.GetByCategoryAsync(MasterDataOption.TenderPlanSectionCategory,
            includeInactive: true, lang, ct));

    [HttpGet("assignee-options")]
    [RequirePermission("crm.tenders", "manage")]
    public async Task<ActionResult<IReadOnlyList<TenderAssigneeOptionResponse>>> AssigneeOptions(
        CancellationToken ct) => Ok(await svc.ListAssigneeOptionsAsync(ct));

    [HttpPost]
    [RequirePermission("crm.tenders", "manage")]
    public async Task<ActionResult<TenderResponse>> Create([FromBody] CreateTenderRequest request,
        [FromServices] IProjectAccessService projects, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        if (request.OperationalProjectId is int projectId &&
            !await projects.CanViewOperationalProjectAsync(userId.Value, projectId, ct)) return NotFound();
        try
        {
            var response = await svc.CreateAsync(request, userId.Value, ct);
            audit.Log(new AuditEvent
            {
                Action = "tender.create",
                ResourceType = EntityTypes.Tender,
                ResourceId = response.Id.ToString(),
                Message = $"Tender #{response.Id} ({response.Code}) created.",
                NewValue = response,
            });
            return CreatedAtAction(nameof(Get), new { id = response.Id }, response);
        }
        catch (TenderOperationException ex)
        {
            return LogAndBadRequest("tender.create", ex);
        }
    }

    [HttpPut("{id:int}")]
    [RequirePermission("crm.tenders", "manage")]
    public async Task<ActionResult<TenderResponse>> Update(int id, [FromBody] UpdateTenderRequest request,
        [FromServices] IProjectAccessService projects, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        if (request.OperationalProjectId is int projectId &&
            !await projects.CanViewOperationalProjectAsync(userId.Value, projectId, ct)) return NotFound();
        try
        {
            request.RowVersion = CrmConcurrency.ResolveRequestToken(Request, request.RowVersion);
            var response = await svc.UpdateAsync(id, request, userId.Value, ct);
            if (response is null) return NotFound();
            audit.Log(new AuditEvent
            {
                Action = "tender.update",
                ResourceType = EntityTypes.Tender,
                ResourceId = id.ToString(),
                Message = $"Tender #{id} updated (status={response.Status}).",
                NewValue = response,
            });
            return Ok(response);
        }
        catch (TenderOperationException ex)
        {
            return LogAndBadRequest("tender.update", ex, id);
        }
    }

    [HttpPost("{id:int}/archive"), RequirePermission("crm.tenders", "archive"), RequirePermission("crm.tenders", "view")]
    public async Task<IActionResult> Archive(
        int id, ArchiveRecordRequest request, [FromServices] ISalesRecordArchiveService archive, CancellationToken ct)
    {
        if (GetUserId() is not int userId) return Unauthorized();
        return await archive.ArchiveAsync<Tender>(id, userId, request.Reason, ct) ? NoContent() : NotFound();
    }

    [HttpPost("{id:int}/restore"), RequirePermission("crm.tenders", "restore"), RequirePermission("crm.tenders", "view")]
    public async Task<IActionResult> Restore(
        int id, [FromServices] ISalesRecordArchiveService archive, CancellationToken ct)
    {
        if (GetUserId() is not int userId) return Unauthorized();
        return await archive.RestoreAsync<Tender>(id, userId, ct) ? NoContent() : NotFound();
    }

    [HttpDelete("{id:int}")]
    [RequirePermission("crm.tenders", "purge")]
    [RequirePermission("crm.tenders", "view")]
    public async Task<IActionResult> Delete(
        int id,
        [FromBody] ConfirmDeletionRequest request,
        CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        try
        {
            var result = await svc.DeleteAsync(id, request, userId.Value, ct);
            if (result is null) return NotFound();
            return result.IsComplete ? NoContent() : AcceptedOperation(result);
        }
        catch (TenderOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (DeletionPlanChangedException ex)
        {
            return Conflict(new { message = ex.Message });
        }
        catch (HardDeleteOperationConflictException ex)
        {
            return Conflict(new { message = ex.Message });
        }
    }

    [HttpGet("{id:int}/deletion-impact")]
    [RequirePermission("crm.tenders", "purge")]
    [RequirePermission("crm.tenders", "view")]
    public async Task<ActionResult<DeletionImpactResponse>> GetDeletionImpact(
        int id, CancellationToken ct)
    {
        var impact = await svc.GetDeletionImpactAsync(id, ct);
        return impact is null ? NotFound() : Ok(impact);
    }

    // ---------- helpers ----------

    private ActionResult<TenderResponse> LogAndBadRequest(string action, TenderOperationException ex, int? id = null)
    {
        audit.Log(new AuditEvent
        {
            Action = action,
            ResourceType = EntityTypes.Tender,
            ResourceId = id?.ToString(),
            Message = ex.Message,
            Status = AuditStatus.Failure,
            FailureReason = ex.Message,
        });
        return ex.Code is null
            ? BadRequest(new { message = ex.Message })
            : StatusCode(ex.Status, new { message = ex.Message, code = ex.Code, field = ex.Field });
    }

    private IActionResult AcceptedOperation(HardDeleteOperationResult result)
    {
        Response.Headers.Location = Url.Action(
            nameof(HardDeleteOperationsController.GetStatus),
            "HardDeleteOperations",
            new { operationId = result.OperationId })!;
        return StatusCode(StatusCodes.Status202Accepted, result);
    }

    // -------- NIH-97 detail-page workflow --------

    private string ChecklistVersion() => Request.Headers.IfMatch.FirstOrDefault() ?? string.Empty;

    [HttpPost("{id:int}/checklist")]
    [RequirePermission("crm.tenders", "manage")]
    public async Task<ActionResult<TenderResponse>> CreateChecklistItem(
        int id, [FromBody] CreateTenderChecklistItemRequest request, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        try
        {
            var updated = await svc.CreateChecklistItemAsync(id, request, userId.Value, ct, ChecklistVersion());
            if (updated is null) return NotFound();
            audit.Log(new AuditEvent
            {
                Action = "tender.checklist.create",
                ResourceType = EntityTypes.Tender,
                ResourceId = id.ToString(),
                Message = $"Tender #{id} custom checklist item created.",
            });
            CrmConcurrency.SetResponseEntityTag(Response, updated.RowVersion);
            return Ok(updated);
        }
        catch (TenderOperationException ex)
        {
            return LogAndBadRequest("tender.checklist.create", ex, id);
        }
    }

    [HttpPost("{id:int}/invitation-documents")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(ProjectDocumentStorageService.MultipartBodyLengthLimit)]
    [RequestFormLimits(MultipartBodyLengthLimit = ProjectDocumentStorageService.MaxFileSize)]
    [RequirePermission("crm.tenders", "manage")]
    public async Task<ActionResult<TenderResponse>> UploadInvitationDocument(
        int id, [FromForm] IFormFile? file, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        await svc.EnsureNotArchivedAsync(id, ct);
        var stored = await StoreUploadedFileAsync(file, "inv", ct);
        if (stored.Result is BadRequestObjectResult bad) return bad;
        if (stored.Payload is null) return BadRequest(new { message = "Không upload được file HSMT." });
        try
        {
            var updated = await svc.AttachInvitationDocumentAsync(id, stored.Payload.filePath,
                stored.Payload.originalFileName, stored.Payload.fileSize, stored.Payload.contentType,
                await ComputeSha256Async(stored.Payload.fullPath, ct), userId.Value, ct);
            if (updated is null)
            {
                DeleteStoredFile(stored.Payload.fullPath);
                return NotFound();
            }
            return Ok(updated);
        }
        catch (TenderOperationException ex)
        {
            DeleteStoredFile(stored.Payload.fullPath);
            return LogAndBadRequest("tender.invitation-document.upload", ex, id);
        }
        catch
        {
            try
            {
                var attached = await svc.IsInvitationDocumentAttachedAsync(
                    id, stored.Payload.filePath, CancellationToken.None);
                if (!attached) DeleteStoredFile(stored.Payload.fullPath);
            }
            catch
            {
            }
            throw;
        }
    }

    [HttpGet("{id:int}/invitation-documents/{documentId:int}/content")]
    [RequirePermission("crm.tenders", "view")]
    public async Task<IActionResult> GetInvitationDocumentContent(
        int id, int documentId, CancellationToken ct)
    {
        var file = await svc.GetInvitationDocumentAsync(id, documentId, ct);
        if (file is null) return NotFound();
        var fullPath = ResolveManagedChecklistFile(file.FilePath);
        if (fullPath is null || !System.IO.File.Exists(fullPath)) return NotFound();
        return PhysicalFile(fullPath, GetContentType(Path.GetExtension(fullPath)), file.OriginalFileName,
            enableRangeProcessing: true);
    }

    [HttpDelete("{id:int}/checklist/{itemId:int}")]
    [RequirePermission("crm.tenders", "manage")]
    public async Task<ActionResult<TenderResponse>> DeleteChecklistItem(
        int id, int itemId, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        try
        {
            var updated = await svc.DeleteChecklistItemAsync(id, itemId, userId.Value, ct, ChecklistVersion());
            if (updated is null) return NotFound();
            audit.Log(new AuditEvent
            {
                Action = "tender.checklist.delete",
                ResourceType = EntityTypes.Tender,
                ResourceId = id.ToString(),
                Message = $"Tender #{id} custom checklist item #{itemId} deleted.",
            });
            CrmConcurrency.SetResponseEntityTag(Response, updated.RowVersion);
            return Ok(updated);
        }
        catch (TenderOperationException ex)
        {
            return LogAndBadRequest("tender.checklist.delete", ex, id);
        }
    }

    [HttpPatch("{id:int}/checklist/{itemId:int}")]
    [RequirePermission("crm.tenders", "view")]
    public async Task<ActionResult<TenderResponse>> UpdateChecklistItem(
        int id, int itemId, [FromBody] UpdateTenderChecklistItemRequest request, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        try
        {
            var updated = await svc.UpdateChecklistItemAsync(id, itemId, request, userId.Value, ct, ChecklistVersion());
            if (updated is null) return NotFound();
            audit.Log(new AuditEvent
            {
                Action = "tender.checklist.update",
                ResourceType = EntityTypes.Tender,
                ResourceId = id.ToString(),
                Message = $"Tender #{id} checklist item #{itemId} updated.",
            });
            CrmConcurrency.SetResponseEntityTag(Response, updated.RowVersion);
            return Ok(updated);
        }
        catch (TenderOperationException ex)
        {
            return LogAndBadRequest("tender.checklist.update", ex, id);
        }
    }

    [HttpGet("{id:int}/checklist/{itemId:int}/content")]
    [RequirePermission("crm.tenders", "view")]
    public async Task<IActionResult> GetChecklistFileContent(
        int id, int itemId, CancellationToken ct)
    {
        var file = await svc.GetChecklistFileAsync(id, itemId, ct);
        if (file is null) return NotFound();

        var fullPath = ResolveManagedChecklistFile(file.FilePath);
        if (fullPath is null || !System.IO.File.Exists(fullPath)) return NotFound();

        return PhysicalFile(
            fullPath,
            GetContentType(Path.GetExtension(fullPath)),
            file.OriginalFileName,
            enableRangeProcessing: true);
    }

    [HttpPost("{id:int}/checklist/{itemId:int}/upload")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(ProjectDocumentStorageService.MultipartBodyLengthLimit)]
    [RequestFormLimits(MultipartBodyLengthLimit = ProjectDocumentStorageService.MaxFileSize)]
    [RequirePermission("crm.tenders", "view")]
    public async Task<ActionResult<TenderResponse>> UploadChecklistFile(
        int id, int itemId, [FromForm] IFormFile? file, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();

        await svc.EnsureNotArchivedAsync(id, ct);
        var stored = await StoreUploadedFileAsync(file, "cl", ct);
        if (stored.Result is BadRequestObjectResult bad) return bad;
        if (stored.Payload is null) return BadRequest(new { message = "Không upload được file." });

        try
        {
            var updated = await svc.AttachChecklistFileAsync(id, itemId,
                stored.Payload.filePath, stored.Payload.originalFileName,
                stored.Payload.fileSize, stored.Payload.contentType,
                await ComputeSha256Async(stored.Payload.fullPath, ct), userId.Value, ct, ChecklistVersion());
            if (updated is null)
            {
                DeleteStoredFile(stored.Payload.fullPath);
                return NotFound();
            }

            audit.Log(new AuditEvent
            {
                Action = "tender.checklist.upload",
                ResourceType = EntityTypes.Tender,
                ResourceId = id.ToString(),
                Message = $"Tender #{id} checklist #{itemId} — {stored.Payload.originalFileName}",
            });
            CrmConcurrency.SetResponseEntityTag(Response, updated.RowVersion);
            return Ok(updated);
        }
        catch (TenderOperationException ex)
        {
            DeleteStoredFile(stored.Payload.fullPath);
            return LogAndBadRequest("tender.checklist.upload", ex, id);
        }
        catch
        {
            try
            {
                var attached = await svc.IsChecklistFileAttachedAsync(
                    id, itemId, stored.Payload.filePath, CancellationToken.None);
                if (!attached) DeleteStoredFile(stored.Payload.fullPath);
            }
            catch
            {
            }
            throw;
        }
    }

    [HttpPost("{id:int}/checklist/attach-from-library")]
    [RequirePermission("crm.tenders", "view")]
    [RequirePermission("crm.capability-docs", "view")]
    public async Task<ActionResult<TenderResponse>> AttachChecklistFromLibrary(
        int id, [FromBody] AttachTenderChecklistFromLibraryRequest request, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        try
        {
            var updated = await svc.AttachChecklistFromLibraryAsync(id, request, userId.Value, ct, ChecklistVersion());
            if (updated is null) return NotFound();
            audit.Log(new AuditEvent
            {
                Action = "tender.checklist.attach-library",
                ResourceType = EntityTypes.Tender,
                ResourceId = id.ToString(),
                Message = $"Tender #{id} attached {request.Items.Count} library documents.",
            });
            CrmConcurrency.SetResponseEntityTag(Response, updated.RowVersion);
            return Ok(updated);
        }
        catch (TenderOperationException ex)
        {
            return LogAndBadRequest("tender.checklist.attach-library", ex, id);
        }
    }

    [HttpPost("{id:int}/mark-won")]
    [RequirePermission("crm.tenders", "mark-result")]
    public async Task<ActionResult<TenderResponse>> MarkWon(
        int id, [FromBody] MarkTenderWonRequest request, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        try
        {
            var updated = await svc.MarkWonAsync(id, request, userId.Value, ct);
            if (updated is null) return NotFound();
            audit.Log(new AuditEvent
            {
                Action = "tender.mark-won",
                ResourceType = EntityTypes.Tender,
                ResourceId = id.ToString(),
                Message = $"Tender #{id} → Won (opportunity #{request.OpportunityId}).",
            });
            return Ok(updated);
        }
        catch (TenderOperationException ex)
        {
            return LogAndBadRequest("tender.mark-won", ex, id);
        }
    }

    [HttpPost("{id:int}/mark-lost")]
    [RequirePermission("crm.tenders", "mark-result")]
    public async Task<ActionResult<TenderResponse>> MarkLost(
        int id, [FromBody] MarkTenderLostRequest request, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        try
        {
            var updated = await svc.MarkLostAsync(id, request, userId.Value, ct);
            if (updated is null) return NotFound();
            audit.Log(new AuditEvent
            {
                Action = "tender.mark-lost",
                ResourceType = EntityTypes.Tender,
                ResourceId = id.ToString(),
                Message = $"Tender #{id} → Lost ({request.ReasonCode}).",
            });
            return Ok(updated);
        }
        catch (TenderOperationException ex)
        {
            return LogAndBadRequest("tender.mark-lost", ex, id);
        }
    }

    [HttpGet("{id:int}/stage-approval/approvers")]
    [RequirePermission("crm.tenders", "manage")]
    public async Task<ActionResult<TenderStageApproverOptionsResponse>> StageApprovers(int id, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        var options = await svc.ListStageApproverOptionsAsync(id, userId.Value, ct);
        return options is null ? NotFound() : Ok(options);
    }

    [HttpPost("{id:int}/stage-approval/request")]
    [RequirePermission("crm.tenders", "manage")]
    public Task<ActionResult<TenderResponse>> RequestStageApproval(
        int id, [FromBody] RequestTenderStageApprovalRequest request, CancellationToken ct) =>
        StageActionAsync(id, "tender.stage.request",
            userId => svc.RequestStageApprovalAsync(id, request, userId, ct));

    // The assigned approver needs only view; the service checks they are the one assigned.
    [HttpPost("{id:int}/stage-approval/approve")]
    [RequirePermission("crm.tenders", "view")]
    [DelegableDecision(PendingApprovalSources.TenderStage)]
    public Task<ActionResult<TenderResponse>> ApproveStage(
        int id, [FromBody] TenderStageDecisionRequest request, CancellationToken ct) =>
        StageActionAsync(id, "tender.stage.approve",
            userId => delegations.DecideAsync(userId, PendingApprovalSources.TenderStage, id, ApprovalDelegationActions.Approve,
                actor => svc.ApproveStageAsync(id, request, actor, ct, userId), ct));

    [HttpPost("{id:int}/stage-approval/return")]
    [RequirePermission("crm.tenders", "view")]
    [DelegableDecision(PendingApprovalSources.TenderStage)]
    public Task<ActionResult<TenderResponse>> ReturnStage(
        int id, [FromBody] TenderStageDecisionRequest request, CancellationToken ct) =>
        StageActionAsync(id, "tender.stage.return",
            userId => delegations.DecideAsync(userId, PendingApprovalSources.TenderStage, id, ApprovalDelegationActions.Return,
                actor => svc.ReturnStageAsync(id, request, actor, ct, userId), ct), request.Note);

    private async Task<ActionResult<TenderResponse>> StageActionAsync(
        int id, string action, Func<int, Task<TenderResponse?>> run, string? reason = null)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        try
        {
            var updated = await run(userId.Value);
            if (updated is null) return NotFound();
            audit.Log(new AuditEvent
            {
                Action = action,
                ResourceType = EntityTypes.Tender,
                ResourceId = id.ToString(),
                Message = $"Tender #{id} stage {updated.Stage}" +
                    (updated.StageApproverName is null ? "." : $", chờ {updated.StageApproverName} duyệt.") +
                    (string.IsNullOrWhiteSpace(reason) ? "" : $" Lý do: {reason.Trim()}"),
            });
            return Ok(updated);
        }
        catch (ApprovalEmailMissingException ex)
        {
            return BadRequest(new
            {
                code = ex.Code,
                message = ex.Message,
                people = ex.People.Select(p => new { userId = p.UserId, name = p.Name }),
            });
        }
        catch (TenderOperationException ex)
        {
            return LogAndBadRequest(action, ex, id);
        }
    }

    [HttpPost("{id:int}/transition")]
    [RequirePermission("crm.tenders", "view")]
    public async Task<ActionResult<TenderResponse>> Transition(
        int id, [FromBody] TransitionTenderRequest request, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        var requiredPermission = string.Equals(request.Status, "Submitted", StringComparison.OrdinalIgnoreCase)
            ? "crm.tenders.submit"
            : "crm.tenders.mark-result";
        if (!await permissions.HasAsync(userId.Value, requiredPermission, ct))
            return Forbid();
        try
        {
            var updated = await svc.TransitionAsync(id, request, userId.Value, ct);
            if (updated is null) return NotFound();
            audit.Log(new AuditEvent
            {
                Action = "tender.transition",
                ResourceType = EntityTypes.Tender,
                ResourceId = id.ToString(),
                Message = $"Tender #{id} → {updated.Status}.",
                NewValue = updated,
            });
            return Ok(updated);
        }
        catch (TenderOperationException ex)
        {
            return LogAndBadRequest("tender.transition", ex, id);
        }
    }

    [HttpPost("{id:int}/submit")]
    [RequirePermission("crm.tenders", "submit")]
    [Idempotency("crm.tenders.submit", requireKey: true)]
    public async Task<ActionResult<TenderResponse>> Submit(
        int id, [FromBody] SubmitTenderRequest request, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        try
        {
            request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion);
            var updated = await svc.SubmitAsync(id, request, userId.Value, ct);
            if (updated is null) return NotFound();
            CrmConcurrency.SetResponseEntityTag(Response, updated.RowVersion);
            audit.Log(new AuditEvent
            {
                Action = "tender.submit",
                ResourceType = EntityTypes.Tender,
                ResourceId = id.ToString(),
                Message = $"Tender #{id} submission revision #{updated.Submissions.Max(item => item.Sequence)} created.",
            });
            return Ok(updated);
        }
        catch (TenderOperationException ex)
        {
            return LogAndBadRequest("tender.submit", ex, id);
        }
    }

    [HttpGet("{id:int}/timeline")]
    [RequirePermission("crm.tenders", "view")]
    public async Task<ActionResult<List<TenderTimelineEvent>>> Timeline(
        int id, [FromQuery] int limit = 100, CancellationToken ct = default)
    {
        var events = await svc.GetTimelineAsync(id, limit, ct);
        return events is null ? NotFound() : Ok(events);
    }

    // -------- upload helpers --------

    private sealed record UploadedPayload(
        string filePath,
        string originalFileName,
        long fileSize,
        string contentType,
        string fullPath);

    private struct StoredFile
    {
        public UploadedPayload? Payload;
        public IActionResult? Result;
    }

    private async Task<StoredFile> StoreUploadedFileAsync(IFormFile? file, string kindTag, CancellationToken ct)
    {
        if (file is null || file.Length == 0)
        {
            return new StoredFile { Result = BadRequest(new { message = "Chưa chọn file." }) };
        }
        if (BusinessFileRules.Problem(file, await settings.GetUploadLimitMbAsync(UploadLimitKind.Tenders, ct)) is { } problem)
        {
            return new StoredFile { Result = BadRequest(new { message = problem }) };
        }
        var extension = Path.GetExtension(file.FileName).ToLowerInvariant();

        var uploadDir = Path.Combine(env.ContentRootPath, "wwwroot", "files", StorageSubfolder);
        Directory.CreateDirectory(uploadDir);
        var storedName = $"{kindTag}-{Guid.NewGuid():N}{extension}";
        var storedPath = Path.Combine(uploadDir, storedName);
        try
        {
            await using var stream = new FileStream(storedPath, FileMode.CreateNew);
            await file.CopyToAsync(stream, ct);
        }
        catch
        {
            DeleteStoredFile(storedPath);
            throw;
        }
        return new StoredFile
        {
            Payload = new UploadedPayload(
                $"/files/{StorageSubfolder}/{storedName}",
                file.FileName,
                file.Length,
                string.IsNullOrWhiteSpace(file.ContentType) ? "application/octet-stream" : file.ContentType,
                storedPath),
        };
    }

    private string? ResolveManagedChecklistFile(string filePath)
    {
        string? subfolder = filePath switch
        {
            var path when path.StartsWith("/files/tenders/", StringComparison.Ordinal) => "tenders",
            var path when path.StartsWith("/files/capability/", StringComparison.Ordinal) => "capability",
            _ => null,
        };
        if (subfolder is null) return null;

        var fileName = Path.GetFileName(filePath);
        if (string.IsNullOrWhiteSpace(fileName)
            || !string.Equals(filePath, $"/files/{subfolder}/{fileName}", StringComparison.Ordinal))
        {
            return null;
        }

        var extension = Path.GetExtension(fileName);
        if (string.IsNullOrWhiteSpace(extension) || !BusinessFileRules.AllowedExtensions.Contains(extension)) return null;
        return Path.Combine(env.ContentRootPath, "wwwroot", "files", subfolder, fileName);
    }

    private static void DeleteStoredFile(string fullPath)
    {
        try
        {
            if (System.IO.File.Exists(fullPath)) System.IO.File.Delete(fullPath);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private static string GetContentType(string extension) => extension.ToLowerInvariant() switch
    {
        ".pdf" => "application/pdf",
        ".doc" => "application/msword",
        ".docx" => "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
        ".xls" => "application/vnd.ms-excel",
        ".xlsx" => "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
        ".png" => "image/png",
        ".jpg" or ".jpeg" => "image/jpeg",
        _ => "application/octet-stream",
    };

    private static async Task<string> ComputeSha256Async(string path, CancellationToken ct)
    {
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        var hash = await SHA256.HashDataAsync(stream, ct);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    private int? GetUserId()
    {
        var raw = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");
        return int.TryParse(raw, out var id) ? id : null;
    }
}
