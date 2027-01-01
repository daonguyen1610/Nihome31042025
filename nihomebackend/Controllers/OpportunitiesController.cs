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
using NihomeBackend.Services.HardDelete;

namespace NihomeBackend.Controllers;

/// <summary>
/// CRM Opportunity endpoints — supports list, detail, Kanban pipeline,
/// CRUD and dedicated stage transition. Owner scoping mirrors Lead/Customer:
/// <c>crm.opportunities.view.all</c> unlocks cross-owner view/edit, otherwise
/// callers see + mutate only the opportunities they own.
/// </summary>
[ApiController]
[Route("api/opportunities")]
[Route("api/v1/opportunities")]
[Authorize]
public class OpportunitiesController(
    IOpportunityService svc,
    IBusinessRootHardDeleteService hardDelete,
    IPermissionService permissions,
    IAuditLogger audit,
    OpportunityAssessmentService assessments,
    IApprovalDelegationService delegations,
    IProjectAccessService projectAccess) : ControllerBase
{
    /// <summary>
    /// Who reads an opportunity that is not theirs: holders of view.all, the reviewers of its Cổng 1
    /// assessment (before and after their turn) and the delegates who decide for one of them.
    /// </summary>
    private async Task<bool> CanReadAcrossOwnersAsync(int userId, int id, CancellationToken ct) =>
        await assessments.CanReadAcrossOwnersAsync(userId, id, projectAccess, ct);

    [HttpGet]
    [RequirePermission("crm.opportunities", "view")]
    public async Task<ActionResult<OpportunityListResponse>> List(
        [FromQuery] OpportunityStage? stage,
        [FromQuery] int? customerId,
        [FromQuery] int? ownerUserId,
        [FromQuery] DateTime? expectedCloseFrom,
        [FromQuery] DateTime? expectedCloseTo,
        [FromQuery] decimal? minValue,
        [FromQuery] decimal? maxValue,
        [FromQuery] string? search,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] bool quoteEligibleOnly = false,
        [FromQuery] bool archived = false,
        CancellationToken ct = default)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();

        var canSeeAll = await permissions.HasAsync(userId.Value, "crm.opportunities.view.all", ct);
        var result = await svc.ListAsync(
            userId.Value, canSeeAll, stage, customerId, ownerUserId,
            expectedCloseFrom, expectedCloseTo, minValue, maxValue, search, page, pageSize,
            quoteEligibleOnly, archived, ct);
        return Ok(result);
    }

    [HttpGet("pipeline")]
    [RequirePermission("crm.opportunities", "view")]
    public async Task<ActionResult<OpportunityPipelineResponse>> Pipeline(
        [FromQuery] int? ownerUserId,
        [FromQuery] int? customerId,
        [FromQuery] DateTime? expectedCloseFrom,
        [FromQuery] DateTime? expectedCloseTo,
        [FromQuery] decimal? minValue,
        [FromQuery] decimal? maxValue,
        CancellationToken ct = default)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();

        var canSeeAll = await permissions.HasAsync(userId.Value, "crm.opportunities.view.all", ct);
        var result = await svc.GetPipelineAsync(
            userId.Value, canSeeAll, ownerUserId, customerId,
            expectedCloseFrom, expectedCloseTo, minValue, maxValue, ct);
        return Ok(result);
    }

    /// <summary>Owner picker for callers who reassign opportunities, without
    /// requiring access to the full user directory (users.view).</summary>
    [HttpGet("owner-options")]
    [RequirePermission("crm.opportunities", "view.all")]
    public async Task<ActionResult<IReadOnlyList<OpportunityOwnerOptionResponse>>> OwnerOptions(CancellationToken ct) =>
        Ok(await svc.ListOwnerOptionsAsync(ct));

    /// <summary>Change history of one opportunity, scoped like the record
    /// itself, without requiring system-wide audit access.</summary>
    [HttpGet("{id:int}/history")]
    [RequirePermission("crm.opportunities", "view")]
    public async Task<ActionResult<IReadOnlyList<OpportunityHistoryItemResponse>>> History(int id, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();

        var canSeeAll = await permissions.HasAsync(userId.Value, "crm.opportunities.view.all", ct);
        var history = await svc.ListHistoryAsync(id, userId.Value, canSeeAll, ct);
        return history is null ? NotFound() : Ok(history);
    }

    [HttpGet("{id:int}")]
    [RequirePermission("crm.opportunities", "view")]
    public async Task<ActionResult<OpportunityResponse>> Get(int id, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();

        var canSeeAll = await CanReadAcrossOwnersAsync(userId.Value, id, ct);
        var canViewContracts = await permissions.HasAsync(userId.Value, "crm.contracts.view", ct);
        var canViewAllContracts = await permissions.HasAsync(userId.Value, "crm.contracts.view.all", ct);
        var found = await svc.GetAsync(
            id, userId.Value, canSeeAll, canViewContracts, canViewAllContracts, ct);
        if (found is null) return NotFound();
        CrmConcurrency.SetResponseEntityTag(Response, found.RowVersion);
        return Ok(found);
    }

    [HttpPost]
    [RequirePermission("crm.opportunities", "manage")]
    [Idempotency("crm.opportunities.create", typeof(ContinuationCreateIdempotencyGuard))]
    public async Task<ActionResult<OpportunityResponse>> Create(
        [FromBody] CreateOpportunityRequest request,
        CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();

        var canManage = await permissions.HasAsync(userId.Value, "crm.opportunities.manage", ct);
        if (request.SourceContractId.HasValue && !IdempotencyService.IsValidKey(Request.Headers["Idempotency-Key"].FirstOrDefault()))
            return BadRequest(new { message = "Idempotency-Key is required for a continuation." });
        var canSeeAll = await permissions.HasAsync(userId.Value, "crm.opportunities.view.all", ct);
        var canSeeAllCustomers = await permissions.HasAsync(userId.Value, "crm.customers.view.all", ct);
        try
        {
            var response = await svc.CreateAsync(request, userId.Value, canManage, ct, canSeeAll, canSeeAllCustomers);
            audit.Log(new AuditEvent
            {
                Action = "opportunity.create",
                ResourceType = EntityTypes.Opportunity,
                ResourceId = response.Id.ToString(),
                Message = $"Opportunity #{response.Id} '{response.Name}' created.",
                NewValue = response,
            });
            CrmConcurrency.SetResponseEntityTag(Response, response.RowVersion);
            return CreatedAtAction(nameof(Get), new { id = response.Id }, response);
        }
        catch (OpportunityOperationException ex)
        {
            audit.Log(new AuditEvent
            {
                Action = "opportunity.create",
                ResourceType = EntityTypes.Opportunity,
                Message = ex.Message,
                Status = AuditStatus.Failure,
                FailureReason = ex.Message,
            });
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPut("{id:int}")]
    [RequirePermission("crm.opportunities", "manage")]
    [Idempotency("crm.opportunities.update")]
    public async Task<ActionResult<OpportunityResponse>> Update(
        int id,
        [FromBody] UpdateOpportunityRequest request,
        CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();

        var canSeeAll = await permissions.HasAsync(userId.Value, "crm.opportunities.view.all", ct);
        var canSeeAllCustomers = await permissions.HasAsync(userId.Value, "crm.customers.view.all", ct);
        var canManage = await permissions.HasAsync(userId.Value, "crm.opportunities.manage", ct);
        request.RowVersion = CrmConcurrency.ResolveRequestToken(Request, request.RowVersion);
        try
        {
            var response = await svc.UpdateAsync(id, request, userId.Value, canManage, canSeeAll, ct, canSeeAllCustomers);
            if (response is null) return NotFound();

            audit.Log(new AuditEvent
            {
                Action = "opportunity.update",
                ResourceType = EntityTypes.Opportunity,
                ResourceId = id.ToString(),
                Message = $"Opportunity #{id} updated.",
                NewValue = response,
            });
            CrmConcurrency.SetResponseEntityTag(Response, response.RowVersion);
            return Ok(response);
        }
        catch (OpportunityOperationException ex)
        {
            audit.Log(new AuditEvent
            {
                Action = "opportunity.update",
                ResourceType = EntityTypes.Opportunity,
                ResourceId = id.ToString(),
                Message = ex.Message,
                Status = AuditStatus.Failure,
                FailureReason = ex.Message,
            });
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPatch("{id:int}/stage")]
    [RequirePermission("crm.opportunities", "manage")]
    [Idempotency("crm.opportunities.stage")]
    public async Task<ActionResult<OpportunityResponse>> ChangeStage(
        int id,
        [FromBody] ChangeOpportunityStageRequest request,
        CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();

        var canSeeAll = await permissions.HasAsync(userId.Value, "crm.opportunities.view.all", ct);
        var canManage = await permissions.HasAsync(userId.Value, "crm.opportunities.manage", ct);
        request.RowVersion = CrmConcurrency.ResolveRequestToken(Request, request.RowVersion);
        try
        {
            var response = await svc.ChangeStageAsync(id, request, userId.Value, canManage, canSeeAll, ct);
            if (response is null) return NotFound();

            audit.Log(new AuditEvent
            {
                Action = "opportunity.stage-change",
                ResourceType = EntityTypes.Opportunity,
                ResourceId = id.ToString(),
                Message = $"Opportunity #{id} stage → {response.Stage}.",
                NewValue = response,
            });
            CrmConcurrency.SetResponseEntityTag(Response, response.RowVersion);
            return Ok(response);
        }
        catch (OpportunityOperationException ex)
        {
            audit.Log(new AuditEvent
            {
                Action = "opportunity.stage-change",
                ResourceType = EntityTypes.Opportunity,
                ResourceId = id.ToString(),
                Message = ex.Message,
                Status = AuditStatus.Failure,
                FailureReason = ex.Message,
            });
            return BadRequest(new { code = ex.Code, message = ex.Message });
        }
    }

    [HttpGet("{id:int}/design-project")]
    [RequirePermission("crm.opportunities", "manage")]
    public async Task<ActionResult<OpportunityDesignPreviewResponse>> PreviewDesign(
        int id, [FromQuery] int? operationalProjectId, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        if (!await permissions.HasAsync(userId.Value, "operations.projects.manage", ct)) return Forbid();
        var canSeeAll = await permissions.HasAsync(userId.Value, "crm.opportunities.view.all", ct);
        try
        {
            var preview = await svc.PreviewDesignAsync(id, userId.Value, canSeeAll, operationalProjectId, ct);
            return preview is null ? NotFound() : Ok(preview);
        }
        catch (DesignProjectOperationException ex)
        {
            return StatusCode(ex.Status, new { code = ex.Code, message = ex.Message, field = ex.Field, details = (object?)null });
        }
        catch (OpportunityOperationException ex)
        {
            return BadRequest(new { code = "VALIDATION_FAILED", message = ex.Message, field = (string?)null, details = (object?)null });
        }
    }

    [HttpPost("{id:int}/design-project")]
    [RequirePermission("crm.opportunities", "manage")]
    [Idempotency("crm.opportunities.design-project", typeof(DesignWriteIdempotencyGuard), atomic: true, isolationLevel: System.Data.IsolationLevel.ReadCommitted)]
    public async Task<ActionResult<OpportunityDesignStartResponse>> StartDesign(
        int id,
        [FromBody] StartOpportunityDesignRequest request,
        CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        if (!await permissions.HasAsync(userId.Value, "operations.projects.manage", ct))
        {
            return Forbid();
        }

        var canSeeAll = await permissions.HasAsync(userId.Value, "crm.opportunities.view.all", ct);
        try
        {
            var response = await svc.StartDesignAsync(id, userId.Value, canSeeAll, request, ct);
            if (response is null) return NotFound();
            if (response.Created)
            {
                IdempotencyAttribute.AfterCommit(HttpContext, () => audit.Log(new AuditEvent
                {
                    Action = "opportunity.design-project.create",
                    ResourceType = EntityTypes.Opportunity,
                    ResourceId = id.ToString(),
                    Message = $"Design project #{response.DesignProject.Id} ({response.DesignProject.ProjectCode}) created from opportunity #{id}.",
                    NewValue = response.DesignProject,
                }));
            }
            return Ok(response);
        }
        catch (OpportunityOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (DesignProjectOperationException ex)
        {
            return StatusCode(ex.Status, new { code = ex.Code, message = ex.Message, field = ex.Field, details = (object?)null });
        }
    }

    [HttpPost("{id:int}/archive"), RequirePermission("crm.opportunities", "archive"), RequirePermission("crm.opportunities", "view")]
    public async Task<IActionResult> Archive(
        int id, ArchiveRecordRequest request, [FromServices] ISalesRecordArchiveService archive, CancellationToken ct)
    {
        if (GetUserId() is not int userId) return Unauthorized();
        return await archive.ArchiveAsync<Opportunity>(id, userId, request.Reason, ct) ? NoContent() : NotFound();
    }

    [HttpPost("{id:int}/restore"), RequirePermission("crm.opportunities", "restore"), RequirePermission("crm.opportunities", "view")]
    public async Task<IActionResult> Restore(
        int id, [FromServices] ISalesRecordArchiveService archive, CancellationToken ct)
    {
        if (GetUserId() is not int userId) return Unauthorized();
        return await archive.RestoreAsync<Opportunity>(id, userId, ct) ? NoContent() : NotFound();
    }

    [HttpDelete("{id:int}")]
    [RequirePermission("crm.opportunities", "purge")]
    [RequirePermission("crm.opportunities", "view")]
    public async Task<IActionResult> Delete(
        int id,
        [FromBody] ConfirmDeletionRequest request,
        CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();

        var canSeeAll = await permissions.HasAsync(userId.Value, "crm.opportunities.view.all", ct);
        try
        {
            request.RowVersion = CrmConcurrency.ResolveRequestToken(Request, request.RowVersion);
            var result = await hardDelete.DeleteOpportunityAsync(id, request, userId.Value, canSeeAll, ct);
            if (result is null) return NotFound();
            return result.IsComplete ? NoContent() : AcceptedOperation(result);
        }
        catch (CrmConcurrencyTokenException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (CrmConcurrencyException ex)
        {
            return Conflict(new { message = ex.Message });
        }
        catch (BusinessRootDeleteException ex)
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
    [RequirePermission("crm.opportunities", "purge")]
    [RequirePermission("crm.opportunities", "view")]
    public async Task<ActionResult<DeletionImpactResponse>> GetDeletionImpact(int id, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        var canSeeAll = await permissions.HasAsync(userId.Value, "crm.opportunities.view.all", ct);
        var impact = await hardDelete.GetOpportunityImpactAsync(id, userId.Value, canSeeAll, ct);
        return impact is null ? NotFound() : Ok(impact);
    }

    [HttpPost("{id:int}/activities")]
    [RequirePermission("crm.opportunities", "manage")]
    public async Task<ActionResult<OpportunityActivityResponse>> AddActivity(
        int id,
        [FromBody] AddOpportunityActivityRequest request,
        CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();

        var canSeeAll = await permissions.HasAsync(userId.Value, "crm.opportunities.view.all", ct);
        var response = await svc.AddActivityAsync(id, request, userId.Value, canSeeAll, ct);
        if (response is null) return NotFound();

        audit.Log(new AuditEvent
        {
            Action = "opportunity.activity.create",
            ResourceType = EntityTypes.OpportunityActivity,
            ResourceId = response.Id.ToString(),
            Message = $"Activity added to opportunity #{id}.",
        });
        return Ok(response);
    }

    // -------- Cổng 1: assessment (PH-01) --------

    /// <summary>The assessment with what is read from the customer, project and surveys, and what is missing.</summary>
    [HttpGet("{id:int}/assessment")]
    [RequirePermission("crm.opportunities", "view")]
    public async Task<ActionResult<OpportunityAssessmentResponse>> GetAssessment(int id, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        var canSeeAll = await CanReadAcrossOwnersAsync(userId.Value, id, ct);
        var found = await assessments.GetAsync(id, userId.Value, canSeeAll, ct);
        if (found is null) return NotFound();
        CrmConcurrency.SetResponseEntityTag(Response, found.RowVersion);
        return Ok(found);
    }

    /// <summary>The Cổng 1 steps and who may be chosen for each.</summary>
    [HttpGet("{id:int}/assessment/chain")]
    [RequirePermission("crm.opportunities", "manage")]
    public async Task<ActionResult<OpportunityAssessmentChainResponse>> AssessmentChain(int id, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        var canSeeAll = await permissions.HasAsync(userId.Value, "crm.opportunities.view.all", ct);
        var chain = await assessments.ChainAsync(id, userId.Value, canSeeAll, ct);
        return chain is null ? NotFound() : Ok(chain);
    }

    [HttpPut("{id:int}/assessment")]
    [RequirePermission("crm.opportunities", "manage")]
    [Idempotency("crm.opportunities.assessment-save")]
    public Task<ActionResult<OpportunityAssessmentResponse>> SaveAssessment(int id,
        [FromBody] SaveOpportunityAssessmentRequest req, CancellationToken ct) =>
        AssessmentActionAsync(id, req, "save", async userId =>
            await assessments.SaveAsync(id, req, userId, ct, await permissions.HasAsync(userId, "crm.opportunities.view.all", ct)));

    [HttpPost("{id:int}/assessment/submit")]
    [RequirePermission("crm.opportunities", "manage")]
    [Idempotency("crm.opportunities.assessment-submit")]
    public Task<ActionResult<OpportunityAssessmentResponse>> SubmitAssessment(int id,
        [FromBody] SubmitOpportunityAssessmentRequest req, CancellationToken ct) =>
        AssessmentActionAsync(id, req, "submit", async userId =>
            await assessments.SubmitAsync(id, req, userId, ct, await permissions.HasAsync(userId, "crm.opportunities.view.all", ct)));

    [HttpPost("{id:int}/assessment/approve")]
    [RequirePermission("crm.opportunities", "view")]
    [Idempotency("crm.opportunities.assessment-approve")]
    [DelegableDecision(PendingApprovalSources.OpportunityAssessment)]
    public Task<ActionResult<OpportunityAssessmentResponse>> ApproveAssessment(int id,
        [FromBody] OpportunityAssessmentDecisionRequest req, CancellationToken ct) =>
        AssessmentActionAsync(id, req, "approve", userId => delegations.DecideAsync(userId,
            PendingApprovalSources.OpportunityAssessment, id, ApprovalDelegationActions.Approve,
            actor => assessments.ApproveAsync(id, req, actor, ct, userId), ct));

    [HttpPost("{id:int}/assessment/return")]
    [RequirePermission("crm.opportunities", "view")]
    [Idempotency("crm.opportunities.assessment-return")]
    [DelegableDecision(PendingApprovalSources.OpportunityAssessment)]
    public Task<ActionResult<OpportunityAssessmentResponse>> ReturnAssessment(int id,
        [FromBody] OpportunityAssessmentDecisionRequest req, CancellationToken ct) =>
        AssessmentActionAsync(id, req, "return", userId => delegations.DecideAsync(userId,
            PendingApprovalSources.OpportunityAssessment, id, ApprovalDelegationActions.Return,
            actor => assessments.ReturnAsync(id, req, actor, ct, userId), ct));

    [HttpPost("{id:int}/assessment/stop")]
    [RequirePermission("crm.opportunities", "view")]
    [Idempotency("crm.opportunities.assessment-stop")]
    [DelegableDecision(PendingApprovalSources.OpportunityAssessment)]
    public Task<ActionResult<OpportunityAssessmentResponse>> StopAssessment(int id,
        [FromBody] OpportunityAssessmentDecisionRequest req, CancellationToken ct) =>
        AssessmentActionAsync(id, req, "stop", userId => delegations.DecideAsync(userId,
            PendingApprovalSources.OpportunityAssessment, id, ApprovalDelegationActions.Reject,
            actor => assessments.StopAsync(id, req, actor, ct, userId), ct));

    private async Task<ActionResult<OpportunityAssessmentResponse>> AssessmentActionAsync(int id,
        IConcurrencyRequest req, string action, Func<int, Task<OpportunityAssessmentResponse?>> run)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        req.RowVersion = CrmConcurrency.ResolveRequestToken(Request, req.RowVersion);
        try
        {
            var updated = await run(userId.Value);
            if (updated is null) return NotFound();
            audit.Log(new AuditEvent
            {
                Action = $"opportunity.assessment-{action}",
                ResourceType = EntityTypes.Opportunity,
                ResourceId = id.ToString(),
                // Keep the return or stop reason on record; the chain it belonged to is cleared or closed.
                Message = $"Opportunity #{id} assessment {action} → {updated.Status}." +
                    ((req as OpportunityAssessmentDecisionRequest)?.Note?.Trim() is { Length: > 0 } note ? $" Lý do: {note}" : ""),
            });
            CrmConcurrency.SetResponseEntityTag(Response, updated.RowVersion);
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
        catch (OpportunityOperationException ex)
        {
            return BadRequest(new { code = ex.Code, message = ex.Message });
        }
        catch (CrmConcurrencyTokenException ex)
        {
            return BadRequest(new { code = "INVALID_ROW_VERSION", message = ex.Message });
        }
        catch (CrmConcurrencyException ex)
        {
            return Conflict(new { code = "CONCURRENCY_CONFLICT", message = ex.Message });
        }
    }

    private int? GetUserId()
    {
        var raw = User.FindFirstValue(ClaimTypes.NameIdentifier);
        return int.TryParse(raw, out var id) ? id : null;
    }

    private IActionResult AcceptedOperation(HardDeleteOperationResult result)
    {
        Response.Headers.Location = Url.Action(nameof(HardDeleteOperationsController.GetStatus),
            "HardDeleteOperations", new { operationId = result.OperationId })!;
        return StatusCode(StatusCodes.Status202Accepted, result);
    }
}
