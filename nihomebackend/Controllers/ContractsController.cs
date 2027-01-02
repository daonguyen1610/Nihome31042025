using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Authorization;
using NihomeBackend.Constants;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Services;
using NihomeBackend.Services.Audit;
using NihomeBackend.Services.HardDelete;

namespace NihomeBackend.Controllers;

/// <summary>
/// CRM Contract endpoints — NIH-102/103/104 combined surface.
///
/// * Sales users (<c>crm.contracts.view</c>) see only rows they own.
/// * Sales Manager / Legal / BOD / Admin gain <c>view.all</c> via the
///   RBAC bundle (through <c>crm.**</c>, <c>**.view</c>, etc.).
/// * Finance can read contracts across owners only when the requested or
///   resolved direction matches its dedicated Upstream/Downstream permission.
/// * VO approve/reject requires the same manager-tier permission.
/// </summary>
[ApiController]
[Route("api/contracts")]
[Route("api/v1/contracts")]
[Authorize]
public partial class ContractsController(
    IContractService svc,
    IBusinessRootHardDeleteService hardDelete,
    IContractAppendixService voSvc,
    IContractAttachmentService attSvc,
    IDesignProjectService designProjects,
    ILegalActivationService legalActivation,
    IProjectAccessService projectAccess,
    IPermissionService permissions,
    ContractExecutionProgressService executionProgress,
    ContractCareActivityService careActivities,
    ContractReminderService reminders,
    ContractReviewService review,
    IContractBoqCeilingService boqCeilings,
    IWebHostEnvironment env,
    AppDbContext db,
    IAuditLogger audit,
    IApprovalDelegationService delegations) : ControllerBase
{
    private const string StorageSubfolder = "contracts";

    private static readonly HashSet<string> AllowedExtensions =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ".pdf", ".doc", ".docx", ".xls", ".xlsx", ".png", ".jpg", ".jpeg",
        };

    [HttpGet]
    [RequirePermission("crm.contracts", "view")]
    public async Task<ActionResult<ContractListResponse>> List(
        [FromQuery] ContractStatus? status,
        [FromQuery] ContractDirection? direction,
        [FromQuery] ContractType? type,
        [FromQuery] int? vendorId,
        [FromQuery] int? ownerUserId,
        [FromQuery] int? customerId,
        [FromQuery] int? operationalProjectId,
        [FromQuery] string? search,
        [FromQuery] DateTime? signedFrom,
        [FromQuery] DateTime? signedTo,
        [FromQuery] DateTime? endFrom,
        [FromQuery] DateTime? endTo,
        [FromQuery] decimal? valueMin,
        [FromQuery] decimal? valueMax,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] string? sortBy = null,
        [FromQuery] string? sortDirection = null,
        [FromQuery] bool overdueOnly = false,
        CancellationToken ct = default,
        [FromQuery] ContractPhase? phase = null)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();

        var canSeeAll = await CanListAcrossOwnersAsync(userId.Value, direction, ct);
        canSeeAll = await WidenToRequestedProjectAsync(userId.Value, operationalProjectId, canSeeAll, ct);
        var result = await svc.ListAsync(
            userId.Value, canSeeAll, status, direction, type, vendorId,
            ownerUserId, customerId, operationalProjectId, search,
            signedFrom, signedTo, endFrom, endTo, valueMin, valueMax, page, pageSize,
            sortBy, sortDirection, includeAll: false, ct: ct, overdueOnly: overdueOnly, phase: phase);
        return Ok(result);
    }

    [HttpGet("export-data")]
    [RequirePermission("crm.contracts", "view")]
    public async Task<ActionResult<ContractListResponse>> ExportData(
        [FromQuery] ContractStatus? status,
        [FromQuery] ContractDirection? direction,
        [FromQuery] ContractType? type,
        [FromQuery] int? vendorId,
        [FromQuery] int? ownerUserId,
        [FromQuery] int? customerId,
        [FromQuery] int? operationalProjectId,
        [FromQuery] string? search,
        [FromQuery] DateTime? signedFrom,
        [FromQuery] DateTime? signedTo,
        [FromQuery] DateTime? endFrom,
        [FromQuery] DateTime? endTo,
        [FromQuery] decimal? valueMin,
        [FromQuery] decimal? valueMax,
        [FromQuery] string? sortBy = null,
        [FromQuery] string? sortDirection = null,
        [FromQuery] bool overdueOnly = false,
        CancellationToken ct = default,
        [FromQuery] ContractPhase? phase = null)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();

        var canSeeAll = await CanListAcrossOwnersAsync(userId.Value, direction, ct);
        canSeeAll = await WidenToRequestedProjectAsync(userId.Value, operationalProjectId, canSeeAll, ct);
        var result = await svc.ListAsync(
            userId.Value, canSeeAll, status, direction, type, vendorId,
            ownerUserId, customerId, operationalProjectId, search,
            signedFrom, signedTo, endFrom, endTo, valueMin, valueMax,
            page: 1, pageSize: 1, sortBy: sortBy, sortDirection: sortDirection,
            includeAll: true, ct: ct, overdueOnly: overdueOnly, phase: phase);
        // NICON feedback row 25: the exported file carries the project's site details.
        await svc.IncludeProjectSitesAsync(result, userId.Value, ct);
        return Ok(result);
    }

    [HttpGet("filter-options")]
    [RequirePermission("crm.contracts", "view")]
    public async Task<ActionResult<ContractFilterOptionsResponse>> FilterOptions(
        [FromQuery] ContractDirection? direction,
        CancellationToken ct = default)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();

        var canSeeAll = await CanListAcrossOwnersAsync(userId.Value, direction, ct);
        return Ok(await svc.GetFilterOptionsAsync(userId.Value, canSeeAll, direction, ct));
    }

    [HttpGet("classification-options")]
    [RequirePermission("crm.contracts", "view")]
    public async Task<ActionResult<object>> ClassificationOptions(
        [FromQuery] ContractDirection? direction,
        CancellationToken ct) => Ok(new
        {
            directions = Enum.GetNames<ContractDirection>(),
            types = Enum.GetValues<ContractType>()
                .Where(value => value != ContractType.Unclassified)
                .Select(value => value.ToString()),
            allowedTypes = new Dictionary<string, string[]>
            {
                [ContractDirection.Upstream.ToString()] =
                [
                    ContractType.Design.ToString(),
                    ContractType.Permit.ToString(),
                    ContractType.Construction.ToString(),
                    ContractType.DesignAndPermit.ToString(),
                    ContractType.DesignAndBuild.ToString(),
                    ContractType.PermitAndConstruction.ToString(),
                    ContractType.DesignPermitAndConstruction.ToString(),
                    ContractType.Consulting.ToString(),
                ],
                [ContractDirection.Downstream.ToString()] =
                [
                    ContractType.Supply.ToString(),
                    ContractType.Subcontract.ToString(),
                ],
            },
            // Signing one of these goes through the Legal activation step before it starts.
            legalActivationTypes = ContractTypes.RequiringLegalActivation.Select(value => value.ToString()),
            vendors = await db.Vendors.AsNoTracking()
                .Where(vendor => direction != ContractDirection.Upstream && vendor.IsActive)
                .OrderBy(vendor => vendor.CompanyName)
                .ThenBy(vendor => vendor.VendorCode)
                .Select(vendor => new
                {
                    vendor.Id,
                    vendor.VendorCode,
                    vendor.CompanyName,
                    vendor.VendorType,
                    IsApproved = vendor.ApprovedAt != null,
                })
                .ToListAsync(ct),
        });

    /// <summary>Lines of a supply or subcontract contract over the contract BOQ (#643). Same view and record scope as the contract itself.</summary>
    [HttpGet("{id:int}/boq-ceiling")]
    [RequirePermission("crm.contracts", "view")]
    public async Task<ActionResult<ContractBoqCeilingResponse>> BoqCeiling(int id, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        var canSeeAll = await CanReadContractAcrossOwnersAsync(userId.Value, id, ct);
        if (await svc.GetAsync(id, userId.Value, canSeeAll, ct) is null) return NotFound();
        // Other contracts' numbers go only to people who see the whole project, not to a reviewer of this one contract.
        var seesProjectContracts = await CanReadContractAcrossOwnersAsync(userId.Value, id, ct, includeReviewers: false);
        var ceiling = await boqCeilings.GetForContractAsync(id, seesProjectContracts, ct);
        return ceiling is null ? NotFound() : Ok(ceiling);
    }

    [HttpGet("{id:int}")]
    [RequirePermission("crm.contracts", "view")]
    public async Task<ActionResult<ContractResponse>> Get(
        int id,
        [FromQuery] ContractDirection? direction,
        CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();

        var canSeeAll = await CanReadContractAcrossOwnersAsync(userId.Value, id, ct);
        var found = await svc.GetAsync(id, userId.Value, canSeeAll, ct);
        if (found is null || direction.HasValue && found.Direction != direction.Value) return NotFound();
        CrmConcurrency.SetResponseEntityTag(Response, found.RowVersion);
        return Ok(found);
    }

    [HttpGet("next-number")]
    [RequirePermission("crm.contracts", "manage", AlternativeCode = ContractDraftAccess.DownstreamPermission)]
    public async Task<ActionResult<object>> PreviewNextNumber(CancellationToken ct)
    {
        var contractNumber = await svc.PreviewNextNumberAsync(ct);
        return Ok(new { contractNumber });
    }

    [HttpGet("{id:int}/execution-progress")]
    [RequirePermission("crm.contracts", "view")]
    public async Task<ActionResult<ContractExecutionProgressResponse>> ExecutionProgress(int id, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        var contract = await svc.GetAsync(id, userId.Value, await CanReadContractAcrossOwnersAsync(userId.Value, id, ct), ct);
        return contract is null ? NotFound() : Ok(await executionProgress.GetAsync(contract, userId.Value, ct));
    }

    [HttpGet("{id:int}/source-leads")]
    [RequirePermission("crm.contracts", "view")]
    [RequirePermission("crm.leads", "view")]
    public async Task<ActionResult<IReadOnlyList<ContractSourceLeadResponse>>> SourceLeads(int id, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        var canSeeAllContracts = await CanReadContractAcrossOwnersAsync(userId.Value, id, ct);
        var canSeeAllLeads = await permissions.HasAsync(userId.Value, "crm.leads.view.all", ct);
        var result = await svc.GetSourceLeadsAsync(id, userId.Value, canSeeAllContracts, canSeeAllLeads, ct);
        return result is null ? NotFound() : Ok(result);
    }

    [HttpPost]
    [RequirePermission("crm.contracts", "manage", AlternativeCode = ContractDraftAccess.DownstreamPermission)]
    [Idempotency("crm.contracts.create", typeof(ContinuationCreateIdempotencyGuard))]
    public async Task<ActionResult<ContractResponse>> Create(
        [FromBody] UpsertContractRequest req, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        var downstreamOnly = !await permissions.HasAsync(userId.Value, ContractDraftAccess.ManagePermission, ct);

        if (downstreamOnly && !ContractDraftAccess.CanUseDirection(req.Direction)) return Forbid();

        if ((req.SourceContractId.HasValue || req.OpportunityId.HasValue && await db.Opportunities.AnyAsync(x => x.Id == req.OpportunityId && x.SourceContractId != null, ct) ||
            req.QuoteId.HasValue && await db.Quotes.AnyAsync(x => x.Id == req.QuoteId && x.Opportunity != null && x.Opportunity.SourceContractId != null, ct)) &&
            !IdempotencyService.IsValidKey(Request.Headers["Idempotency-Key"].FirstOrDefault()))
            return BadRequest(new { message = "Idempotency-Key is required for a continuation." });
        // Only manager-tier callers (crm.contracts.view.all) can pin the
        // owner to a different user on create; sales users always own what
        // they create so they can still see it.
        var canReassignOwner = await permissions.HasAsync(userId.Value, "crm.contracts.view.all", ct);
        try
        {
            var created = await svc.CreateAsync(req, userId.Value, canReassignOwner, ct, downstreamOnly);
            audit.Log(new AuditEvent
            {
                Action = "contract.create",
                ResourceType = EntityTypes.Contract,
                ResourceId = created.Id.ToString(),
                Message = $"Contract #{created.Id} created ({created.ContractNumber}).",
                NewValue = created,
            });
            CrmConcurrency.SetResponseEntityTag(Response, created.RowVersion);
            return CreatedAtAction(nameof(Get), new { id = created.Id }, created);
        }
        catch (ContractLinkAccessException ex)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new { code = ex.Code, message = ex.Message });
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
        catch (ContractDuplicateNumberException ex)
        {
            return Conflict(new { message = ex.Message, contractNumber = ex.ContractNumber });
        }
        catch (ContractValidationException ex)
        {
            return BadRequest(new { code = ex.Code, message = ex.Message });
        }
    }

    [HttpPut("{id:int}")]
    [RequirePermission("crm.contracts", "manage", AlternativeCode = ContractDraftAccess.DownstreamPermission)]
    [Idempotency("crm.contracts.update", typeof(ContractDraftIdempotencyGuard))]
    public async Task<ActionResult<ContractResponse>> Update(
        int id, [FromBody] UpsertContractRequest req, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        var downstreamOnly = !await permissions.HasAsync(userId.Value, ContractDraftAccess.ManagePermission, ct);

        if (downstreamOnly && !ContractDraftAccess.CanUseDirection(req.Direction)) return Forbid();
        var canSeeAll = await permissions.HasAsync(userId.Value, "crm.contracts.view.all", ct);
        req.RowVersion = CrmConcurrency.ResolveRequestToken(Request, req.RowVersion);
        // Sales cannot reassign owner — only manager-tier callers can.
        var canReassignOwner = canSeeAll;
        try
        {
            var updated = await svc.UpdateAsync(id, req, userId.Value, canSeeAll, canReassignOwner, ct, downstreamOnly);
            if (updated == null) return NotFound();

            audit.Log(new AuditEvent
            {
                Action = "contract.update",
                ResourceType = EntityTypes.Contract,
                ResourceId = id.ToString(),
                Message = $"Contract #{id} updated.",
                NewValue = updated,
            });
            CrmConcurrency.SetResponseEntityTag(Response, updated.RowVersion);
            return Ok(updated);
        }
        catch (ContractLinkAccessException ex)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new { code = ex.Code, message = ex.Message });
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
        catch (ContractDuplicateNumberException ex)
        {
            return Conflict(new { message = ex.Message, contractNumber = ex.ContractNumber });
        }
        catch (ContractValidationException ex)
        {
            return BadRequest(new { code = ex.Code, message = ex.Message });
        }
    }

    [HttpDelete("{id:int}")]
    [RequirePermission("crm.contracts", "manage")]
    public async Task<IActionResult> Delete(
        int id,
        [FromBody] ConfirmDeletionRequest request,
        CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();

        var canSeeAll = await permissions.HasAsync(userId.Value, "crm.contracts.view.all", ct);
        try
        {
            request.RowVersion = CrmConcurrency.ResolveRequestToken(Request, request.RowVersion);
            var result = await hardDelete.DeleteContractAsync(id, request, userId.Value, canSeeAll, ct);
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
    [RequirePermission("crm.contracts", "manage")]
    public async Task<ActionResult<DeletionImpactResponse>> GetDeletionImpact(int id, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        var canSeeAll = await permissions.HasAsync(userId.Value, "crm.contracts.view.all", ct);
        var impact = await hardDelete.GetContractImpactAsync(id, userId.Value, canSeeAll, ct);
        return impact is null ? NotFound() : Ok(impact);
    }

    // -------- state transitions --------

    [HttpPost("{id:int}/link-quote")]
    [RequirePermission("crm.contracts", "manage")]
    [Idempotency("crm.contracts.link-quote")]
    public async Task<ActionResult<ContractResponse>> LinkQuote(
        int id, [FromBody] LinkContractQuoteRequest req, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();

        var canSeeAll = await permissions.HasAsync(userId.Value, "crm.contracts.view.all", ct);
        req.RowVersion = CrmConcurrency.ResolveRequestToken(Request, req.RowVersion);
        try
        {
            var updated = await svc.LinkQuoteAsync(id, req.QuoteId, userId.Value, canSeeAll, req.RowVersion, ct);
            if (updated == null) return NotFound();

            audit.Log(new AuditEvent
            {
                Action = "contract.link-quote",
                ResourceType = EntityTypes.Contract,
                ResourceId = id.ToString(),
                Message = $"Contract #{id} linked to quote #{req.QuoteId}.",
            });
            CrmConcurrency.SetResponseEntityTag(Response, updated.RowVersion);
            return Ok(updated);
        }
        catch (ContractValidationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPost("{id:int}/transition")]
    [RequirePermission("crm.contracts", "manage", AlternativeCode = ContractDraftAccess.DownstreamPermission)]
    [Idempotency("crm.contracts.transition", typeof(ContractDraftIdempotencyGuard))]
    public async Task<ActionResult<ContractResponse>> Transition(
        int id, [FromBody] ContractStatusTransitionRequest req, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        var downstreamOnly = !await permissions.HasAsync(userId.Value, ContractDraftAccess.ManagePermission, ct);

        if (downstreamOnly && !ContractDraftAccess.CanTransitionTo(req.NewStatus)) return Forbid();
        var canSeeAll = await permissions.HasAsync(userId.Value, "crm.contracts.view.all", ct);
        req.RowVersion = CrmConcurrency.ResolveRequestToken(Request, req.RowVersion);
        try
        {
            var updated = await svc.TransitionStatusAsync(id, req.NewStatus, userId.Value, canSeeAll, ct, req.RowVersion, req.Reason, downstreamOnly);
            if (updated == null) return NotFound();

            audit.Log(new AuditEvent
            {
                Action = "contract.transition",
                ResourceType = EntityTypes.Contract,
                ResourceId = id.ToString(),
                Message = $"Contract #{id} → {req.NewStatus}.",
            });
            CrmConcurrency.SetResponseEntityTag(Response, updated.RowVersion);
            return Ok(updated);
        }
        catch (ContractValidationException ex)
        {
            return BadRequest(new { code = ex.Code, message = ex.Message });
        }
    }

    /// <summary>Cancel a signed contract with a reason, for a contract that has errors.</summary>
    [HttpPost("{id:int}/cancel-signed")]
    [RequirePermission("crm.contracts", "cancel-signed")]
    [Idempotency("crm.contracts.cancel-signed", requireKey: true)]
    public async Task<ActionResult<ContractResponse>> CancelSigned(
        int id, [FromBody] ContractCancelSignedRequest req, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        req.RowVersion = CrmConcurrency.ResolveRequestToken(Request, req.RowVersion);
        try
        {
            var updated = await svc.CancelSignedAsync(id, req.Reason, userId.Value, req.RowVersion, ct);
            if (updated == null) return NotFound();
            audit.Log(new AuditEvent
            {
                Action = "contract.cancel-signed",
                ResourceType = EntityTypes.Contract,
                ResourceId = id.ToString(),
                Message = $"Signed contract #{id} cancelled: {req.Reason.Trim()}",
            });
            CrmConcurrency.SetResponseEntityTag(Response, updated.RowVersion);
            return Ok(updated);
        }
        catch (ContractValidationException ex)
        {
            return BadRequest(new { code = ex.Code, message = ex.Message });
        }
    }

    /// <summary>Quyết toán: record the approved final account (HD-04 must be uploaded first).</summary>
    [HttpPost("{id:int}/settlement")]
    [RequirePermission("crm.contracts", "manage")]
    [Idempotency("crm.contracts.settlement")]
    public Task<ActionResult<ContractResponse>> Settle(
        int id, [FromBody] ContractSettlementRequest req, CancellationToken ct) =>
        CloseAsync(id, req, "contract.settle",
            (userId, canSeeAll) => svc.SettleAsync(id, req.SettledDate, req.SettlementValue, userId, canSeeAll, req.RowVersion, ct),
            $"Contract #{id} settled on {req.SettledDate:yyyy-MM-dd}.", ct);

    /// <summary>Thanh lý: close a settled contract (HD-05 uploaded, every milestone paid).</summary>
    [HttpPost("{id:int}/liquidation")]
    [RequirePermission("crm.contracts", "manage")]
    [Idempotency("crm.contracts.liquidation")]
    public Task<ActionResult<ContractResponse>> Liquidate(
        int id, [FromBody] ContractLiquidationRequest req, CancellationToken ct) =>
        CloseAsync(id, req, "contract.liquidate",
            (userId, canSeeAll) => svc.LiquidateAsync(id, req.LiquidatedDate, userId, canSeeAll, req.RowVersion, ct),
            $"Contract #{id} liquidated on {req.LiquidatedDate:yyyy-MM-dd}.", ct);

    private async Task<ActionResult<ContractResponse>> CloseAsync(
        int id, IConcurrencyRequest req, string action, Func<int, bool, Task<ContractResponse?>> close,
        string message, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();

        var canSeeAll = await permissions.HasAsync(userId.Value, "crm.contracts.view.all", ct);
        req.RowVersion = CrmConcurrency.ResolveRequestToken(Request, req.RowVersion);
        try
        {
            var updated = await close(userId.Value, canSeeAll);
            if (updated == null) return NotFound();

            audit.Log(new AuditEvent
            {
                Action = action,
                ResourceType = EntityTypes.Contract,
                ResourceId = id.ToString(),
                Message = message,
            });
            CrmConcurrency.SetResponseEntityTag(Response, updated.RowVersion);
            return Ok(updated);
        }
        catch (ContractValidationException ex)
        {
            return BadRequest(new { code = ex.Code, message = ex.Message });
        }
    }

    // -------- internal review (Draft → UnderReview → Approved) --------

    /// <summary>The review steps from Cấu hình → Luồng duyệt and who may be chosen or tagged.</summary>
    [HttpGet("{id:int}/review-chain")]
    [RequirePermission("crm.contracts", "manage", AlternativeCode = ContractDraftAccess.DownstreamPermission)]
    public async Task<ActionResult<ContractReviewChainResponse>> ReviewChain(int id, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        var downstreamOnly = !await permissions.HasAsync(userId.Value, ContractDraftAccess.ManagePermission, ct);
        if (downstreamOnly && !await OwnsDownstreamContractAsync(id, userId.Value, ct)) return NotFound();
        return Ok(await review.ChainAsync(id, userId.Value, ct));
    }

    [HttpPost("{id:int}/review/submit")]
    [RequirePermission("crm.contracts", "manage", AlternativeCode = ContractDraftAccess.DownstreamPermission)]
    [Idempotency("crm.contracts.review-submit", typeof(ContractDraftIdempotencyGuard))]
    public Task<ActionResult<ContractResponse>> SubmitReview(int id, [FromBody] SubmitContractReviewRequest req,
        CancellationToken ct) =>
        ReviewActionAsync(id, req, "submit", async userId =>
        {
            var downstreamOnly = !await permissions.HasAsync(userId, ContractDraftAccess.ManagePermission, ct);
            return await review.SubmitAsync(id, req, userId,
                await permissions.HasAsync(userId, "crm.contracts.view.all", ct), ct, downstreamOnly);
        });

    [HttpPost("{id:int}/review/approve")]
    [RequirePermission("crm.contracts", "view")]
    [Idempotency("crm.contracts.review-approve")]
    [DelegableDecision(PendingApprovalSources.ContractReview)]
    public Task<ActionResult<ContractResponse>> ApproveReview(int id, [FromBody] ContractReviewDecisionRequest req,
        CancellationToken ct) =>
        ReviewActionAsync(id, req, "approve", userId => delegations.DecideAsync(userId, PendingApprovalSources.ContractReview, id,
            ApprovalDelegationActions.Approve, actor => review.ApproveAsync(id, req, actor, ct, userId), ct));

    [HttpPost("{id:int}/review/reject")]
    [RequirePermission("crm.contracts", "view")]
    [Idempotency("crm.contracts.review-reject")]
    [DelegableDecision(PendingApprovalSources.ContractReview)]
    public Task<ActionResult<ContractResponse>> RejectReview(int id, [FromBody] ContractReviewDecisionRequest req,
        CancellationToken ct) =>
        ReviewActionAsync(id, req, "reject", userId => delegations.DecideAsync(userId, PendingApprovalSources.ContractReview, id,
            ApprovalDelegationActions.Reject, actor => review.RejectAsync(id, req, actor, ct, userId), ct));

    private async Task<ActionResult<ContractResponse>> ReviewActionAsync(int id, IConcurrencyRequest req,
        string action, Func<int, Task<ContractResponse?>> run)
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
                Action = $"contract.review-{action}",
                ResourceType = EntityTypes.Contract,
                ResourceId = id.ToString(),
                // Keep the return reason on record; the chain it belonged to is cleared.
                Message = $"Contract #{id} review {action} → {updated.Status}." +
                    ((req as ContractReviewDecisionRequest)?.Note?.Trim() is { Length: > 0 } note ? $" Lý do: {note}" : ""),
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
        catch (ContractValidationException ex)
        {
            return BadRequest(new { code = ex.Code, message = ex.Message, @params = ex.Details });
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

    [HttpGet("{id:int}/legal-activation-preview")]
    [RequirePermission("crm.contracts", "view")]
    public async Task<ActionResult<LegalActivationPreviewResponse>> LegalActivationPreview(
        int id, [FromQuery] string lang = "vi", CancellationToken ct = default)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        if (!await CanSeeContractAsync(id, ct)) return NotFound();
        try
        {
            var preview = await legalActivation.PreviewContractAsync(id, userId.Value, lang, ct);
            return preview is null ? NotFound() : Ok(preview);
        }
        catch (LegalActivationException ex)
        {
            if (ex.Code == "LEGAL_ACTIVATION_FORBIDDEN") return Forbid();
            return BadRequest(new { code = ex.Code, message = ex.Message });
        }
    }

    [HttpPost("{id:int}/activate-with-legal")]
    [RequirePermission("crm.contracts", "view")]
    [Idempotency("crm.contracts.activate-with-legal")]
    public async Task<ActionResult<LegalActivationResultResponse>> ActivateWithLegal(
        int id, [FromBody] ActivateContractWithLegalRequest request, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        // The answer carries the whole contract, so holding the legal right alone is not enough.
        if (!await CanSeeContractAsync(id, ct)) return NotFound();
        try
        {
            request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion);
            var result = await legalActivation.ActivateContractAsync(id, request, userId.Value, ct);
            if (result is null) return NotFound();
            CrmConcurrency.SetResponseEntityTag(Response, result.Contract.RowVersion);
            audit.Log(new AuditEvent
            {
                Action = "contract.activate-with-legal",
                ResourceType = EntityTypes.Contract,
                ResourceId = id.ToString(),
                Message = $"Contract #{id} activated with legal work package #{result.WorkPackageId}.",
                NewValue = result,
            });
            return Ok(result);
        }
        catch (LegalActivationException ex)
        {
            if (ex.Code == "LEGAL_ACTIVATION_FORBIDDEN") return Forbid();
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

    // -------- milestone status --------

    /// <summary>
    /// Explicitly creates, or returns, this contract's design project.
    /// Changing contract status does not create one. Repeated calls return
    /// the same project.
    /// </summary>
    [HttpPost("{id:int}/design-project")]
    [RequirePermission("crm.opportunities", "manage")]
    public async Task<ActionResult<DesignProjectResponse>> EnsureDesignProject(
        int id,
        CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();

        var contract = await db.Contracts.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (contract is null) return NotFound();
        if (!await permissions.HasAsync(userId.Value, "operations.projects.manage", ct))
        {
            return Forbid();
        }
        if (contract.Direction != ContractDirection.Upstream)
        {
            return BadRequest(new { message = $"Hợp đồng {contract.ContractNumber} là hợp đồng mua hàng với nhà cung cấp nên không gắn được với hồ sơ thiết kế." });
        }
        if (!contract.OperationalProjectId.HasValue)
        {
            return BadRequest(new { message = "Hợp đồng chưa gắn Dự án. Hãy liên kết Dự án trước khi tạo dự án thiết kế." });
        }
        if (!await projectAccess.CanManageTeamAsync(userId.Value, contract.OperationalProjectId.Value, ct))
        {
            return Forbid();
        }

        var response = await designProjects.EnsureForContractAsync(contract, userId.Value, ct);

        audit.Log(new AuditEvent
        {
            Action = "contract.designProject.ensure",
            ResourceType = EntityTypes.Contract,
            ResourceId = id.ToString(),
            Message = $"Design project ensured for contract #{id}.",
            NewValue = response,
        });

        return Ok(response);
    }

    [HttpPatch("{id:int}/milestones/{milestoneId:int}/status")]
    [RequirePermission("crm.contracts", "view")]
    [Idempotency("crm.contracts.milestone-status")]
    public async Task<ActionResult<ContractResponse>> UpdateMilestoneStatus(
        int id, int milestoneId, [FromBody] UpdateMilestoneStatusRequest req, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();

        var canManageMaster = await permissions.HasAsync(userId.Value, "crm.contracts.manage", ct);
        var canManageFinance = await permissions.HasAsync(userId.Value, "finance.payments.manage", ct);
        if (!canManageMaster && !canManageFinance) return Forbid();
        var hasProjectScope = await CanReadContractAcrossOwnersAsync(userId.Value, id, ct);
        if (!canManageMaster && !hasProjectScope) return NotFound();
        var canSeeAll = hasProjectScope;
        req.RowVersion = CrmConcurrency.ResolveRequestToken(Request, req.RowVersion);
        ContractResponse? updated;
        try
        {
            updated = await svc.UpdateMilestoneStatusAsync(
                id,
                milestoneId,
                req.Status,
                req.ActualPaymentDate,
                req.ResponsibleAccountantUserId,
                req.Note,
                userId.Value,
                canSeeAll,
                ct,
                req.RowVersion);
            if (updated == null) return NotFound();
        }
        catch (ContractValidationException ex)
        {
            return BadRequest(new { code = ex.Code, message = ex.Message });
        }

        audit.Log(new AuditEvent
        {
            Action = "contract.milestone.status",
            ResourceType = EntityTypes.Contract,
            ResourceId = id.ToString(),
            Message = $"Contract #{id} milestone #{milestoneId} → {req.Status}.",
        });
        CrmConcurrency.SetResponseEntityTag(Response, updated.RowVersion);
        return Ok(updated);
    }

    [HttpPut("{id:int}/milestones")]
    [RequirePermission("crm.contracts", "view")]
    [Idempotency("crm.contracts.payment-schedule")]
    public async Task<ActionResult<ContractResponse>> UpdatePaymentSchedule(
        int id, [FromBody] UpdateContractPaymentScheduleRequest req, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();

        var canManageMaster = await permissions.HasAsync(userId.Value, "crm.contracts.manage", ct);
        var canManageFinance = await permissions.HasAsync(userId.Value, "finance.payments.manage", ct);
        if (!canManageMaster && !canManageFinance) return Forbid();
        var hasProjectScope = await CanReadContractAcrossOwnersAsync(userId.Value, id, ct);
        if (!canManageMaster && !hasProjectScope) return NotFound();
        var canSeeAll = hasProjectScope;
        req.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, req.RowVersion);
        try
        {
            var updated = await svc.UpdatePaymentScheduleAsync(id, req, userId.Value, canSeeAll, ct);
            if (updated is null) return NotFound();
            audit.Log(new AuditEvent
            {
                Action = "contract.milestone.schedule",
                ResourceType = EntityTypes.Contract,
                ResourceId = id.ToString(),
                Message = $"Contract #{id} payment schedule updated.",
            });
            CrmConcurrency.SetResponseEntityTag(Response, updated.RowVersion);
            return Ok(updated);
        }
        catch (ContractValidationException ex)
        {
            return BadRequest(new { code = ex.Code, message = ex.Message });
        }
    }

    // -------- appendices (VO) --------

    [HttpGet("{id:int}/appendices")]
    [RequirePermission("crm.contracts", "view")]
    public async Task<ActionResult<List<ContractAppendixResponse>>> ListAppendices(int id, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();

        var canSeeAll = await CanReadContractAcrossOwnersAsync(userId.Value, id, ct);
        var rows = await voSvc.ListAsync(id, userId.Value, canSeeAll, ct);
        return rows == null ? NotFound() : Ok(rows);
    }

    [HttpPost("{id:int}/appendices")]
    [RequirePermission("crm.contracts", "manage")]
    [Idempotency("crm.contracts.appendices.create")]
    public async Task<ActionResult<ContractAppendixResponse>> CreateAppendix(
        int id, [FromBody] UpsertContractAppendixRequest req, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();

        var canSeeAll = await permissions.HasAsync(userId.Value, "crm.contracts.view.all", ct);
        try
        {
            var created = await voSvc.CreateAsync(id, req, userId.Value, canSeeAll, ct);
            if (created == null) return NotFound();

            audit.Log(new AuditEvent
            {
                Action = "contract.vo.create",
                ResourceType = EntityTypes.Contract,
                ResourceId = id.ToString(),
                Message = $"Contract #{id} VO#{created.VoNumber} created.",
                NewValue = created,
            });
            return CreatedAtAction(nameof(ListAppendices), new { id }, created);
        }
        catch (ContractValidationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPut("{id:int}/appendices/{voId:int}")]
    [RequirePermission("crm.contracts", "manage")]
    [Idempotency("crm.contracts.appendices.update")]
    public async Task<ActionResult<ContractAppendixResponse>> UpdateAppendix(
        int id, int voId, [FromBody] UpsertContractAppendixRequest req, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();

        var canSeeAll = await permissions.HasAsync(userId.Value, "crm.contracts.view.all", ct);
        try
        {
            var updated = await voSvc.UpdateAsync(id, voId, req, userId.Value, canSeeAll, ct);
            if (updated == null) return NotFound();
            audit.Log(new AuditEvent
            {
                Action = "contract.vo.update",
                ResourceType = EntityTypes.Contract,
                ResourceId = id.ToString(),
                Message = $"Contract #{id} VO#{updated.VoNumber} updated.",
                NewValue = updated,
            });
            return Ok(updated);
        }
        catch (ContractValidationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPost("{id:int}/appendices/{voId:int}/submit")]
    [RequirePermission("crm.contracts", "manage")]
    [Idempotency("crm.contracts.appendices.submit")]
    public async Task<ActionResult<ContractAppendixResponse>> SubmitAppendix(int id, int voId, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();

        var canSeeAll = await permissions.HasAsync(userId.Value, "crm.contracts.view.all", ct);
        try
        {
            var updated = await voSvc.SubmitAsync(id, voId, userId.Value, canSeeAll, ct);
            if (updated == null) return NotFound();
            audit.Log(new AuditEvent
            {
                Action = "contract.vo.submit",
                ResourceType = EntityTypes.Contract,
                ResourceId = id.ToString(),
                Message = $"Contract #{id} VO#{updated.VoNumber} submitted for approval.",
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
        catch (ContractValidationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPost("{id:int}/appendices/{voId:int}/approve")]
    [RequirePermission("crm.contracts", "view.all")]
    [Idempotency("crm.contracts.appendices.approve")]
    [DelegableDecision(PendingApprovalSources.ContractAppendix)]
    public async Task<ActionResult<ContractAppendixResponse>> ApproveAppendix(
        int id, int voId, [FromBody] ContractAppendixDecisionRequest? req, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();

        try
        {
            // Approvers implicitly see all rows via the manager permission.
            var updated = await delegations.DecideAsync(userId.Value, PendingApprovalSources.ContractAppendix, voId, ApprovalDelegationActions.Approve,
                actor => voSvc.ApproveAsync(id, voId, req?.Note, actor, canSeeAll: true, ct, userId.Value), ct);
            if (updated == null) return NotFound();
            audit.Log(new AuditEvent
            {
                Action = "contract.vo.approve",
                ResourceType = EntityTypes.Contract,
                ResourceId = id.ToString(),
                Message = $"Contract #{id} VO#{updated.VoNumber} approved ({updated.ValueDelta:N0}).",
            });
            return Ok(updated);
        }
        catch (ContractValidationException ex)
        {
            return BadRequest(new { code = ex.Code, message = ex.Message });
        }
    }

    [HttpPost("{id:int}/appendices/{voId:int}/reject")]
    [RequirePermission("crm.contracts", "view.all")]
    [Idempotency("crm.contracts.appendices.reject")]
    [DelegableDecision(PendingApprovalSources.ContractAppendix)]
    public async Task<ActionResult<ContractAppendixResponse>> RejectAppendix(
        int id, int voId, [FromBody] ContractAppendixDecisionRequest req, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();

        try
        {
            var updated = await delegations.DecideAsync(userId.Value, PendingApprovalSources.ContractAppendix, voId, ApprovalDelegationActions.Reject,
                actor => voSvc.RejectAsync(id, voId, req?.Note, actor, canSeeAll: true, ct, userId.Value), ct);
            if (updated == null) return NotFound();
            audit.Log(new AuditEvent
            {
                Action = "contract.vo.reject",
                ResourceType = EntityTypes.Contract,
                ResourceId = id.ToString(),
                Message = $"Contract #{id} VO#{updated.VoNumber} rejected.",
            });
            return Ok(updated);
        }
        catch (ContractValidationException ex)
        {
            return BadRequest(new { code = ex.Code, message = ex.Message });
        }
    }

    [HttpPost("{id:int}/appendices/{voId:int}/archive")]
    [RequirePermission("crm.contracts", "appendix-archive")]
    public async Task<IActionResult> ArchiveAppendix(int id, int voId, [FromBody] ArchiveContractAppendixRequest request, CancellationToken ct)
    {
        if (GetUserId() is not { } userId) return Unauthorized();
        var canSeeAll = await permissions.HasAsync(userId, "crm.contracts.view.all", ct);
        return await voSvc.ArchiveAsync(id, voId, request.Reason, userId, canSeeAll, ct) ? NoContent() : NotFound();
    }

    [HttpPost("{id:int}/appendices/{voId:int}/restore")]
    [RequirePermission("crm.contracts", "appendix-restore")]
    public async Task<ActionResult<ContractAppendixResponse>> RestoreAppendix(int id, int voId, CancellationToken ct)
    {
        if (GetUserId() is not { } userId) return Unauthorized();
        var canSeeAll = await permissions.HasAsync(userId, "crm.contracts.view.all", ct);
        var restored = await voSvc.RestoreAsync(id, voId, userId, canSeeAll, ct);
        return restored is null ? NotFound() : Ok(restored);
    }

    [HttpGet("{id:int}/appendices/{voId:int}/deletion-impact")]
    [RequirePermission("crm.contracts", "appendix-purge")]
    public async Task<ActionResult<DeletionImpactResponse>> AppendixDeletionImpact(int id, int voId, CancellationToken ct)
    {
        if (GetUserId() is not { } userId) return Unauthorized();
        var canSeeAll = await permissions.HasAsync(userId, "crm.contracts.view.all", ct);
        var impact = await voSvc.GetDeletionImpactAsync(id, voId, userId, canSeeAll, ct);
        return impact is null ? NotFound() : Ok(impact);
    }

    [HttpDelete("{id:int}/appendices/{voId:int}")]
    [RequirePermission("crm.contracts", "appendix-purge")]
    public async Task<IActionResult> PurgeAppendix(int id, int voId, [FromBody] ConfirmDeletionRequest request, CancellationToken ct)
    {
        if (GetUserId() is not { } userId) return Unauthorized();
        var canSeeAll = await permissions.HasAsync(userId, "crm.contracts.view.all", ct);
        return await voSvc.PurgeAsync(id, voId, request, userId, canSeeAll, ct) ? NoContent() : NotFound();
    }

    /// <summary>Upload a single VO attachment. Returns the host-relative
    /// storage path; the FE feeds that into the VO create/update JSON call.</summary>
    [HttpPost("{id:int}/appendices/files")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(ProjectDocumentStorageService.ContractMultipartBodyLengthLimit)]
    [RequestFormLimits(MultipartBodyLengthLimit = ProjectDocumentStorageService.ContractMaxFileSize)]
    [RequirePermission("crm.contracts", "manage")]
    public async Task<IActionResult> UploadAppendixFile(int id, [FromForm] IFormFile? file, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();

        var canSeeAll = await permissions.HasAsync(userId.Value, "crm.contracts.view.all", ct);
        var owns = await ContractExistsForCallerAsync(id, userId.Value, canSeeAll, ct);
        if (!owns) return NotFound();

        var stored = await StoreUploadedFileAsync(file, "vo", ct);
        return stored.Result ?? Ok(stored.Payload);
    }

    // -------- attachments --------

    [HttpGet("{id:int}/attachments")]
    [RequirePermission("crm.contracts", "view")]
    public async Task<ActionResult<List<ContractAttachmentResponse>>> ListAttachments(int id, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();

        var canSeeAll = await CanReadContractAcrossOwnersAsync(userId.Value, id, ct);
        var rows = await attSvc.ListAsync(id, userId.Value, canSeeAll, ct);
        return rows == null ? NotFound() : Ok(rows);
    }

    [HttpGet("{id:int}/attachments/{attachmentId:int}/content")]
    [RequirePermission("crm.contracts", "view")]
    public async Task<IActionResult> GetAttachmentContent(int id, int attachmentId, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();

        var canSeeAll = await CanReadContractAcrossOwnersAsync(userId.Value, id, ct);
        var content = await attSvc.GetContentAsync(id, attachmentId, userId.Value, canSeeAll, ct);
        return content is null
            ? NotFound()
            : PhysicalFile(content.FullPath, content.ContentType, content.OriginalFileName, enableRangeProcessing: true);
    }

    [HttpGet("{id:int}/appendices/files/{fileName}/content")]
    [RequirePermission("crm.contracts", "view")]
    public async Task<IActionResult> GetAppendixFileContent(int id, string fileName, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        var safeFileName = Path.GetFileName(fileName);
        if (!string.Equals(safeFileName, fileName, StringComparison.Ordinal)) return NotFound();
        var managedPath = $"/files/{StorageSubfolder}/{safeFileName}";
        var canSeeAll = await CanReadContractAcrossOwnersAsync(userId.Value, id, ct);
        var appendices = await voSvc.ListAsync(id, userId.Value, canSeeAll, ct);
        if (appendices?.Any(appendix => appendix.Files.Any(file => file.FilePath == managedPath)) != true) return NotFound();
        var fullPath = Path.Combine(env.ContentRootPath, "wwwroot", "files", StorageSubfolder, safeFileName);
        return System.IO.File.Exists(fullPath)
            ? PhysicalFile(fullPath, "application/octet-stream", safeFileName, enableRangeProcessing: true)
            : NotFound();
    }

    /// <summary>
    /// Upload + register a single attachment in one multipart call. The
    /// file kind and optional label ride on the form body.
    /// </summary>
    [HttpPost("{id:int}/attachments")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(ProjectDocumentStorageService.ContractMultipartBodyLengthLimit)]
    [RequestFormLimits(MultipartBodyLengthLimit = ProjectDocumentStorageService.ContractMaxFileSize)]
    [RequirePermission("crm.contracts", "manage", AlternativeCode = ContractDraftAccess.DownstreamPermission)]
    public async Task<ActionResult<ContractAttachmentResponse>> UploadAttachment(
        int id,
        [FromForm] IFormFile? file,
        [FromForm] ContractAttachmentKind? kind,
        [FromForm] string? label,
        CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        var downstreamOnly = !await permissions.HasAsync(userId.Value, ContractDraftAccess.ManagePermission, ct);

        var canSeeAll = await permissions.HasAsync(userId.Value, "crm.contracts.view.all", ct);
        var owns = downstreamOnly
            ? await OwnsDownstreamContractAsync(id, userId.Value, ct)
            : await ContractExistsForCallerAsync(id, userId.Value, canSeeAll, ct);
        if (!owns) return NotFound();

        var stored = await StoreUploadedFileAsync(file, "att", ct);
        if (stored.Result is BadRequestObjectResult bad) return bad;
        if (stored.Payload == null) return BadRequest(new { message = "Không upload được file." });

        ContractAttachmentResponse? created;
        try
        {
            created = await attSvc.CreateAsync(id, new CreateContractAttachmentRequest
            {
                Kind = kind ?? ContractAttachmentKind.Supporting,
                FilePath = stored.Payload!.filePath,
                OriginalFileName = stored.Payload.originalFileName,
                FileSize = stored.Payload.fileSize,
                ContentType = stored.Payload.contentType,
                Label = label,
            }, userId.Value, canSeeAll, ct, downstreamOnly);
        }
        catch
        {
            DeleteUploadedFile(stored.Payload.filePath);
            throw;
        }
        // ContractExistsForCallerAsync above already verified the caller
        // may write to this contract, so CreateAsync should never return
        // null here — but be defensive so a race between the ownership
        // check and the row disappearing doesn't 500.
        if (created == null)
        {
            DeleteUploadedFile(stored.Payload.filePath);
            return NotFound();
        }

        audit.Log(new AuditEvent
        {
            Action = "contract.attachment.create",
            ResourceType = EntityTypes.Contract,
            ResourceId = id.ToString(),
            Message = $"Contract #{id} attachment ({created.Kind}) uploaded — {stored.Payload.originalFileName}.",
        });

        return CreatedAtAction(nameof(ListAttachments), new { id }, created);
    }

    [HttpDelete("{id:int}/attachments/{attachmentId:int}")]
    [RequirePermission("crm.contracts", "manage")]
    public async Task<IActionResult> DeleteAttachment(int id, int attachmentId, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();

        var canSeeAll = await permissions.HasAsync(userId.Value, "crm.contracts.view.all", ct);
        bool removed;
        try
        {
            removed = await attSvc.DeleteAsync(id, attachmentId, userId.Value, canSeeAll, ct);
        }
        catch (ContractValidationException ex)
        {
            return BadRequest(new { code = ex.Code, message = ex.Message });
        }
        if (!removed) return NotFound();

        audit.Log(new AuditEvent
        {
            Action = "contract.attachment.delete",
            ResourceType = EntityTypes.Contract,
            ResourceId = id.ToString(),
            Message = $"Contract #{id} attachment #{attachmentId} deleted.",
        });
        return NoContent();
    }

    // -------- customer care --------

    [HttpGet("{id:int}/reminders")]
    [RequirePermission("crm.contracts", "view")]
    public async Task<IActionResult> Reminders(int id, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        if (await svc.GetAsync(id, userId.Value, await CanReadContractAcrossOwnersAsync(userId.Value, id, ct), ct) is null)
            return NotFound();
        return Ok(await reminders.ListAsync(id, ct));
    }

    [HttpPost("{id:int}/reminders/preview")]
    [RequirePermission("crm.contracts", "manage")]
    public async Task<IActionResult> PreviewReminder(int id, ContractReminderPreviewRequest request, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        try
        {
            var result = await reminders.PreviewAsync(id, request, userId.Value,
                await permissions.HasAsync(userId.Value, "crm.contracts.view.all", ct), ct);
            return result is null ? NotFound() : Ok(result);
        }
        catch (ArgumentException error) { return BadRequest(new { message = error.Message }); }
    }

    [HttpPost("{id:int}/reminders")]
    [RequirePermission("crm.contracts", "manage")]
    public async Task<IActionResult> ScheduleReminder(int id, ScheduleContractReminderRequest request, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        try
        {
            var result = await reminders.ScheduleAsync(id, request.PreviewToken, userId.Value,
                await permissions.HasAsync(userId.Value, "crm.contracts.view.all", ct), ct);
            if (result is null) return NotFound();
            audit.Log(new AuditEvent
            {
                Action = "contract.reminder.schedule",
                ResourceType = EntityTypes.Contract,
                ResourceId = id.ToString(),
                Message = $"Reminder #{result.Id} scheduled."
            });
            return Ok(result);
        }
        catch (ArgumentException error) { return BadRequest(new { message = error.Message }); }
    }

    [HttpPost("{id:int}/reminders/{reminderId:int}/cancel")]
    [RequirePermission("crm.contracts", "manage")]
    public async Task<IActionResult> CancelReminder(int id, int reminderId, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        try
        {
            if (!await reminders.CancelAsync(id, reminderId, userId.Value,
                await permissions.HasAsync(userId.Value, "crm.contracts.view.all", ct), ct)) return NotFound();
            audit.Log(new AuditEvent
            {
                Action = "contract.reminder.cancel",
                ResourceType = EntityTypes.Contract,
                ResourceId = id.ToString(),
                Message = $"Reminder #{reminderId} cancelled."
            });
            return NoContent();
        }
        catch (ArgumentException error) { return BadRequest(new { message = error.Message }); }
    }

    [HttpGet("{id:int}/care-activities")]
    [RequirePermission("crm.contracts", "view")]
    public async Task<ActionResult<ContractCareActivityListResponse>> CareActivities(
        int id, [FromQuery] int page = 1, [FromQuery] int pageSize = 20, CancellationToken ct = default)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        var contract = await svc.GetAsync(id, userId.Value,
            await CanReadContractAcrossOwnersAsync(userId.Value, id, ct), ct);
        if (contract is null) return NotFound();
        if (contract.Direction != ContractDirection.Upstream) return BadRequest(new { message = "Customer care requires an Upstream contract." });
        return Ok(await careActivities.ListAsync(id, page, pageSize, ct));
    }

    [HttpPost("{id:int}/care-activities")]
    [RequirePermission("crm.contracts", "manage")]
    [Idempotency("crm.contracts.care.create", typeof(ContractCareIdempotencyGuard), requireKey: true)]
    public async Task<ActionResult<ContractCareActivityResponse>> AddCareActivity(
        int id, [FromBody] ContractCareActivityRequest request, CancellationToken ct = default)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        // Contract writes retain owner / CRM manager scope; project read access
        // and Finance portfolio permissions never grant customer-care writes.
        var canSeeAll = await permissions.HasAsync(userId.Value, "crm.contracts.view.all", ct);
        var contract = await svc.GetAsync(id, userId.Value,
            canSeeAll, ct);
        if (contract is null) return NotFound();
        if (contract.Direction != ContractDirection.Upstream) return BadRequest(new { message = "Customer care requires an Upstream contract." });
        ContractCareActivityResponse? activity;
        try
        {
            activity = await careActivities.AddAsync(id, request, userId.Value, canSeeAll, ct);
        }
        catch (ArgumentException error)
        {
            return BadRequest(new { message = error.Message });
        }
        if (activity is null) return NotFound();
        audit.Log(new AuditEvent
        {
            Action = "contract.care.create",
            ResourceType = EntityTypes.Contract,
            ResourceId = id.ToString(),
            Message = $"Customer-care activity #{activity.Id} ({activity.Type}) recorded.",
        });
        return StatusCode(StatusCodes.Status201Created, activity);
    }

    // -------- timeline --------

    [HttpGet("{id:int}/timeline")]
    [RequirePermission("crm.contracts", "view")]
    public async Task<ActionResult<List<ContractTimelineEvent>>> Timeline(
        int id, [FromQuery] int limit = 100, CancellationToken ct = default)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();

        var canSeeAll = await CanReadContractAcrossOwnersAsync(userId.Value, id, ct);
        var owns = await ContractExistsForCallerAsync(id, userId.Value, canSeeAll, ct);
        if (!owns) return NotFound();

        if (limit < 1) limit = 1;
        if (limit > 500) limit = 500;

        var rows = await db.AuditLogs
            .AsNoTracking()
            .Where(a => a.ResourceType == EntityTypes.Contract && a.ResourceId == id.ToString())
            .OrderByDescending(a => a.CreatedAt)
            .Take(limit)
            .Select(a => new
            {
                a.Id,
                a.CreatedAt,
                a.Action,
                a.Message,
                a.ActorUserId,
                UserName = a.ActorUserId != null
                    ? db.Users.Where(u => u.Id == a.ActorUserId).Select(u => u.FullName).FirstOrDefault()
                    : null,
            })
            .ToListAsync(ct);

        var events = rows.Select(a => new ContractTimelineEvent
        {
            Id = a.Id,
            OccurredAt = a.CreatedAt,
            Action = a.Action,
            Message = a.Message,
            UserId = a.ActorUserId,
            UserName = a.UserName,
        }).ToList();

        return Ok(events);
    }

    // -------- upload helpers --------

    private record UploadedPayload(string filePath, string originalFileName, long fileSize, string contentType);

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
        var maxFileSizeMb = (await db.SiteSettings.AsNoTracking()
            .Select(settings => (int?)settings.ContractMaxFileSizeMb)
            .FirstOrDefaultAsync(ct)) ?? SiteSettings.DefaultContractMaxFileSizeMb;
        if (file.Length > (long)maxFileSizeMb * 1024 * 1024)
        {
            return new StoredFile { Result = BadRequest(new { message = $"Tệp vượt quá {maxFileSizeMb:#,##0} MB. Hãy chọn tệp nhỏ hơn rồi thử lại." }) };
        }
        var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(extension) || !AllowedExtensions.Contains(extension))
        {
            return new StoredFile { Result = BadRequest(new { message = "Định dạng file không được hỗ trợ (PDF/DOC/DOCX/XLS/XLSX/PNG/JPG)." }) };
        }

        var uploadDir = Path.Combine(env.ContentRootPath, "wwwroot", "files", StorageSubfolder);
        Directory.CreateDirectory(uploadDir);
        var storedName = $"{kindTag}-{Guid.NewGuid():N}{extension}";
        var storedPath = Path.Combine(uploadDir, storedName);
        await using (var stream = new FileStream(storedPath, FileMode.Create))
        {
            await file.CopyToAsync(stream, ct);
        }
        return new StoredFile
        {
            Payload = new UploadedPayload(
                $"/files/{StorageSubfolder}/{storedName}",
                file.FileName,
                file.Length,
                string.IsNullOrWhiteSpace(file.ContentType) ? "application/octet-stream" : file.ContentType),
        };
    }

    private Task<bool> CanListAcrossOwnersAsync(
        int userId,
        ContractDirection? direction,
        CancellationToken ct) =>
        ContractAccess.CanListAcrossOwnersAsync(permissions, userId, direction, ct);

    /// <summary>
    /// Owners see only their own contracts. A user who does not own the rows
    /// still needs the contract context of a project they work on: the
    /// procurement officer attaches the signed upstream contract when creating
    /// an execution BOQ, and the project team reads the Upstream/Downstream
    /// contract of that project. When the caller asks for one specific project
    /// and can view that project, widen the read to that project only — the
    /// requested <c>operationalProjectId</c> filter keeps rows of other
    /// projects, and rows without a project, out of the result.
    /// </summary>
    private async Task<bool> WidenToRequestedProjectAsync(
        int userId,
        int? operationalProjectId,
        bool canSeeAll,
        CancellationToken ct)
    {
        if (canSeeAll || operationalProjectId is not > 0) return canSeeAll;
        return await projectAccess.CanViewOperationalProjectAsync(userId, operationalProjectId.Value, ct);
    }

    private Task<bool> CanReadContractAcrossOwnersAsync(
        int userId,
        int contractId,
        CancellationToken ct,
        bool includeReviewers = true) =>
        projectAccess.CanReadContractAcrossOwnersAsync(userId, contractId, ct, includeReviewers);

    private Task<bool> OwnsDownstreamContractAsync(int id, int userId, CancellationToken ct) =>
        db.Contracts.AnyAsync(contract => contract.Id == id && contract.OwnerUserId == userId &&
            contract.Direction == ContractDirection.Downstream, ct);

    private async Task<bool> ContractExistsForCallerAsync(int contractId, int callerUserId, bool canSeeAll, CancellationToken ct)
    {
        var contract = await db.Contracts.AsNoTracking().FirstOrDefaultAsync(c => c.Id == contractId, ct);
        if (contract == null) return false;
        if (!canSeeAll && contract.OwnerUserId != callerUserId) return false;
        return true;
    }

    private void DeleteUploadedFile(string filePath)
    {
        var fileName = Path.GetFileName(filePath);
        if (!string.Equals(filePath, $"/files/{StorageSubfolder}/{fileName}", StringComparison.Ordinal)) return;
        var fullPath = Path.Combine(env.ContentRootPath, "wwwroot", "files", StorageSubfolder, fileName);
        if (System.IO.File.Exists(fullPath)) System.IO.File.Delete(fullPath);
    }

    private int? GetUserId()
    {
        var principal = HttpContext?.User;
        if (principal == null) return null;
        var value = principal.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? principal.FindFirstValue("uid");
        return int.TryParse(value, out var uid) ? uid : null;
    }

    private IActionResult AcceptedOperation(HardDeleteOperationResult result)
    {
        Response.Headers.Location = Url.Action(nameof(HardDeleteOperationsController.GetStatus),
            "HardDeleteOperations", new { operationId = result.OperationId })!;
        return StatusCode(StatusCodes.Status202Accepted, result);
    }
}
