using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using NihomeBackend.Authorization;
using NihomeBackend.Constants;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Services;
using NihomeBackend.Services.Audit;

namespace NihomeBackend.Controllers;

[ApiController]
[Route("api/work-packages")]
[Route("api/v1/work-packages")]
[Authorize]
public sealed class DepartmentWorkPackagesController(
    IDepartmentWorkPackageService service,
    WorkTaskAttachmentService attachments,
    IPermissionService permissions,
    IAuditLogger audit,
    SiteSettingsService settings,
    IApprovalDelegationService delegations,
    IProjectScheduleService schedules) : ControllerBase
{
    [HttpGet]
    [RequirePermission("work.packages", "view")]
    public async Task<ActionResult<DepartmentWorkPackageListResponse>> List(
        [FromQuery] DepartmentWorkPackageQuery query,
        CancellationToken ct)
    {
        var scope = await ScopeAsync(ct);
        return scope is null
            ? Unauthorized()
            : Ok(await service.ListAsync(query, scope.Value.UserId, scope.Value.CanViewAll, ct));
    }

    [HttpGet("departments")]
    [RequirePermission("work.packages", "view")]
    public async Task<ActionResult<List<DepartmentOptionResponse>>> Departments(CancellationToken ct)
        => Ok(await service.DepartmentsAsync(ct));

    [HttpGet("options")]
    [RequirePermission("work.packages", "view")]
    public async Task<ActionResult<DepartmentWorkPackageOptionsResponse>> Options(CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        var canManage = await permissions.HasAsync(userId.Value, "work.packages.manage", ct);
        var canAssign = await permissions.HasAsync(userId.Value, "work.packages.assign", ct);
        return canManage || canAssign
            ? Ok(await service.OptionsAsync(userId.Value, ct))
            : Forbid();
    }

    [HttpGet("{id:int}")]
    [RequirePermission("work.packages", "view")]
    public async Task<ActionResult<DepartmentWorkPackageResponse>> Get(int id, CancellationToken ct)
    {
        var scope = await ScopeAsync(ct);
        if (scope is null) return Unauthorized();
        var result = await service.GetAsync(id, scope.Value.UserId, scope.Value.CanViewAll, ct);
        if (result is null) return NotFound();
        if (result.OperationalProjectId is { } projectId)
            result.CanReadProject = await schedules.CanReadAsync(projectId, scope.Value.UserId, ct);
        SetEtag(result.RowVersion);
        return Ok(result);
    }

    [HttpGet("{id:int}/history")]
    [RequirePermission("work.packages", "view")]
    public async Task<ActionResult<IReadOnlyList<DepartmentWorkPackageHistoryResponse>>> History(int id, CancellationToken ct)
    {
        var scope = await ScopeAsync(ct);
        if (scope is null) return Unauthorized();
        var result = await service.HistoryAsync(id, scope.Value.UserId, scope.Value.CanViewAll, ct);
        return result is null ? NotFound() : Ok(result);
    }

    [HttpPost]
    [RequirePermission("work.packages", "manage")]
    [Idempotency("work.packages.create", requireKey: true)]
    [ReplayGuard(typeof(WorkPackageReplayGuard), Operation = "Create")]
    public async Task<ActionResult<DepartmentWorkPackageResponse>> Create(
        [FromBody] CreateDepartmentWorkPackageRequest request,
        CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        if (string.Equals(request.Kind, nameof(WorkPackageKind.Internal), StringComparison.OrdinalIgnoreCase) &&
            !await permissions.HasAsync(userId.Value, "work.packages.assign", ct))
            return Forbid();
        return await ExecuteAsync<DepartmentWorkPackageResponse>("work-package.create", null, async () =>
        {
            var result = await service.CreateAsync(request, userId.Value, ct);
            return CreatedAtAction(nameof(Get), new { id = result.Id }, result);
        });
    }

    [HttpPut("{id:int}")]
    [RequirePermission("work.packages", "manage")]
    [Idempotency("work.packages.update", requireKey: true)]
    [ReplayGuard(typeof(WorkPackageReplayGuard))]
    public async Task<ActionResult<DepartmentWorkPackageResponse>> Update(
        int id,
        [FromBody] UpdateDepartmentWorkPackageRequest request,
        CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion);
        return await ExecuteAsync<DepartmentWorkPackageResponse>("work-package.update", id, async () =>
        {
            var result = await service.UpdateAsync(id, request, userId.Value, ct);
            return result is null ? NotFound() : Ok(result);
        });
    }

    [HttpGet("{id:int}/deletion-impact")]
    [RequirePermission("work.packages", "manage")]
    public async Task<ActionResult<DeletionImpactResponse>> DeletionImpact(int id, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        return await ExecuteAsync<DeletionImpactResponse>("work-package.deletion-preview", id, async () =>
        {
            var result = await service.GetDeletionImpactAsync(id, userId.Value, ct);
            return result is null ? NotFound() : Ok(result);
        });
    }

    [HttpDelete("{id:int}")]
    [RequirePermission("work.packages", "manage")]
    [Idempotency("work.packages.delete", requireKey: true)]
    [ReplayGuard(typeof(WorkPackageReplayGuard))]
    public async Task<IActionResult> Delete(int id, [FromBody] ConfirmDeletionRequest request, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion);
        try
        {
            if (!await service.DeleteAsync(id, request, userId.Value, ct)) return NotFound();
            audit.Log(new AuditEvent
            {
                Action = "work-package.delete",
                ResourceType = EntityTypes.DepartmentWorkPackage,
                ResourceId = id.ToString(),
                Message = $"Work package #{id} permanently deleted."
            });
            return NoContent();
        }
        catch (DepartmentWorkPackageScopeException) { return NotFound(); }
        catch (DepartmentWorkPackageOperationException exception) { return BadRequest(new { message = exception.Message }); }
        catch (DeletionPlanChangedException exception) { return Conflict(new { message = exception.Message }); }
    }

    [HttpGet("{id:int}/tasks/{taskId:int}/deletion-impact")]
    [RequirePermission("work.packages", "purge")]
    public async Task<ActionResult<DeletionImpactResponse>> TaskDeletionImpact(int id, int taskId, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        return await ExecuteAsync<DeletionImpactResponse>("work-task.deletion-preview", taskId, async () =>
        {
            var result = await service.GetTaskDeletionImpactAsync(id, taskId, userId.Value, ct);
            return result is null ? NotFound() : Ok(result);
        });
    }

    [HttpDelete("{id:int}/tasks/{taskId:int}")]
    [RequirePermission("work.packages", "archive")]
    [Idempotency("work.packages.tasks.disable", requireKey: true)]
    [ReplayGuard(typeof(WorkTaskReplayGuard), Operation = "Remove")]
    public async Task<IActionResult> DisableTask(
        int id, int taskId, [FromBody] RestoreDepartmentWorkTaskRequest request, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion);
        try
        {
            if (!await service.DisableTaskAsync(id, taskId, request.RowVersion, userId.Value, ct)) return NotFound();
            audit.Log(new AuditEvent
            {
                Action = "work-task.disable",
                ResourceType = EntityTypes.DepartmentWorkTask,
                ResourceId = taskId.ToString(),
                Message = $"Work task #{taskId} and its subtasks disabled."
            });
            return NoContent();
        }
        catch (DepartmentWorkPackageScopeException) { return NotFound(); }
        catch (DepartmentWorkPackageOperationException exception) { return BadRequest(new { message = exception.Message, code = exception.Code }); }
        catch (DeletionPlanChangedException exception) { return Conflict(new { message = exception.Message }); }
    }

    [HttpPost("{id:int}/tasks/{taskId:int}/restore")]
    [RequirePermission("work.packages", "restore")]
    [Idempotency("work.packages.tasks.restore", requireKey: true)]
    [ReplayGuard(typeof(WorkTaskReplayGuard), Operation = "Remove")]
    public async Task<IActionResult> RestoreTask(
        int id, int taskId, [FromBody] RestoreDepartmentWorkTaskRequest request, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion);
        try
        {
            if (!await service.RestoreTaskAsync(id, taskId, request.RowVersion, userId.Value, ct)) return NotFound();
            return NoContent();
        }
        catch (DepartmentWorkPackageScopeException) { return NotFound(); }
        catch (DepartmentWorkPackageOperationException exception) { return BadRequest(new { message = exception.Message, code = exception.Code }); }
    }

    [HttpDelete("{id:int}/tasks/{taskId:int}/permanent")]
    [RequirePermission("work.packages", "purge")]
    [Idempotency("work.packages.tasks.permanent-delete", requireKey: true)]
    [ReplayGuard(typeof(WorkTaskReplayGuard), Operation = "Remove")]
    public async Task<IActionResult> PermanentlyDeleteTask(
        int id, int taskId, [FromBody] ConfirmDeletionRequest request, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion);
        try
        {
            if (!await service.PermanentlyDeleteTaskAsync(id, taskId, request, userId.Value, ct)) return NotFound();
            audit.Log(new AuditEvent
            {
                Action = "work-task.permanent-delete",
                ResourceType = EntityTypes.DepartmentWorkTask,
                ResourceId = taskId.ToString(),
                Message = $"Disabled work task #{taskId} and its subtasks permanently deleted."
            });
            return NoContent();
        }
        catch (DepartmentWorkPackageScopeException) { return NotFound(); }
        catch (DepartmentWorkPackageOperationException exception) { return BadRequest(new { message = exception.Message, code = exception.Code }); }
        catch (DeletionPlanChangedException exception) { return Conflict(new { message = exception.Message }); }
    }

    [HttpPost("{id:int}/tasks")]
    [RequirePermission("work.packages", "assign")]
    [Idempotency("work.packages.tasks.create", requireKey: true)]
    [ReplayGuard(typeof(WorkPackageReplayGuard), Operation = "Assign")]
    public async Task<ActionResult<DepartmentWorkTaskResponse>> AddTask(
        int id,
        [FromBody] UpsertDepartmentWorkTaskRequest request,
        CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        return await ExecuteAsync<DepartmentWorkTaskResponse>("work-task.create", id, async () =>
        {
            var result = await service.AddTaskAsync(id, request, userId.Value, ct);
            return StatusCode(StatusCodes.Status201Created, result);
        });
    }

    [HttpPut("{id:int}/tasks/{taskId:int}")]
    [RequirePermission("work.packages", "assign")]
    [Idempotency("work.packages.tasks.update", requireKey: true)]
    [ReplayGuard(typeof(WorkPackageReplayGuard), Operation = "Assign")]
    public async Task<ActionResult<DepartmentWorkTaskResponse>> UpdateTask(
        int id,
        int taskId,
        [FromBody] UpsertDepartmentWorkTaskRequest request,
        CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion);
        return await ExecuteAsync<DepartmentWorkTaskResponse>("work-task.update", id, async () =>
        {
            var result = await service.UpdateTaskAsync(id, taskId, request, userId.Value, ct);
            return result is null ? NotFound() : Ok(result);
        });
    }

    [HttpGet("{id:int}/tasks/{taskId:int}/priority-history")]
    [RequirePermission("work.packages", "view")]
    public async Task<ActionResult<IReadOnlyList<TaskPriorityChangeResponse>>> GetTaskPriorityHistory(
        int id, int taskId, CancellationToken ct)
    {
        var scope = await ScopeAsync(ct);
        if (scope is null) return Unauthorized();
        var changes = await service.GetTaskPriorityHistoryAsync(id, taskId, scope.Value.UserId, scope.Value.CanViewAll, ct);
        return changes is null ? NotFound() : Ok(changes);
    }

    [HttpGet("{id:int}/tasks/{taskId:int}/schedule-overruns")]
    [RequirePermission("work.packages", "view")]
    public async Task<ActionResult<IReadOnlyList<ScheduleOverrunResponse>>> GetTaskScheduleOverruns(
        int id, int taskId, CancellationToken ct)
    {
        var scope = await ScopeAsync(ct);
        if (scope is null) return Unauthorized();
        var rows = await service.GetTaskScheduleOverrunsAsync(id, taskId, scope.Value.UserId, scope.Value.CanViewAll, ct);
        return rows is null ? NotFound() : Ok(rows);
    }

    [HttpPut("{id:int}/tasks/{taskId:int}/priority")]
    [RequirePermission("work.packages", "view")]
    [Idempotency("work.packages.tasks.priority", requireKey: true)]
    [ReplayGuard(typeof(WorkTaskReplayGuard), Operation = "Priority")]
    public async Task<ActionResult<DepartmentWorkTaskResponse>> SetTaskPriority(
        int id,
        int taskId,
        [FromBody] SetTaskPriorityRequest request,
        CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion);
        return await ExecuteAsync<DepartmentWorkTaskResponse>("work-task.priority", id, async () =>
        {
            var result = await service.SetTaskPriorityAsync(id, taskId, request, userId.Value, ct);
            return result is null ? NotFound() : Ok(result);
        });
    }

    [HttpGet("{id:int}/tasks/{taskId:int}/attachments")]
    [RequirePermission("work.packages", "view")]
    public async Task<ActionResult<IReadOnlyList<DepartmentWorkTaskAttachmentResponse>>> ListTaskAttachments(
        int id, int taskId, CancellationToken ct)
    {
        var scope = await ScopeAsync(ct);
        if (scope is null) return Unauthorized();
        var result = await attachments.ListAsync(id, taskId, scope.Value.UserId, scope.Value.CanViewAll, ct);
        return result is null ? NotFound() : Ok(result);
    }

    [HttpPost("{id:int}/tasks/{taskId:int}/attachments")]
    [Consumes("multipart/form-data")]
    [RequirePermission("work.packages", "view")]
    [RequirePermission("work.packages", "progress")]
    [Idempotency("work.packages.tasks.attachments.upload",
        typeof(WorkTaskAttachmentIdempotencyGuard), requireKey: true)]
    [RequestSizeLimit(ProjectDocumentStorageService.MultipartBodyLengthLimit)]
    [RequestFormLimits(MultipartBodyLengthLimit = ProjectDocumentStorageService.MaxFileSize)]
    public async Task<ActionResult<DepartmentWorkTaskAttachmentResponse>> UploadTaskAttachment(
        int id, int taskId, IFormFile? file, CancellationToken ct)
    {
        var scope = await ScopeAsync(ct);
        if (scope is null) return Unauthorized();
        // The per-file limit is an administrator setting, not a fixed size.
        if (file is not null && file.Length > 0 &&
            BusinessFileRules.Problem(file, await settings.GetUploadLimitMbAsync(UploadLimitKind.WorkTasks, ct)) is { } problem)
            return BadRequest(new { message = problem });
        try
        {
            var result = await attachments.UploadAsync(id, taskId, file,
                scope.Value.UserId, scope.Value.CanViewAll, ct);
            if (result is not null)
                audit.Log(new AuditEvent
                {
                    Action = "work-task.attachment.upload",
                    ResourceType = nameof(DepartmentWorkTaskAttachment),
                    ResourceId = result.Id.ToString(),
                    Message = $"Attachment uploaded for work task #{taskId}.",
                    NewValue = result,
                });
            return result is null ? NotFound() : StatusCode(StatusCodes.Status201Created, result);
        }
        catch (DepartmentWorkPackageScopeException) { return NotFound(); }
        catch (DepartmentWorkPackageOperationException exception) { return BadRequest(new { message = exception.Message }); }
        catch (BusinessDocumentStorageException exception) { return BadRequest(new { message = exception.Message }); }
    }

    [HttpGet("{id:int}/tasks/{taskId:int}/attachments/{attachmentId:long}/content")]
    [RequirePermission("work.packages", "view")]
    public async Task<IActionResult> DownloadTaskAttachment(
        int id, int taskId, long attachmentId, CancellationToken ct)
    {
        var scope = await ScopeAsync(ct);
        if (scope is null) return Unauthorized();
        var content = await attachments.DownloadAsync(id, taskId, attachmentId,
            scope.Value.UserId, scope.Value.CanViewAll, ct);
        return content is null ? NotFound() : PhysicalFile(content.FullPath,
            content.ContentType, content.OriginalFileName, enableRangeProcessing: true);
    }

    [HttpDelete("{id:int}/tasks/{taskId:int}/attachments/{attachmentId:long}")]
    [RequirePermission("work.packages", "view")]
    [RequirePermission("work.packages", "progress")]
    public async Task<IActionResult> DeleteTaskAttachment(
        int id, int taskId, long attachmentId, CancellationToken ct)
    {
        var scope = await ScopeAsync(ct);
        if (scope is null) return Unauthorized();
        try
        {
            if (!await attachments.DeleteAsync(id, taskId, attachmentId,
                scope.Value.UserId, scope.Value.CanViewAll, ct)) return NotFound();
            audit.Log(new AuditEvent
            {
                Action = "work-task.attachment.delete",
                ResourceType = nameof(DepartmentWorkTaskAttachment),
                ResourceId = attachmentId.ToString(),
                Message = $"Attachment deleted for work task #{taskId}.",
            });
            return NoContent();
        }
        catch (DepartmentWorkPackageScopeException) { return NotFound(); }
        catch (DepartmentWorkPackageOperationException exception) { return Conflict(new { message = exception.Message }); }
    }

    [HttpPut("{id:int}/tasks/{taskId:int}/progress")]
    [RequirePermission("work.packages", "progress")]
    [Idempotency("work.packages.tasks.progress", requireKey: true)]
    [ReplayGuard(typeof(WorkTaskReplayGuard))]
    public async Task<ActionResult<DepartmentWorkTaskResponse>> Progress(
        int id,
        int taskId,
        [FromBody] UpdateDepartmentWorkTaskProgressRequest request,
        CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion);
        return await ExecuteAsync<DepartmentWorkTaskResponse>("work-task.progress", id, async () =>
        {
            var result = await service.UpdateProgressAsync(id, taskId, request, userId.Value, ct);
            return result is null ? NotFound() : Ok(result);
        });
    }

    [HttpPost("{id:int}/tasks/{taskId:int}/verify")]
    [RequirePermission("work.packages", "verify")]
    [Idempotency("work.packages.tasks.verify", requireKey: true)]
    [DelegableDecision(PendingApprovalSources.TaskConfirmation)]
    public async Task<ActionResult<DepartmentWorkTaskResponse>> Verify(
        int id,
        int taskId,
        [FromBody] VerifyDepartmentWorkTaskRequest request,
        CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion);
        return await ExecuteAsync<DepartmentWorkTaskResponse>("work-task.verify", id, async () =>
        {
            var result = await delegations.DecideAsync(userId.Value, PendingApprovalSources.TaskConfirmation, taskId,
                request.Confirm ? ApprovalDelegationActions.Confirm : ApprovalDelegationActions.Return, actor => service.VerifyTaskAsync(id, taskId, request, actor, ct, userId.Value), ct);
            return result is null ? NotFound() : Ok(result);
        });
    }

    [HttpPost("{id:int}/input-price-offers")]
    [RequirePermission("work.packages", "progress")]
    [Idempotency("work.packages.input-prices.create", requireKey: true)]
    [ReplayGuard(typeof(WorkPackageReplayGuard), Operation = "InputPrices")]
    public async Task<ActionResult<InputPriceOfferResponse>> AddInputPriceOffer(
        int id, [FromBody] UpsertInputPriceOfferRequest request, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        return await ExecuteBusinessAsync<InputPriceOfferResponse>(async () =>
        {
            var result = await service.AddInputPriceOfferAsync(id, request, userId.Value, ct);
            SetEtag(result.RowVersion);
            return StatusCode(StatusCodes.Status201Created, result);
        });
    }

    [HttpPut("{id:int}/input-price-offers/{offerId:int}")]
    [RequirePermission("work.packages", "progress")]
    [Idempotency("work.packages.input-prices.update", requireKey: true)]
    [ReplayGuard(typeof(WorkPackageReplayGuard), Operation = "InputPrices")]
    public async Task<ActionResult<InputPriceOfferResponse>> UpdateInputPriceOffer(
        int id, int offerId, [FromBody] UpsertInputPriceOfferRequest request, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion);
        return await ExecuteBusinessAsync<InputPriceOfferResponse>(async () =>
        {
            var result = await service.UpdateInputPriceOfferAsync(id, offerId, request, userId.Value, ct);
            if (result is null) return NotFound();
            SetEtag(result.RowVersion);
            return Ok(result);
        });
    }

    /// <summary>NICON users the sender may choose to approve input prices and BOQ.</summary>
    [HttpGet("{id:int}/approvers")]
    [RequirePermission("work.packages", "progress")]
    public async Task<ActionResult<IReadOnlyList<WorkPackageApproverOption>>> ListApprovers(int id, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        return await ExecuteBusinessAsync<IReadOnlyList<WorkPackageApproverOption>>(async () =>
            Ok(await service.ListInputPriceApproversAsync(id, userId.Value, ct)));
    }

    /// <summary>NICON users suggested while typing CC addresses for an approval email.</summary>
    [HttpGet("{id:int}/email-contacts")]
    [RequirePermission("work.packages", "progress")]
    public async Task<ActionResult<IReadOnlyList<WorkPackageApproverOption>>> ListEmailContacts(int id, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        return await ExecuteBusinessAsync<IReadOnlyList<WorkPackageApproverOption>>(async () =>
            Ok(await service.ListEmailContactsAsync(id, userId.Value, ct)));
    }

    [HttpPost("{id:int}/input-price-offers/{offerId:int}/approval-email-preview")]
    [RequirePermission("work.packages", "progress")]
    public async Task<ActionResult<WorkPackageApprovalPreview>> PreviewInputPriceOffer(int id, int offerId,
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] WorkPackageApprovalRecipientsRequest? request, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        return await ExecuteBusinessAsync<WorkPackageApprovalPreview>(async () =>
            Ok(await service.PreviewApprovalEmailAsync(id, offerId, userId.Value, ct, request)));
    }

    [HttpPost("{id:int}/finance-review/approval-email-preview")]
    [RequirePermission("work.packages", "progress")]
    public async Task<ActionResult<WorkPackageApprovalPreview>> PreviewFinanceReview(int id,
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] WorkPackageApprovalRecipientsRequest? request, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        return await ExecuteBusinessAsync<WorkPackageApprovalPreview>(async () =>
            Ok(await service.PreviewApprovalEmailAsync(id, null, userId.Value, ct, request)));
    }

    [HttpPost("{id:int}/input-price-offers/{offerId:int}/submit")]
    [RequirePermission("work.packages", "progress")]
    [Idempotency("work.packages.input-prices.submit", requireKey: true)]
    [ReplayGuard(typeof(WorkPackageReplayGuard), Operation = "InputPrices")]
    public async Task<ActionResult<InputPriceOfferResponse>> SubmitInputPriceOffer(
        int id, int offerId, [FromBody] SubmitBusinessRecordRequest request, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion);
        return await ExecuteBusinessAsync<InputPriceOfferResponse>(async () =>
        {
            var result = await service.SubmitInputPriceOfferAsync(id, offerId, request, userId.Value, ct);
            if (result is null) return NotFound();
            SetEtag(result.RowVersion);
            return Ok(result);
        });
    }

    [HttpPost("{id:int}/input-price-offers/{offerId:int}/decision")]
    [RequirePermission("work.packages", "verify")]
    [Idempotency("work.packages.input-prices.decision", requireKey: true)]
    [DelegableDecision(PendingApprovalSources.InputPriceOffer)]
    public async Task<ActionResult<InputPriceOfferResponse>> DecideInputPriceOffer(
        int id, int offerId, [FromBody] DecideBusinessRecordRequest request, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion);
        return await ExecuteBusinessAsync<InputPriceOfferResponse>(async () =>
        {
            var result = await delegations.DecideAsync(userId.Value, PendingApprovalSources.InputPriceOffer, offerId, ApprovalDelegationActions.Of(request.Approved),
                actor => service.DecideInputPriceOfferAsync(id, offerId, request, actor, ct, userId.Value), ct);
            if (result is null) return NotFound();
            SetEtag(result.RowVersion);
            return Ok(result);
        });
    }

    [HttpPut("{id:int}/finance-review")]
    [RequirePermission("work.packages", "progress")]
    [Idempotency("work.packages.finance-review.save", requireKey: true)]
    [ReplayGuard(typeof(WorkPackageReplayGuard), Operation = "Finance")]
    public async Task<ActionResult<FinanceReviewResponse>> SaveFinanceReview(
        int id, [FromBody] UpsertFinanceReviewRequest request, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        if (!string.IsNullOrWhiteSpace(request.RowVersion))
            request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion);
        return await ExecuteBusinessAsync<FinanceReviewResponse>(async () =>
        {
            var result = await service.SaveFinanceReviewAsync(id, request, userId.Value, ct);
            SetEtag(result.RowVersion);
            return Ok(result);
        });
    }

    [HttpPost("{id:int}/finance-review/submit")]
    [RequirePermission("work.packages", "progress")]
    [Idempotency("work.packages.finance-review.submit", requireKey: true)]
    [ReplayGuard(typeof(WorkPackageReplayGuard), Operation = "Finance")]
    public async Task<ActionResult<FinanceReviewResponse>> SubmitFinanceReview(
        int id, [FromBody] SubmitBusinessRecordRequest request, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion);
        return await ExecuteBusinessAsync<FinanceReviewResponse>(async () =>
        {
            var result = await service.SubmitFinanceReviewAsync(id, request, userId.Value, ct);
            if (result is null) return NotFound();
            SetEtag(result.RowVersion);
            return Ok(result);
        });
    }

    [HttpPost("{id:int}/finance-review/decision")]
    [RequirePermission("work.packages", "verify")]
    [Idempotency("work.packages.finance-review.decision", requireKey: true)]
    [DelegableDecision(PendingApprovalSources.FinanceReview)]
    public async Task<ActionResult<FinanceReviewResponse>> DecideFinanceReview(
        int id, [FromBody] DecideBusinessRecordRequest request, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion);
        return await ExecuteBusinessAsync<FinanceReviewResponse>(async () =>
        {
            var result = await delegations.DecideAsync(userId.Value, PendingApprovalSources.FinanceReview, id, ApprovalDelegationActions.Of(request.Approved),
                actor => service.DecideFinanceReviewAsync(id, request, actor, ct, userId.Value), ct);
            if (result is null) return NotFound();
            SetEtag(result.RowVersion);
            return Ok(result);
        });
    }

    private static async Task<ActionResult<T>> ExecuteBusinessAsync<T>(Func<Task<ActionResult<T>>> operation)
    {
        try { return await operation(); }
        catch (DepartmentWorkPackageScopeException) { return new NotFoundResult(); }
        catch (DepartmentWorkPackageOperationException exception)
        {
            return new BadRequestObjectResult(new { code = exception.Code, field = exception.Field, message = exception.Message });
        }
        catch (ArgumentException exception)
        {
            return new BadRequestObjectResult(new { message = exception.Message });
        }
        catch (ContractValidationException exception) when (ApprovalEmailErrors.BodyOf(exception) is { } body)
        {
            return new BadRequestObjectResult(body);
        }
    }

    private async Task<ActionResult<T>> ExecuteAsync<T>(
        string action,
        int? packageId,
        Func<Task<ActionResult<T>>> operation)
    {
        try
        {
            var result = await operation();
            if (result.Result is ObjectResult { Value: T value })
            {
                var rowVersion = value switch
                {
                    DepartmentWorkPackageResponse package => package.RowVersion,
                    DepartmentWorkTaskResponse task => task.RowVersion,
                    _ => string.Empty,
                };
                SetEtag(rowVersion);
                audit.Log(new AuditEvent
                {
                    Action = action,
                    ResourceType = action.StartsWith("work-task", StringComparison.Ordinal)
                        ? EntityTypes.DepartmentWorkTask
                        : EntityTypes.DepartmentWorkPackage,
                    ResourceId = packageId?.ToString() ?? "new",
                    Message = $"{action} completed for work package #{packageId?.ToString() ?? "new"}.",
                    NewValue = value,
                });
            }
            return result;
        }
        catch (DepartmentWorkPackageScopeException)
        {
            return NotFound();
        }
        catch (DepartmentWorkPackageOperationException exception)
        {
            return exception.Code is null
                ? BadRequest(new { message = exception.Message })
                : BadRequest(new { code = exception.Code, field = exception.Field, message = exception.Message });
        }
        catch (ContractValidationException exception) when (ApprovalEmailErrors.BodyOf(exception) is { } body)
        {
            return BadRequest(body);
        }
    }

    private async Task<(int UserId, bool CanViewAll)?> ScopeAsync(CancellationToken ct)
    {
        var userId = GetUserId();
        return userId is null
            ? null
            : (userId.Value, await permissions.HasAsync(userId.Value, "work.packages.view.all", ct));
    }

    private void SetEtag(string rowVersion)
    {
        if (!string.IsNullOrWhiteSpace(rowVersion)) CrmConcurrency.SetResponseEntityTag(Response, rowVersion);
    }

    private int? GetUserId()
    {
        var value = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");
        return int.TryParse(value, out var id) ? id : null;
    }
}
