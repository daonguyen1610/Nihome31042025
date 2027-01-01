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
/// CRM Quote (báo giá) endpoints — list/detail, CRUD, and dedicated
/// workflow actions. Owner scoping mirrors <c>OpportunitiesController</c>:
/// <c>crm.quotes.view.all</c> unlocks cross-owner view/edit; without it,
/// callers see + mutate only quotes they own.
/// </summary>
[ApiController]
[Route("api/quotes")]
[Route("api/v1/quotes")]
[Authorize]
public class QuotesController(
    IQuoteService svc,
    IQuoteDocumentService documentSvc,
    QuoteApprovalEmailService approvalEmails,
    IPermissionService permissions,
    IAuditLogger audit,
    SiteSettingsService settings,
    IApprovalDelegationService delegations) : ControllerBase
{
    [HttpGet]
    [RequirePermission("crm.quotes", "view")]
    public async Task<ActionResult<QuoteListResponse>> List(
        [FromQuery] QuoteStatus? status,
        [FromQuery] int? opportunityId,
        [FromQuery] int? customerId,
        [FromQuery] int? ownerUserId,
        [FromQuery] DateTime? createdFrom,
        [FromQuery] DateTime? createdTo,
        [FromQuery] decimal? minValue,
        [FromQuery] decimal? maxValue,
        [FromQuery] string? search,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] bool archived = false,
        CancellationToken ct = default)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();

        var canSeeAll = await permissions.HasAsync(userId.Value, "crm.quotes.view.all", ct);
        var result = await svc.ListAsync(userId.Value, canSeeAll, status, opportunityId, customerId,
            ownerUserId, createdFrom, createdTo, minValue, maxValue, search, page, pageSize, archived, ct);
        return Ok(result);
    }

    [HttpGet("{id:int}")]
    [RequirePermission("crm.quotes", "view")]
    public async Task<ActionResult<QuoteResponse>> Get(int id, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();

        var canSeeAll = await CanReadAnyOwnerAsync(userId.Value, id, ct);
        var found = await svc.GetAsync(id, userId.Value, canSeeAll, ct);
        if (found is null) return NotFound();
        CrmConcurrency.SetResponseEntityTag(Response, found.RowVersion);
        return Ok(found);
    }

    [HttpGet("{id:int}/project-boq")]
    [RequirePermission("crm.quotes", "view")]
    public async Task<ActionResult<QuoteProjectBoqLookupResponse>> ProjectBoq(int id, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        var canSeeAll = await CanReadAnyOwnerAsync(userId.Value, id, ct);
        var found = await svc.GetProjectBoqAsync(id, userId.Value, canSeeAll, ct);
        return found is null ? NotFound() : Ok(found);
    }

    [HttpGet("{id:int}/versions")]
    [RequirePermission("crm.quotes", "view")]
    public async Task<ActionResult<QuoteVersionsResponse>> Versions(int id, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        var canSeeAll = await CanReadAnyOwnerAsync(userId.Value, id, ct);
        var found = await svc.GetVersionsAsync(id, userId.Value, canSeeAll, ct);
        return found is null ? NotFound() : Ok(found);
    }

    [HttpGet("{id:int}/export.xlsx")]
    [RequirePermission("crm.quotes", "view")]
    public async Task<IActionResult> ExportSpreadsheet(
        int id, [FromQuery] string lang = "vi", CancellationToken ct = default)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        var canSeeAll = await CanReadAnyOwnerAsync(userId.Value, id, ct);
        try
        {
            var workbook = await svc.ExportSpreadsheetAsync(id, userId.Value, canSeeAll, lang, ct);
            return workbook is null
                ? NotFound()
                : File(workbook, QuoteSpreadsheetService.ContentType, $"quote-{id}.xlsx");
        }
        catch (QuoteOperationException ex)
        {
            return LogAndBadRequest("quote.export-xlsx", ex, id).Result!;
        }
    }

    [HttpGet("{id:int}/documents")]
    [RequirePermission("crm.quotes", "view")]
    public async Task<ActionResult<List<QuoteDocumentResponse>>> ListDocuments(int id, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();

        var canSeeAll = await CanReadAnyOwnerAsync(userId.Value, id, ct);
        var documents = await documentSvc.ListAsync(id, userId.Value, canSeeAll, ct);
        return documents is null ? NotFound() : Ok(documents);
    }

    [HttpGet("{id:int}/documents/{documentId:int}/content")]
    [RequirePermission("crm.quotes", "view")]
    public async Task<IActionResult> GetDocumentContent(int id, int documentId, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();

        var canSeeAll = await CanReadAnyOwnerAsync(userId.Value, id, ct);
        var document = await documentSvc.GetContentAsync(id, documentId, userId.Value, canSeeAll, ct);
        return document is null
            ? NotFound()
            : PhysicalFile(
                document.FullPath,
                document.ContentType,
                enableRangeProcessing: true);
    }

    [HttpPost("{id:int}/documents")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(ProjectDocumentStorageService.MultipartBodyLengthLimit)]
    [RequestFormLimits(MultipartBodyLengthLimit = ProjectDocumentStorageService.MaxFileSize)]
    [RequirePermission("crm.quotes", "manage")]
    public async Task<ActionResult<QuoteDocumentResponse>> UploadDocument(
        int id,
        [FromForm] IFormFile? file,
        [FromForm] string? label,
        CancellationToken ct,
        [FromForm] bool isMain = false)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();

        // The per-file limit is an administrator setting, not a fixed size.
        if (file is not null && file.Length > 0 &&
            BusinessFileRules.Problem(file, await settings.GetUploadLimitMbAsync(UploadLimitKind.Quotes, ct)) is { } problem)
            return BadRequest(new { message = problem });
        var canSeeAll = await permissions.HasAsync(userId.Value, "crm.quotes.view.all", ct);
        try
        {
            var rowVersion = isMain
                ? CrmConcurrency.ResolveRequiredRequestToken(Request, null)
                : CrmConcurrency.ResolveRequestToken(Request, null);
            var document = await documentSvc.UploadAsync(id, file, label, userId.Value, canSeeAll, ct, isMain, rowVersion);
            if (document is null) return NotFound();
            audit.Log(new AuditEvent
            {
                Action = "quote.document.upload",
                ResourceType = EntityTypes.QuoteDocument,
                ResourceId = document.Id.ToString(),
                Message = $"Document {document.OriginalFileName} uploaded for quote #{id}.",
                NewValue = document,
            });
            return Created($"/api/quotes/{id}/documents/{document.Id}", document);
        }
        catch (QuoteDocumentException ex)
        {
            return DocumentError(ex);
        }
    }

    [HttpDelete("{id:int}/documents/{documentId:int}")]
    [RequirePermission("crm.quotes", "manage")]
    public async Task<IActionResult> DeleteDocument(int id, int documentId, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();

        var canSeeAll = await permissions.HasAsync(userId.Value, "crm.quotes.view.all", ct);
        try
        {
            var rowVersion = CrmConcurrency.ResolveRequestToken(Request, null);
            var removed = await documentSvc.DeleteAsync(id, documentId, userId.Value, canSeeAll, ct, rowVersion);
            if (!removed) return NotFound();
            audit.Log(new AuditEvent
            {
                Action = "quote.document.delete",
                ResourceType = EntityTypes.QuoteDocument,
                ResourceId = documentId.ToString(),
                Message = $"Document #{documentId} deleted from quote #{id}.",
            });
            return NoContent();
        }
        catch (QuoteDocumentException ex)
        {
            return DocumentError(ex);
        }
    }

    private ObjectResult DocumentError(QuoteDocumentException ex) =>
        StatusCode(ex.Status, new { message = ex.Message, code = ex.Code, field = ex.Field });

    [HttpGet("creation-options")]
    [RequirePermission("crm.quotes", "manage")]
    public async Task<ActionResult<QuoteCreationOptions>> GetCreationOptions(
        [FromQuery] int? customerId, [FromQuery] int? projectId, [FromQuery] int? opportunityId,
        [FromQuery] string? search, [FromQuery] QuoteMethod? method,
        [FromServices] OpportunityAssessmentService assessments, [FromServices] IProjectAccessService projectAccess,
        CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is not int caller) return Unauthorized();
        var canSeeAll = await permissions.HasAsync(caller, "crm.quotes.view.all", ct);
        var canViewCustomers = await permissions.HasAsync(caller, "crm.customers.view", ct);
        var canSeeAllCustomers = await permissions.HasAsync(caller, "crm.customers.view.all", ct);
        var canViewOpportunities = await permissions.HasAsync(caller, "crm.opportunities.view", ct);
        var canManageOpportunities = await permissions.HasAsync(caller, "crm.opportunities.manage", ct);
        return Ok(await svc.GetCreationOptionsAsync(caller, canSeeAll, canViewCustomers, canSeeAllCustomers,
            canManageOpportunities, customerId, projectId, opportunityId,
            async (id, owner) => canViewOpportunities &&
                (owner == caller || await assessments.CanReadAcrossOwnersAsync(caller, id, projectAccess, ct)),
            search, ct, method, projectAccess, canViewOpportunities,
            canViewOpportunities && await permissions.HasAsync(caller, "crm.opportunities.view.all", ct)));
    }

    [HttpPost]
    [Consumes("application/json")]
    [RequirePermission("crm.quotes", "manage")]
    [Idempotency("crm.quotes.create")]
    public async Task<ActionResult<QuoteResponse>> Create([FromBody] CreateQuoteRequest request, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        try
        {
            var canManage = await permissions.HasAsync(userId.Value, "crm.quotes.manage", ct);
            var canSeeAll = await permissions.HasAsync(userId.Value, "crm.quotes.view.all", ct);
            var canOverrideRate = await permissions.HasAsync(userId.Value, "crm.quotes.rate-override", ct);
            var response = await svc.CreateAsync(request, userId.Value, canManage, ct, canSeeAll, canOverrideRate);
            audit.Log(new AuditEvent
            {
                Action = "quote.create",
                ResourceType = EntityTypes.Quote,
                ResourceId = response.Id.ToString(),
                Message = $"Quote #{response.Id} ({response.Code}) created.",
                NewValue = response,
            });
            CrmConcurrency.SetResponseEntityTag(Response, response.RowVersion);
            return CreatedAtAction(nameof(Get), new { id = response.Id }, response);
        }
        catch (QuoteOperationException ex)
        {
            return LogAndBadRequest("quote.create", ex);
        }
    }

    [HttpPost]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(ProjectDocumentStorageService.MultipartBodyLengthLimit)]
    [RequestFormLimits(MultipartBodyLengthLimit = ProjectDocumentStorageService.MaxFileSize)]
    [RequirePermission("crm.quotes", "manage")]
    [Idempotency("crm.quotes.create-file", requireKey: true)]
    public async Task<ActionResult<QuoteResponse>> CreateFile([FromForm] CreateFileQuoteRequest request,
        [FromServices] OpportunityAssessmentService assessments, [FromServices] IProjectAccessService projectAccess,
        CancellationToken ct)
    {
        if (GetUserId() is not int caller) return Unauthorized();
        if (request.File is { Length: > 0 } file &&
            BusinessFileRules.Problem(file, await settings.GetUploadLimitMbAsync(UploadLimitKind.Quotes, ct)) is { } problem)
            return BadRequest(new { message = problem });
        var canViewCustomers = await permissions.HasAsync(caller, "crm.customers.view", ct);
        var canSeeAllCustomers = await permissions.HasAsync(caller, "crm.customers.view.all", ct);
        var canViewOpportunities = await permissions.HasAsync(caller, "crm.opportunities.view", ct);
        try
        {
            var response = await svc.CreateFileAsync(request, caller, canViewCustomers, canSeeAllCustomers,
                async (id, owner) => canViewOpportunities &&
                    (owner == caller || await assessments.CanReadAcrossOwnersAsync(caller, id, projectAccess, ct)),
                projectAccess, documentSvc, ct);
            audit.Log(new AuditEvent
            {
                Action = "quote.create",
                ResourceType = EntityTypes.Quote,
                ResourceId = response.Id.ToString(),
                Message = $"Quote #{response.Id} ({response.Code}) created.",
                NewValue = response,
            });
            CrmConcurrency.SetResponseEntityTag(Response, response.RowVersion);
            return CreatedAtAction(nameof(Get), new { id = response.Id }, response);
        }
        catch (QuoteOperationException ex)
        {
            return LogAndBadRequest("quote.create", ex);
        }
        catch (QuoteDocumentException ex)
        {
            return DocumentError(ex);
        }
    }

    [HttpPost("{id:int}/link-project")]
    [RequirePermission("crm.quotes", "manage")]
    [RequirePermission("crm.quotes", "link-project")]
    [Idempotency("crm.quotes.link-project")]
    public Task<ActionResult<QuoteResponse>> LinkProject(int id, [FromBody] LinkQuoteProjectRequest request,
        [FromServices] IProjectAccessService projectAccess, CancellationToken ct) =>
        Workflow(id, new QuoteWorkflowRequest { RowVersion = request.RowVersion }, ct, "link-project",
            (userId, canSeeAll) =>
            {
                request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion);
                return svc.LinkProjectAsync(id, request, userId, canSeeAll, projectAccess, documentSvc, ct);
            });

    [HttpPut("{id:int}")]
    [RequirePermission("crm.quotes", "manage")]
    [Idempotency("crm.quotes.update")]
    public async Task<ActionResult<QuoteResponse>> Update(int id, [FromBody] UpdateQuoteRequest request, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        request.RowVersion = CrmConcurrency.ResolveRequestToken(Request, request.RowVersion);
        try
        {
            var canManage = await permissions.HasAsync(userId.Value, "crm.quotes.manage", ct);
            var canSeeAll = await permissions.HasAsync(userId.Value, "crm.quotes.view.all", ct);
            var canOverrideRate = await permissions.HasAsync(userId.Value, "crm.quotes.rate-override", ct);
            var response = await svc.UpdateAsync(id, request, userId.Value, canManage, canSeeAll, ct, canOverrideRate);
            if (response is null) return NotFound();
            audit.Log(new AuditEvent
            {
                Action = "quote.update",
                ResourceType = EntityTypes.Quote,
                ResourceId = id.ToString(),
                Message = $"Quote #{id} updated (V{response.Version}).",
                NewValue = response,
            });
            CrmConcurrency.SetResponseEntityTag(Response, response.RowVersion);
            return Ok(response);
        }
        catch (QuoteOperationException ex)
        {
            return LogAndBadRequest("quote.update", ex, id);
        }
    }

    [HttpPost("{id:int}/submit")]
    [RequirePermission("crm.quotes", "manage")]
    [Idempotency("crm.quotes.submit")]
    public Task<ActionResult<QuoteResponse>> Submit(int id, [FromBody] QuoteWorkflowRequest body, CancellationToken ct) =>
        Workflow(id, body, ct, "submit",
            async (uid, sa) => await svc.SubmitAsync(id, body, uid,
                await permissions.HasAsync(uid, "crm.quotes.manage", ct), sa, ct));

    [HttpGet("{id:int}/approval-candidates")]
    [RequirePermission("crm.quotes", "manage")]
    public async Task<IActionResult> ApprovalCandidates(int id, CancellationToken ct)
    {
        var uid = GetUserId();
        if (uid is null) return Unauthorized();
        var canSeeAll = await permissions.HasAsync(uid.Value, "crm.quotes.view.all", ct);
        var quote = await svc.GetAsync(id, uid.Value, canSeeAll, ct);
        if (quote is null) return NotFound();
        return Ok(await approvalEmails.CandidatesAsync(uid.Value, quote.OwnerUserId, quote.CreatedByUserId, ct));
    }

    /// <summary>
    /// The approval chain this quote will follow when sent now (from Cấu hình → Luồng duyệt),
    /// with who may approve each step.
    /// </summary>
    [HttpGet("{id:int}/approval-chain")]
    [RequirePermission("crm.quotes", "manage")]
    public async Task<IActionResult> ApprovalChain(int id, CancellationToken ct)
    {
        var uid = GetUserId();
        if (uid is null) return Unauthorized();
        var canSeeAll = await permissions.HasAsync(uid.Value, "crm.quotes.view.all", ct);
        var quote = await svc.GetAsync(id, uid.Value, canSeeAll, ct);
        if (quote is null) return NotFound();
        return Ok(await approvalEmails.ChainAsync(uid.Value, quote.OwnerUserId, quote.CreatedByUserId, ct));
    }

    [HttpPost("{id:int}/approval-email-preview")]
    [RequirePermission("crm.quotes", "manage")]
    public async Task<IActionResult> ApprovalEmailPreview(int id, QuoteApprovalPreviewRequest request, CancellationToken ct)
    {
        var uid = GetUserId();
        if (uid is null) return Unauthorized();
        try
        {
            var canSeeAll = await permissions.HasAsync(uid.Value, "crm.quotes.view.all", ct);
            return Ok(await approvalEmails.PreviewAsync(id, request.ChosenApprovers(),
                request.RowVersion, uid.Value, canSeeAll, ct));
        }
        catch (QuoteOperationException error) { return BadRequest(error.ToResponse()); }
        catch (ContractValidationException error) when (ApprovalEmailErrors.BodyOf(error) is { } body) { return BadRequest(body); }
    }

    [HttpPost("{id:int}/approve")]
    [RequirePermission("crm.quotes", "approve")]
    [Idempotency("crm.quotes.approve")]
    [DelegableDecision(PendingApprovalSources.Quote)]
    public Task<ActionResult<QuoteResponse>> Approve(int id, [FromBody] QuoteWorkflowRequest body, CancellationToken ct) =>
        Workflow(id, body, ct, "approve",
            (uid, _) => delegations.DecideAsync(uid, PendingApprovalSources.Quote, id, ApprovalDelegationActions.Approve, async actor =>
                await MayReadAsync(id, actor, ct)
                    ? await svc.ApproveAsync(id, body, actor, await permissions.HasAsync(actor, "crm.quotes.approve", ct), ct, uid)
                    : null, ct));

    /// <summary>Sales takes a waiting quote back to Draft.</summary>
    [HttpPost("{id:int}/withdraw-approval")]
    [RequirePermission("crm.quotes", "manage")]
    [Idempotency("crm.quotes.withdraw-approval")]
    public Task<ActionResult<QuoteResponse>> WithdrawApproval(int id, [FromBody] QuoteWorkflowRequest body, CancellationToken ct) =>
        Workflow(id, body, ct, "withdraw-approval",
            async (uid, sa) => await svc.WithdrawApprovalAsync(id, body, uid,
                await permissions.HasAsync(uid, "crm.quotes.manage", ct), sa, ct));

    [HttpPost("{id:int}/reject-internal")]
    [RequirePermission("crm.quotes", "approve")]
    [Idempotency("crm.quotes.reject-internal")]
    [DelegableDecision(PendingApprovalSources.Quote)]
    public Task<ActionResult<QuoteResponse>> RejectInternal(int id, [FromBody] QuoteWorkflowRequest body, CancellationToken ct) =>
        Workflow(id, body, ct, "reject-internal",
            (uid, _) => delegations.DecideAsync(uid, PendingApprovalSources.Quote, id, ApprovalDelegationActions.Reject, async actor =>
                await MayReadAsync(id, actor, ct)
                    ? await svc.RejectInternalAsync(id, body, actor, await permissions.HasAsync(actor, "crm.quotes.approve", ct), ct, uid)
                    : null, ct));

    [HttpPost("{id:int}/send")]
    [RequirePermission("crm.quotes", "send")]
    [Idempotency("crm.quotes.send")]
    public Task<ActionResult<QuoteResponse>> Send(int id, [FromBody] SendQuoteEmailRequest body, CancellationToken ct) =>
        Workflow(id, body, ct, "send",
            async (uid, sa) => await svc.SendToCustomerAsync(id, body, uid,
                await permissions.HasAsync(uid, "crm.quotes.send", ct), sa,
                await permissions.HasAsync(uid, "crm.quotes.manage", ct), ct));

    [HttpGet("{id:int}/email-preview")]
    [RequirePermission("crm.quotes", "send")]
    public async Task<ActionResult<QuoteEmailPreviewResponse>> EmailPreview(int id, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        try
        {
            var preview = await svc.GetEmailPreviewAsync(id, userId.Value,
                await permissions.HasAsync(userId.Value, "crm.quotes.view.all", ct),
                await permissions.HasAsync(userId.Value, "crm.quotes.manage", ct), ct);
            return preview is null ? NotFound() : Ok(preview);
        }
        catch (QuoteOperationException ex)
        {
            return StatusCode(ex.Status, ex.ToResponse());
        }
    }

    [HttpPost("{id:int}/customer-reject")]
    [RequirePermission("crm.quotes", "manage")]
    [Idempotency("crm.quotes.customer-reject")]
    public Task<ActionResult<QuoteResponse>> CustomerReject(int id, [FromBody] QuoteWorkflowRequest body, CancellationToken ct) =>
        Workflow(id, body, ct, "customer-reject",
            async (uid, sa) => await svc.MarkCustomerRejectedAsync(id, body, uid,
                await permissions.HasAsync(uid, "crm.quotes.manage", ct), sa, ct));

    [HttpPost("{id:int}/cancel")]
    [RequirePermission("crm.quotes", "manage")]
    [Idempotency("crm.quotes.cancel")]
    public Task<ActionResult<QuoteResponse>> Cancel(int id, [FromBody] QuoteWorkflowRequest body, CancellationToken ct) =>
        Workflow(id, body, ct, "cancel",
            async (uid, sa) => await svc.CancelAsync(id, body, uid,
                await permissions.HasAsync(uid, "crm.quotes.manage", ct), sa, ct));

    [HttpPost("{id:int}/extend-validity")]
    [RequirePermission("crm.quotes", "approve")]
    [Idempotency("crm.quotes.extend-validity")]
    public async Task<ActionResult<QuoteResponse>> ExtendValidity(int id, [FromBody] ExtendQuoteValidityRequest body, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        body.RowVersion = CrmConcurrency.ResolveRequestToken(Request, body.RowVersion);
        try
        {
            var canApprove = await permissions.HasAsync(userId.Value, "crm.quotes.approve", ct);
            var response = await svc.ExtendValidityAsync(id, body, userId.Value, canApprove, ct);
            if (response is null) return NotFound();
            audit.Log(new AuditEvent
            {
                Action = "quote.extend-validity",
                ResourceType = EntityTypes.Quote,
                ResourceId = id.ToString(),
                Message = $"Quote #{id} valid-until extended to {body.NewValidUntil:o}.",
                NewValue = response,
            });
            CrmConcurrency.SetResponseEntityTag(Response, response.RowVersion);
            return Ok(response);
        }
        catch (QuoteOperationException ex)
        {
            return LogAndBadRequest("quote.extend-validity", ex, id);
        }
    }

    [HttpPost("{id:int}/archive"), RequirePermission("crm.quotes", "archive"), RequirePermission("crm.quotes", "view")]
    public async Task<IActionResult> Archive(
        int id, ArchiveRecordRequest request, [FromServices] ISalesRecordArchiveService archive, CancellationToken ct)
    {
        if (GetUserId() is not int userId) return Unauthorized();
        return await archive.ArchiveAsync<Quote>(id, userId, request.Reason, ct) ? NoContent() : NotFound();
    }

    [HttpPost("{id:int}/restore"), RequirePermission("crm.quotes", "restore"), RequirePermission("crm.quotes", "view")]
    public async Task<IActionResult> Restore(
        int id, [FromServices] ISalesRecordArchiveService archive, CancellationToken ct)
    {
        if (GetUserId() is not int userId) return Unauthorized();
        return await archive.RestoreAsync<Quote>(id, userId, ct) ? NoContent() : NotFound();
    }

    [HttpDelete("{id:int}")]
    [RequirePermission("crm.quotes", "purge")]
    [RequirePermission("crm.quotes", "view")]
    public async Task<IActionResult> Delete(
        int id,
        [FromBody] ConfirmDeletionRequest request,
        CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        try
        {
            var canPurge = await permissions.HasAsync(userId.Value, "crm.quotes.purge", ct);
            var canSeeAll = await permissions.HasAsync(userId.Value, "crm.quotes.view.all", ct);
            if (!string.IsNullOrWhiteSpace(request.RowVersion))
                request.RowVersion = CrmConcurrency.ResolveRequestToken(Request, request.RowVersion);
            var result = await svc.DeleteAsync(id, request, userId.Value, canPurge, canSeeAll, ct);
            if (result is null) return NotFound();
            return result.IsComplete ? NoContent() : AcceptedOperation(result);
        }
        catch (QuoteOperationException ex)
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
    [RequirePermission("crm.quotes", "purge")]
    [RequirePermission("crm.quotes", "view")]
    public async Task<ActionResult<DeletionImpactResponse>> GetDeletionImpact(int id, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        var canPurge = await permissions.HasAsync(userId.Value, "crm.quotes.purge", ct);
        var canSeeAll = await permissions.HasAsync(userId.Value, "crm.quotes.view.all", ct);
        var impact = await svc.GetDeletionImpactAsync(id, userId.Value, canPurge, canSeeAll, ct);
        return impact is null ? NotFound() : Ok(impact);
    }

    // ---------- helpers ----------

    /// <summary>
    /// A refusal names the current approver, so someone who may not open the quote gets the same
    /// "not found" as when opening it.
    /// </summary>
    private async Task<bool> MayReadAsync(int id, int userId, CancellationToken ct) =>
        await svc.GetAsync(id, userId, await permissions.HasAsync(userId, "crm.quotes.view.all", ct), ct) is not null;

    // A Finance reviewer reads the quote of a review package (002 FR-070). Reads only.
    private async Task<bool> CanReadAnyOwnerAsync(int userId, int quoteId, CancellationToken ct) =>
        await permissions.HasAsync(userId, "crm.quotes.view.all", ct) ||
        await permissions.HasAsync(userId, WorkPackageApprovalEmailService.FinanceReviewPermission, ct) &&
        await svc.HasFinanceReviewPackageAsync(quoteId, ct);

    private async Task<ActionResult<QuoteResponse>> Workflow(
        int id,
        QuoteWorkflowRequest body,
        CancellationToken ct,
        string action,
        Func<int, bool, Task<QuoteResponse?>> run)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        body.RowVersion = CrmConcurrency.ResolveRequestToken(Request, body.RowVersion);
        try
        {
            var canSeeAll = await permissions.HasAsync(userId.Value, "crm.quotes.view.all", ct);
            var response = await run(userId.Value, canSeeAll);
            if (response is null) return NotFound();
            audit.Log(new AuditEvent
            {
                Action = $"quote.{action}",
                ResourceType = EntityTypes.Quote,
                ResourceId = id.ToString(),
                Message = $"Quote #{id} {action} — status={response.Status}.",
                NewValue = response,
            });
            CrmConcurrency.SetResponseEntityTag(Response, response.RowVersion);
            return Ok(response);
        }
        catch (QuoteOperationException ex)
        {
            return LogAndBadRequest($"quote.{action}", ex, id);
        }
        catch (ContractValidationException ex) when (ApprovalEmailErrors.BodyOf(ex) is { } errorBody)
        {
            return BadRequest(errorBody);
        }
    }

    private ActionResult<QuoteResponse> LogAndBadRequest(string action, QuoteOperationException ex, int? id = null)
    {
        audit.Log(new AuditEvent
        {
            Action = action,
            ResourceType = EntityTypes.Quote,
            ResourceId = id?.ToString(),
            Message = ex.Message,
            Status = AuditStatus.Failure,
            FailureReason = ex.Code is null ? ex.Message : $"{ex.Code}: {ex.Message}",
        });
        return StatusCode(ex.Status, ex.ToResponse());
    }

    private int? GetUserId()
    {
        var raw = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");
        return int.TryParse(raw, out var id) ? id : null;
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
