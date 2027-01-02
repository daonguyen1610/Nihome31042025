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
using NihomeBackend.Services.GoogleDrive;
using NihomeBackend.Services.HardDelete;

namespace NihomeBackend.Controllers;

/// <summary>Central NICON project endpoints shared by operational modules.</summary>
[ApiController]
[Route("api/operational-projects")]
[Route("api/v1/operational-projects")]
[Authorize]
public class OperationalProjectsController(
    IOperationalProjectService service,
    IProjectDocumentService documents,
    IProjectAccessService projectAccess,
    ILegalActivationService legalActivation,
    IPermissionService permissions,
    IAuditLogger audit,
    IGoogleDriveSettingsStore driveSettings,
    SiteSettingsService siteSettings,
    IProjectDriveSyncProcessor driveSync,
    IProjectDriveAccessSync folderAccess,
    ILogger<OperationalProjectsController> logger) : ControllerBase
{
    [HttpGet("code-suggestion")]
    [RequirePermission("operations.projects", "view")]
    public async Task<ActionResult<OperationalProjectCodeSuggestionResponse>> SuggestCode(
        CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        if (!await permissions.HasAsync(userId.Value, "crm.opportunities.manage", ct))
        {
            return Forbid();
        }

        return Ok(new OperationalProjectCodeSuggestionResponse
        {
            Code = await service.SuggestCodeAsync(ct),
        });
    }

    [HttpGet("document-categories")]
    [RequirePermission("operations.projects", "view")]
    public async Task<ActionResult<IReadOnlyList<ProjectDocumentCategoryResponse>>> GetDocumentCategories(
        [FromQuery] int? projectId, CancellationToken ct)
    {
        ProjectDocumentCategory[] closed = [];
        if (projectId is { } id)
        {
            var scope = await ResolveScopeAsync(ct);
            if (scope is null) return Unauthorized();
            if (!await documents.CanOpenFinanceFoldersAsync(id, scope.Value.UserId, ct))
                closed = ProjectDocumentService.FinanceFolders;
        }
        var driveOptions = await driveSettings.GetRuntimeAsync(ct);
        var categories = Enum.GetValues<ProjectDocumentCategory>()
            .Where(category => category != ProjectDocumentCategory.Unclassified)
            .Select(category => new ProjectDocumentCategoryResponse
            {
                Value = category.ToString(),
                FolderPath = driveOptions.Folders.For(category),
                TranslationKey = $"operationalProjects.documents.category.{category}",
                // Listed all the same: files already there keep their folder name.
                CanUpload = !closed.Contains(category),
            })
            // Sorted by path, so pickers follow the folder tree even after a folder is renamed.
            .OrderBy(item => item.FolderPath, StringComparer.Ordinal)
            .ToList();
        return Ok(categories);
    }

    [HttpGet]
    [RequirePermission("operations.projects", "view")]
    public async Task<ActionResult<OperationalProjectListResponse>> List(
        [FromQuery] OperationalProjectListParams parameters,
        CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        var canSeeAll = await permissions.HasAsync(userId.Value, "operations.projects.view.all", ct);
        return Ok(await service.ListAsync(parameters, userId.Value, canSeeAll, ct));
    }

    [HttpGet("{id:int}")]
    [RequirePermission("operations.projects", "view")]
    public async Task<ActionResult<OperationalProjectResponse>> Get(int id, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        var canSeeAll = await permissions.HasAsync(userId.Value, "operations.projects.view.all", ct);
        var result = await service.GetAsync(id, userId.Value, canSeeAll, ct);
        if (result is null) return NotFound();
        CrmConcurrency.SetResponseEntityTag(Response, result.RowVersion);
        return Ok(result);
    }

    [HttpGet("safety-directory")]
    [RequirePermission("construction.hse", "view")]
    public async Task<IActionResult> ListSafetyProjects([FromQuery] OperationalProjectListParams parameters, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        var canSeeAll = await projectAccess.HasAdministrativeBypassAsync(userId.Value, ct);
        var result = await service.ListAsync(parameters, userId.Value, canSeeAll, ct);
        return Ok(new
        {
            result.Total,
            result.Page,
            result.PageSize,
            Items = result.Items.Select(project => new { project.Id, project.Code, project.Name, project.Status, project.UpdatedAt }),
        });
    }

    [HttpGet("{id:int}/timeline")]
    [RequirePermission("operations.projects", "view")]
    public async Task<ActionResult<IReadOnlyList<OperationalProjectTimelineItemResponse>>> GetTimeline(
        int id,
        CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        var canSeeAll = await permissions.HasAsync(userId.Value, "operations.projects.view.all", ct);
        var result = await service.GetTimelineAsync(id, userId.Value, canSeeAll, ct);
        return result is null ? NotFound() : Ok(result);
    }

    [HttpPost]
    [RequirePermission("operations.projects", "manage")]
    [Idempotency("operations.projects.create")]
    public async Task<ActionResult<OperationalProjectResponse>> Create(
        [FromBody] CreateOperationalProjectRequest request,
        CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        if (!await permissions.HasAsync(userId.Value, "crm.opportunities.manage", ct))
        {
            return Forbid();
        }
        var canSeeAll = await permissions.HasAsync(userId.Value, "operations.projects.view.all", ct);
        try
        {
            var result = await service.CreateAsync(request, userId.Value, canSeeAll, ct);
            audit.Log(new AuditEvent
            {
                Action = "operational-project.create",
                ResourceType = EntityTypes.OperationalProject,
                ResourceId = result.Id.ToString(),
                Message = $"Operational project #{result.Id} ({result.Code}) created.",
                NewValue = result,
            });
            CrmConcurrency.SetResponseEntityTag(Response, result.RowVersion);
            return CreatedAtAction(nameof(Get), new { id = result.Id }, result);
        }
        catch (OperationalProjectOperationException ex)
        {
            return BadRequest(ex.ToResponse());
        }
    }

    [HttpPut("{id:int}")]
    [RequirePermission("operations.projects", "manage")]
    [Idempotency("operations.projects.update")]
    public async Task<ActionResult<OperationalProjectResponse>> Update(
        int id,
        [FromBody] UpdateOperationalProjectRequest request,
        CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        var canSeeAll = await permissions.HasAsync(userId.Value, "operations.projects.view.all", ct);
        request.RowVersion = CrmConcurrency.ResolveRequestToken(Request, request.RowVersion);
        try
        {
            var result = await service.UpdateAsync(id, request, userId.Value, canSeeAll, ct);
            if (result is null) return NotFound();
            audit.Log(new AuditEvent
            {
                Action = "operational-project.update",
                ResourceType = EntityTypes.OperationalProject,
                ResourceId = id.ToString(),
                Message = $"Operational project #{id} updated.",
                NewValue = result,
            });
            CrmConcurrency.SetResponseEntityTag(Response, result.RowVersion);
            return Ok(result);
        }
        catch (OperationalProjectOperationException ex)
        {
            return BadRequest(ex.ToResponse());
        }
    }

    // Closing is gate 7, so the holder of its approve permission reopens, for a project of any department.
    [HttpPost("{id:int}/reopen")]
    [RequirePermission(ProjectClosureService.Module, "approve")]
    [Idempotency("operations.projects.reopen")]
    public async Task<ActionResult<OperationalProjectResponse>> Reopen(
        int id,
        [FromBody] ReopenOperationalProjectRequest request,
        CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        request.RowVersion = CrmConcurrency.ResolveRequestToken(Request, request.RowVersion);
        try
        {
            var result = await service.ReopenAsync(id, request, userId.Value, canSeeAll: true, ct);
            if (result is null) return NotFound();
            audit.Log(new AuditEvent
            {
                Action = "operational-project.reopen",
                ResourceType = EntityTypes.OperationalProject,
                ResourceId = id.ToString(),
                Message = $"Operational project #{id} reopened: {request.Reason.Trim()}",
                NewValue = result,
            });
            CrmConcurrency.SetResponseEntityTag(Response, result.RowVersion);
            return Ok(result);
        }
        catch (OperationalProjectOperationException ex)
        {
            return BadRequest(ex.ToResponse());
        }
    }

    [HttpPatch("{id:int}/code")]
    [RequirePermission("operations.projects", "rename")]
    [Idempotency("operations.projects.rename")]
    public async Task<ActionResult<OperationalProjectResponse>> RenameCode(
        int id,
        [FromBody] RenameOperationalProjectRequest request,
        CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        var canSeeAll = await permissions.HasAsync(userId.Value, "operations.projects.view.all", ct);
        request.RowVersion = CrmConcurrency.ResolveRequestToken(Request, request.RowVersion);
        try
        {
            var result = await service.RenameCodeAsync(id, request, userId.Value, canSeeAll, ct);
            if (result is null) return NotFound();
            audit.Log(new AuditEvent
            {
                Action = "operational-project.code-change",
                ResourceType = EntityTypes.OperationalProject,
                ResourceId = id.ToString(),
                Message = $"Operational project #{id} code changed to {result.Code}: {request.Reason.Trim()}",
                NewValue = result.LatestCodeChange,
            });
            CrmConcurrency.SetResponseEntityTag(Response, result.RowVersion);
            return Ok(result);
        }
        catch (OperationalProjectOperationException ex)
        {
            return BadRequest(ex.ToResponse());
        }
    }

    [HttpPost("{id:int}/code/drive-retry")]
    [RequirePermission("operations.projects", "rename")]
    [Idempotency("operations.projects.rename-drive-retry")]
    public async Task<ActionResult<OperationalProjectResponse>> RetryDriveRename(
        int id,
        CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        var canSeeAll = await permissions.HasAsync(userId.Value, "operations.projects.view.all", ct);
        try
        {
            var result = await service.RetryDriveRenameAsync(id, userId.Value, canSeeAll, ct);
            if (result is null) return NotFound();
            audit.Log(new AuditEvent
            {
                Action = "operational-project.drive-rename-retry",
                ResourceType = EntityTypes.OperationalProject,
                ResourceId = id.ToString(),
                Message = $"Google Drive folder rename retry requested for operational project #{id}.",
                NewValue = result.LatestCodeChange,
            });
            CrmConcurrency.SetResponseEntityTag(Response, result.RowVersion);
            return Ok(result);
        }
        catch (OperationalProjectOperationException ex)
        {
            return BadRequest(ex.ToResponse());
        }
    }

    [HttpPost("{id:int}/drive-folders")]
    [RequirePermission("operations.projects", "manage")]
    public async Task<ActionResult<OperationalProjectResponse>> EnsureDriveFolders(int id, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        var canSeeAll = await permissions.HasAsync(userId.Value, "operations.projects.view.all", ct);
        try
        {
            var result = await service.EnsureDriveFoldersAsync(id, userId.Value, canSeeAll, ct);
            if (result is null) return NotFound();
            audit.Log(new AuditEvent
            {
                Action = "operational-project.drive-folders",
                ResourceType = EntityTypes.OperationalProject,
                ResourceId = id.ToString(),
                Message = $"Google Drive folder tree ensured for operational project #{id}.",
            });
            return Ok(result);
        }
        catch (ProjectDriveNotConnectedException exception)
        {
            return BadRequest(new { code = "DRIVE_NOT_CONNECTED", message = exception.Message });
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // Only the type is logged: Drive errors can echo request details.
            logger.LogWarning("Drive folder tree for project {ProjectId} failed ({ExceptionType})", id, exception.GetType().Name);
            return GoogleDriveAuthenticationErrors.IsInvalidGrant(exception)
                ? BadRequest(new { code = "DRIVE_RECONNECT_REQUIRED", message = "Kết nối Google Drive đã hết hạn hoặc bị thu hồi. Kết nối lại tài khoản." })
                : StatusCode(StatusCodes.Status503ServiceUnavailable, new
                {
                    code = "DRIVE_TEST_FAILED",
                    message = "Không đọc được cấu hình hoặc không kết nối được Google Drive. Kiểm tra quyền truy cập thư mục gốc và kết nối tài khoản.",
                });
        }
    }

    [HttpDelete("{id:int}")]
    [RequirePermission("operations.projects", "delete")]
    public async Task<IActionResult> Delete(
        int id,
        [FromBody] ConfirmDeletionRequest request,
        CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        request.RowVersion = CrmConcurrency.ResolveRequestToken(Request, request.RowVersion);
        try
        {
            var result = await service.DeleteAsync(
                id,
                request,
                userId.Value,
                ct);
            if (result is null) return NotFound();
            return result.IsComplete ? NoContent() : AcceptedOperation(result);
        }
        catch (OperationalProjectOperationException ex)
        {
            return BadRequest(ex.ToResponse());
        }
        catch (DeletionPlanChangedException ex)
        {
            return Conflict(new { message = ex.Message });
        }
        catch (HardDeleteOperationConflictException ex)
        {
            return Conflict(new { message = ex.Message });
        }
        catch (HardDeleteAuthorizationException ex)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new { code = "DESIGN_RECORDS_DELETE_PERMISSION_REQUIRED", message = ex.Message });
        }
    }

    [HttpGet("{id:int}/deletion-impact")]
    [RequirePermission("operations.projects", "delete")]
    public async Task<ActionResult<DeletionImpactResponse>> GetDeletionImpact(
        int id,
        CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        var impact = await service.GetDeletionImpactAsync(id, userId.Value, ct);
        return impact is null ? NotFound() : Ok(impact);
    }

    [HttpGet("{id:int}/documents")]
    public async Task<ActionResult<IReadOnlyList<ProjectDocumentResponse>>> ListDocuments(int id, CancellationToken ct, [FromQuery] int? designProjectId = null)
    {
        var scope = await ResolveScopeAsync(ct);
        if (scope is null) return Unauthorized();
        if (!await permissions.HasAsync(scope.Value.UserId, "operations.projects.view", ct) &&
            !(designProjectId.HasValue && await permissions.HasAsync(scope.Value.UserId, "design.projects.view", ct)))
            return Forbid();
        var result = designProjectId.HasValue
            ? await documents.ListForDesignAsync(id, designProjectId.Value, scope.Value.UserId, scope.Value.CanSeeAll, ct)
            : await documents.ListAsync(id, scope.Value.UserId, scope.Value.CanSeeAll, ct);
        return result is null ? NotFound() : Ok(result);
    }

    [HttpPost("{id:int}/documents")]
    [Consumes("multipart/form-data")]
    // Either operations management or scoped Design management is checked below.
    [Idempotency(
        "operations.projects.documents.upload",
        typeof(OperationalProjectIdempotencyGuard))]
    [RequestSizeLimit(ProjectDocumentStorageService.MultipartBodyLengthLimit)]
    [RequestFormLimits(MultipartBodyLengthLimit = ProjectDocumentStorageService.MultipartBodyLengthLimit)]
    public async Task<ActionResult<ProjectDocumentResponse>> UploadDocument(
        int id, [FromForm] ProjectDocumentUploadRequest request, CancellationToken ct)
    {
        var scope = await ResolveScopeAsync(ct);
        if (scope is null) return Unauthorized();
        // Project-wide rights do not reopen a closed design dossier.
        if (await projectAccess.IsClosedDesignSourceAsync(request.SourceEntityType, request.SourceRecordId, ct))
            return ClosedDossier();
        // Size follows Settings; project documents keep their own type rule (blocked executables).
        if (request.File is { } file &&
            BusinessFileRules.SizeProblem(file, await siteSettings.GetUploadLimitMbAsync(UploadLimitKind.ProjectDocuments, ct)) is { } problem)
            return BadRequest(new { message = problem });
        var operationsManager = await permissions.HasAsync(scope.Value.UserId, "operations.projects.manage", ct);
        var designManager = request.SourceModule == ProjectDocumentSourceModule.Design &&
            await projectAccess.CanManageDesignDocumentSourceAsync(scope.Value.UserId, id,
                request.SourceEntityType, request.SourceRecordId, ct);
        if (!operationsManager && !designManager) return Forbid();
        if (await service.GetAsync(id, scope.Value.UserId, scope.Value.CanSeeAll || designManager, ct) is null) return NotFound();
        // Only the direct upload is refused: source records keep filing into these folders (FR-010).
        if (ProjectDocumentService.FinanceFolders.Contains(request.Category) &&
            !await documents.CanOpenFinanceFoldersAsync(id, scope.Value.UserId, ct))
            return BadRequest(new
            {
                code = ProjectDocumentService.FinanceFolderCode,
                message = ProjectDocumentService.FinanceFolderMessage,
            });
        if (!IdempotencyService.IsValidKey(Request.Headers["Idempotency-Key"].FirstOrDefault()))
        {
            return BadRequest(new
            {
                message = "Idempotency-Key là bắt buộc cho tải tệp dự án và không được dài quá 120 ký tự; ví dụ: 550e8400-e29b-41d4-a716-446655440000.",
            });
        }
        try
        {
            var result = await documents.UploadAsync(id, request, scope.Value.UserId,
                scope.Value.CanSeeAll || designManager, ct);
            if (result is null) return NotFound();
            AuditDocument("project-document.upload", id, result.Id, "uploaded", result);
            return CreatedAtAction(nameof(GetDocumentContent), new { id, documentId = result.Id }, result);
        }
        catch (ProjectDocumentValidationException exception)
        {
            return BadRequest(new { message = exception.Message });
        }
    }

    [HttpGet("{id:int}/documents/{documentId:long}/content")]
    [RequirePermission("operations.projects", "view")]
    public async Task<IActionResult> GetDocumentContent(int id, long documentId, CancellationToken ct)
    {
        var scope = await ResolveScopeAsync(ct);
        if (scope is null) return Unauthorized();
        try
        {
            var content = await documents.DownloadAsync(id, documentId, scope.Value.UserId, scope.Value.CanSeeAll, ct);
            if (content is null) return NotFound();
            Response.ContentType = content.ContentType;
            Response.Headers.ContentDisposition = new System.Net.Http.Headers.ContentDispositionHeaderValue("attachment")
            {
                FileNameStar = content.OriginalFileName,
            }.ToString();
            await content.WriteToAsync(Response.Body, ct);
            ct.ThrowIfCancellationRequested();
            AuditDocument("project-document.download", id, documentId, "downloaded");
            return new EmptyResult();
        }
        catch (ProjectDocumentFileMissingException exception)
        {
            return FileMissing(exception);
        }
        // Gone since the last check: record that now instead of waiting for the next one.
        catch (Google.GoogleApiException exception) when (
            exception.HttpStatusCode == System.Net.HttpStatusCode.NotFound && !Response.HasStarted)
        {
            await driveSync.VerifyDocumentAsync(documentId, ct);
            Response.Headers.Remove("Content-Disposition");
            return FileMissing(new ProjectDocumentFileMissingException());
        }
    }

    private ConflictObjectResult FileMissing(ProjectDocumentFileMissingException exception) =>
        Conflict(new { code = "DRIVE_FILE_MISSING", message = exception.Message });

    [HttpPost("{id:int}/documents/{documentId:long}/verify")]
    public async Task<ActionResult<ProjectDocumentResponse>> VerifyDocument(int id, long documentId, CancellationToken ct)
    {
        var scope = await ResolveScopeAsync(ct);
        if (scope is null) return Unauthorized();
        var designManager = await projectAccess.CanManageDesignDocumentAsync(scope.Value.UserId, id, documentId, ct);
        if (!designManager && !await permissions.HasAsync(scope.Value.UserId, "operations.projects.manage", ct)) return Forbid();
        var canSeeAll = scope.Value.CanSeeAll || designManager;
        var listed = (await documents.ListAsync(id, scope.Value.UserId, canSeeAll, ct))?
            .SingleOrDefault(item => item.Id == documentId);
        if (listed is null) return NotFound();
        if (listed.SyncStatus is not (nameof(ProjectDocumentSyncStatus.Synced) or
            nameof(ProjectDocumentSyncStatus.Missing) or nameof(ProjectDocumentSyncStatus.Damaged)))
            return Conflict(new { message = "Tệp đang chờ đồng bộ nên chưa kiểm tra được trên Google Drive." });
        if (!await driveSync.VerifyDocumentAsync(documentId, ct))
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new
            {
                code = "DRIVE_CHECK_UNAVAILABLE",
                message = "Chưa kiểm tra được tệp trên Google Drive. Kiểm tra kết nối trong Cài đặt → Google Drive rồi thử lại.",
            });
        AuditDocument("project-document.verify", id, documentId, "checked on Google Drive");
        return Ok((await documents.ListAsync(id, scope.Value.UserId, canSeeAll, ct))!.Single(item => item.Id == documentId));
    }

    [HttpDelete("{id:int}/documents/{documentId:long}")]
    public async Task<IActionResult> DeleteDocument(int id, long documentId, CancellationToken ct)
    {
        var scope = await ResolveScopeAsync(ct);
        if (scope is null) return Unauthorized();
        var designManager = await projectAccess.CanManageDesignDocumentAsync(scope.Value.UserId, id, documentId, ct);
        if (!designManager && !await permissions.HasAsync(scope.Value.UserId, "operations.projects.manage", ct)) return Forbid();
        if (await projectAccess.IsClosedDesignDocumentAsync(documentId, ct)) return ClosedDossier();
        try
        {
            if (!await documents.DeleteAsync(id, documentId, scope.Value.UserId, scope.Value.CanSeeAll || designManager, ct)) return NotFound();
            AuditDocument("project-document.delete_requested", id, documentId, "queued for deletion");
            return NoContent();
        }
        catch (ProjectDocumentValidationException exception)
        {
            return BadRequest(new { code = exception.Code, message = exception.Message });
        }
        catch (ProjectDocumentConflictException exception)
        {
            return Conflict(new { message = exception.Message });
        }
    }

    [HttpPost("{id:int}/documents/{documentId:long}/retry")]
    public async Task<ActionResult<ProjectDocumentResponse>> RetryDocument(int id, long documentId, CancellationToken ct)
    {
        var scope = await ResolveScopeAsync(ct);
        if (scope is null) return Unauthorized();
        var designManager = await projectAccess.CanManageDesignDocumentAsync(scope.Value.UserId, id, documentId, ct);
        if (!designManager && !await permissions.HasAsync(scope.Value.UserId, "operations.projects.manage", ct)) return Forbid();
        return await MutateDocumentAsync("project-document.retry", id, documentId,
            () => documents.RetryAsync(id, documentId, scope.Value.UserId, scope.Value.CanSeeAll || designManager, ct));
    }

    [HttpPost("{id:int}/documents/{documentId:long}/classify")]
    public async Task<ActionResult<ProjectDocumentResponse>> ClassifyDocument(
        int id, long documentId, [FromBody] ClassifyProjectDocumentRequest request, CancellationToken ct)
    {
        var scope = await ResolveScopeAsync(ct);
        if (scope is null) return Unauthorized();
        var designManager = await projectAccess.CanManageDesignDocumentAsync(scope.Value.UserId, id, documentId, ct);
        if (!designManager && !await permissions.HasAsync(scope.Value.UserId, "operations.projects.manage", ct)) return Forbid();
        if (await projectAccess.IsClosedDesignDocumentAsync(documentId, ct)) return ClosedDossier();
        return await MutateDocumentAsync("project-document.classify", id, documentId,
            () => documents.ClassifyAsync(id, documentId, request, scope.Value.UserId, scope.Value.CanSeeAll || designManager,
                folderAccess.ClearForUploadAsync, ct));
    }

    [HttpPost("{id:int}/documents/{documentId:long}/resolve-conflict")]
    public async Task<ActionResult<ProjectDocumentResponse>> ResolveDocumentConflict(
        int id, long documentId, [FromBody] ResolveProjectDocumentConflictRequest request, CancellationToken ct)
    {
        var scope = await ResolveScopeAsync(ct);
        if (scope is null) return Unauthorized();
        var designManager = await projectAccess.CanManageDesignDocumentAsync(scope.Value.UserId, id, documentId, ct);
        if (!designManager && !await permissions.HasAsync(scope.Value.UserId, "operations.projects.manage", ct)) return Forbid();
        if (await projectAccess.IsClosedDesignDocumentAsync(documentId, ct)) return ClosedDossier();
        return await MutateDocumentAsync("project-document.resolve_conflict", id, documentId,
            () => documents.ResolveConflictAsync(id, documentId, request, scope.Value.UserId, scope.Value.CanSeeAll || designManager, ct));
    }

    private BadRequestObjectResult ClosedDossier() =>
        BadRequest(new { message = "Hồ sơ thiết kế đã đóng, chỉ xem được." });

    private async Task<ActionResult<ProjectDocumentResponse>> MutateDocumentAsync(
        string action, int projectId, long documentId, Func<Task<ProjectDocumentResponse?>> mutation)
    {
        try
        {
            var result = await mutation();
            if (result is null) return NotFound();
            AuditDocument(action, projectId, documentId, "updated", result);
            return Ok(result);
        }
        catch (ProjectDocumentValidationException exception)
        {
            return BadRequest(new { code = exception.Code, message = exception.Message });
        }
        catch (ProjectDocumentConflictException exception)
        {
            return Conflict(new { message = exception.Message });
        }
        catch (ProjectDriveFolderMissingException exception)
        {
            return Conflict(new { code = "DRIVE_FOLDER_MISSING", message = exception.Message });
        }
        catch (ProjectDriveFolderMisplacedException exception)
        {
            return Conflict(new { code = "DRIVE_FOLDER_MISPLACED", message = exception.Message });
        }
    }

    private void AuditDocument(string action, int projectId, long documentId, string verb, object? value = null) =>
        audit.Log(new AuditEvent
        {
            Action = action,
            ResourceType = EntityTypes.ProjectDocument,
            ResourceId = documentId.ToString(),
            Message = $"Project document #{documentId} for operational project #{projectId} {verb}.",
            NewValue = value,
        });

    private async Task<(int UserId, bool CanSeeAll)?> ResolveScopeAsync(CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return null;
        return (userId.Value, await permissions.HasAsync(userId.Value, "operations.projects.view.all", ct));
    }

    [HttpGet("{id:int}/legal-setup")]
    [RequirePermission("permit.checklists", "manage")]
    public async Task<ActionResult<LegalActivationPreviewResponse>> LegalSetupPreview(
        int id, [FromQuery] string lang = "vi", CancellationToken ct = default)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        if (!await projectAccess.CanViewOperationalProjectAsync(userId.Value, id, ct)) return NotFound();
        try
        {
            var preview = await legalActivation.PreviewProjectAsync(id, userId.Value, lang, ct);
            return preview is null ? NotFound() : Ok(preview);
        }
        catch (LegalActivationException ex)
        {
            if (ex.Code == "LEGAL_ACTIVATION_FORBIDDEN") return Forbid();
            return BadRequest(new { code = ex.Code, message = ex.Message });
        }
    }

    [HttpPost("{id:int}/legal-setup")]
    [RequirePermission("permit.checklists", "manage")]
    [Idempotency("operations.projects.legal-setup")]
    public async Task<ActionResult<LegalActivationResultResponse>> SetupLegal(
        int id, [FromBody] SetupProjectLegalRequest request, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        if (!await projectAccess.CanViewOperationalProjectAsync(userId.Value, id, ct)) return NotFound();
        try
        {
            var result = await legalActivation.SetupProjectAsync(id, request, userId.Value, ct);
            return result is null ? NotFound() : Ok(result);
        }
        catch (LegalActivationException ex)
        {
            if (ex.Code == "LEGAL_ACTIVATION_FORBIDDEN") return Forbid();
            return BadRequest(new { code = ex.Code, message = ex.Message });
        }
    }

    private int? GetUserId()
    {
        var value = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");
        return int.TryParse(value, out var id) ? id : null;
    }

    private IActionResult AcceptedOperation(HardDeleteOperationResult result)
    {
        Response.Headers.Location = Url.Action(
            nameof(HardDeleteOperationsController.GetStatus),
            "HardDeleteOperations",
            new { operationId = result.OperationId })!;
        return StatusCode(StatusCodes.Status202Accepted, result);
    }
}
