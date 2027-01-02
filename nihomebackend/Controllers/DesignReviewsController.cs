using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using NihomeBackend.Authorization;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Services;
using NihomeBackend.Services.Audit;

namespace NihomeBackend.Controllers;

[ApiController]
[Route("api/design-projects/{projectId:int}/reviews")]
[Route("api/v1/design-projects/{projectId:int}/reviews")]
[Authorize]
public sealed class DesignReviewsController(
    IDesignReviewService service,
    IProjectDocumentService documents,
    IAuditLogger audit) : ControllerBase
{
    [HttpGet("recipient-candidates")]
    [RequirePermission("design.projects", "view")]
    public async Task<ActionResult<IReadOnlyList<DesignReviewRecipientResponse>>> RecipientCandidates(
        int projectId, CancellationToken ct)
    {
        var userId = UserId();
        if (userId is null) return Unauthorized();
        try
        {
            return Ok(await service.ListRecipientCandidatesAsync(projectId, userId.Value, ct));
        }
        catch (DesignReviewOperationException exception)
        {
            return BadRequest(new { message = exception.Message });
        }
    }

    [HttpGet("{reviewId:int}/documents/{documentId:long}/content")]
    public async Task<IActionResult> DownloadDocument(
        int projectId, int reviewId, long documentId, CancellationToken ct)
    {
        var userId = UserId();
        if (userId is null) return Unauthorized();
        var documentAccess = await service.ResolveAccessibleDocumentAsync(
            projectId, reviewId, documentId, userId.Value, ct);
        if (documentAccess is null) return NotFound();
        var content = await documents.DownloadAsync(
            documentAccess.OperationalProjectId, documentId, userId.Value, canSeeAll: true, ct);
        if (content is null) return NotFound();
        try
        {
            await using var verified = await VerifiedProjectDocumentDownload.CreateAsync(content, documentAccess.Sha256, ct);
            Response.ContentType = content.ContentType;
            Response.Headers.ContentDisposition = new System.Net.Http.Headers.ContentDispositionHeaderValue("attachment")
            {
                FileNameStar = content.OriginalFileName,
            }.ToString();
            await verified.WriteToAsync(Response.Body, ct);
            ct.ThrowIfCancellationRequested();
            audit.Log("design-review.download", "ProjectDocument", documentId.ToString(), $"Downloaded document for review #{reviewId} in project #{projectId}.");
            return new EmptyResult();
        }
        catch (ProjectDocumentConflictException exception)
        {
            return Conflict(new { message = exception.Message });
        }
    }

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<DesignReviewResponse>>> List(int projectId, CancellationToken ct)
    {
        var userId = UserId();
        if (userId is null) return Unauthorized();
        var result = await service.ListAsync(projectId, userId.Value, ct);
        return result is null ? NotFound() : Ok(result);
    }

    [HttpPost]
    [RequirePermission("design.projects", "view")]
    [Idempotency("design.reviews.create", requireKey: true)]
    public async Task<ActionResult<DesignReviewResponse>> Create(
        int projectId, [FromBody] CreateDesignReviewRequest request, CancellationToken ct)
    {
        var userId = UserId();
        if (userId is null) return Unauthorized();
        try
        {
            var result = await service.CreateAsync(projectId, request, userId.Value, ct);
            Log("design-review.create", result);
            return Created($"/api/design-projects/{projectId}/reviews", result);
        }
        catch (DesignReviewOperationException exception) { return BadRequest(new { message = exception.Message }); }
    }

    [HttpPost("{reviewId:int}/submit-internal")]
    [RequirePermission("design.projects", "view")]
    [Idempotency("design.reviews.submit-internal", requireKey: true)]
    public Task<ActionResult<DesignReviewResponse>> SubmitInternal(
        int projectId, int reviewId, [FromBody] SubmitDesignReviewRequest request, CancellationToken ct) =>
        Mutate(projectId, reviewId, request.RowVersion,
            (userId, version) => service.SubmitInternalAsync(projectId, reviewId, version, userId, ct),
            "design-review.submit-internal");

    [HttpPost("{reviewId:int}/comments")]
    [Idempotency("design.reviews.comment", typeof(DesignReviewCommentIdempotencyGuard), requireKey: true)]
    public async Task<ActionResult<DesignReviewResponse>> Comment(
        int projectId, int reviewId, [FromBody] AddDesignReviewCommentRequest request, CancellationToken ct)
    {
        var userId = UserId();
        if (userId is null) return Unauthorized();
        try
        {
            var result = await service.AddCommentAsync(projectId, reviewId, request, userId.Value, ct);
            if (result is null) return NotFound();
            Log("design-review.comment", result);
            return Ok(result);
        }
        catch (DesignReviewOperationException exception) { return BadRequest(new { message = exception.Message }); }
    }

    [HttpPost("{reviewId:int}/consolidate")]
    [RequirePermission("design.projects", "view")]
    [Idempotency("design.reviews.consolidate", requireKey: true)]
    public async Task<ActionResult<DesignReviewResponse>> Consolidate(
        int projectId, int reviewId, [FromBody] ConsolidateDesignReviewRequest request, CancellationToken ct)
    {
        var userId = UserId();
        if (userId is null) return Unauthorized();
        request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion);
        try
        {
            var result = await service.ConsolidateAsync(projectId, reviewId, request, userId.Value, ct);
            if (result is null) return NotFound();
            Log("design-review.consolidate", result);
            CrmConcurrency.SetResponseEntityTag(Response, result.RowVersion);
            return Ok(result);
        }
        catch (DesignReviewOperationException exception) { return BadRequest(new { message = exception.Message }); }
    }

    [HttpPost("{reviewId:int}/return-internal")]
    [RequirePermission("design.projects", "view")]
    [Idempotency("design.reviews.return-internal", requireKey: true)]
    public async Task<ActionResult<DesignReviewResponse>> ReturnInternally(
        int projectId, int reviewId, [FromBody] ReturnDesignReviewRequest request, CancellationToken ct)
    {
        var userId = UserId();
        if (userId is null) return Unauthorized();
        request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion);
        try
        {
            var result = await service.ReturnInternallyAsync(projectId, reviewId, request, userId.Value, ct);
            if (result is null) return NotFound();
            Log("design-review.return-internal", result);
            CrmConcurrency.SetResponseEntityTag(Response, result.RowVersion);
            return Ok(result);
        }
        catch (DesignReviewOperationException exception) { return BadRequest(new { message = exception.Message }); }
    }

    [HttpPost("{reviewId:int}/submit-client")]
    [RequirePermission("design.projects", "view")]
    [Idempotency("design.reviews.submit-client", requireKey: true)]
    public Task<ActionResult<DesignReviewResponse>> SubmitClient(
        int projectId, int reviewId, [FromBody] SubmitDesignReviewRequest request, CancellationToken ct) =>
        Mutate(projectId, reviewId, request.RowVersion,
            (userId, version) => service.SubmitClientAsync(projectId, reviewId, version, userId, ct),
            "design-review.submit-client");

    [HttpGet("complete-stage")]
    [RequirePermission("design.projects", "view")]
    [DesignDecisionErrors]
    public async Task<ActionResult<CompleteDesignStagePreview>> PreviewStage(
        int projectId, [FromQuery] string? stage, [FromQuery] int? conceptOptionId, CancellationToken ct)
    {
        if (UserId() is not { } userId) return Unauthorized();
        try
        {
            var result = await service.PreviewStageAsync(projectId, stage, conceptOptionId, userId, ct);
            return result is null ? NotFound() : Ok(result);
        }
        catch (DesignReviewOperationException exception) { return StageError(exception); }
        catch (CrmConcurrencyException exception)
        {
            return DesignWriteIdempotencyGuard.Error(409, "CONCURRENCY_CONFLICT", exception.Message);
        }
    }

    [HttpPost("complete-stage")]
    [RequirePermission("design.projects", "view")]
    [DesignDecisionErrors]
    [Idempotency("design.reviews.complete-stage", typeof(DesignWriteIdempotencyGuard), requireKey: true, atomic: true, isolationLevel: System.Data.IsolationLevel.ReadCommitted)]
    public async Task<ActionResult<CompleteDesignStageResult>> CompleteStage(
        int projectId, [FromBody] CompleteDesignStageRequest request, CancellationToken ct)
    {
        if (UserId() is not { } userId) return Unauthorized();
        try
        {
            var result = await service.CompleteStageAsync(projectId, request, userId, ct);
            if (result is null) return NotFound();
            if (!result.ReusedReview || request.Decision == "AdvanceOnly")
                IdempotencyAttribute.AfterCommit(HttpContext, () => audit.Log(new AuditEvent
                {
                    Action = "design-review.complete-stage",
                    ResourceType = "DesignReview",
                    ResourceId = result.Review.Id.ToString(),
                    Message = $"Design review #{result.Review.Id}: {request.Decision} ({result.Review.Stage}).",
                    NewValue = new { ActorUserId = userId, ReviewId = result.Review.Id, request.Decision, result.Review.Stage },
                }));
            return Ok(result);
        }
        catch (DesignReviewOperationException exception) { return StageError(exception); }
        catch (CrmConcurrencyException exception)
        {
            return DesignWriteIdempotencyGuard.Error(409, "CONCURRENCY_CONFLICT", exception.Message);
        }
    }

    private ObjectResult StageError(DesignReviewOperationException exception) => StatusCode(exception.Status, new
    {
        code = exception.Code,
        message = exception.Message,
        field = exception.Field,
        details = exception.Details,
    });

    [HttpPost("{reviewId:int}/client-decision")]
    [RequirePermission("design.projects", "view")]
    [DesignDecisionErrors]
    [Idempotency("design.reviews.client-decision", typeof(DesignWriteIdempotencyGuard), requireKey: true, atomic: true, isolationLevel: System.Data.IsolationLevel.ReadCommitted)]
    public async Task<ActionResult<DesignReviewResponse>> ClientDecision(
        int projectId, int reviewId, [FromBody] RecordDesignClientDecisionRequest request, CancellationToken ct)
    {
        var userId = UserId();
        if (userId is null) return Unauthorized();
        try
        {
            request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion);
            var result = await service.RecordClientDecisionAsync(projectId, reviewId, request, userId.Value, ct);
            if (result is null) return NotFound();
            IdempotencyAttribute.AfterCommit(HttpContext, () => Log("design-review.client-decision", result));
            CrmConcurrency.SetResponseEntityTag(Response, result.RowVersion);
            return Ok(result);
        }
        catch (DesignReviewOperationException exception) { return StageError(exception); }
        catch (CrmConcurrencyTokenException exception)
        {
            return DesignWriteIdempotencyGuard.Error(400, "VALIDATION_FAILED", exception.Message, "rowVersion");
        }
        catch (CrmConcurrencyException exception)
        {
            return DesignWriteIdempotencyGuard.Error(409, "CONCURRENCY_CONFLICT", exception.Message);
        }
    }

    private async Task<ActionResult<DesignReviewResponse>> Mutate(
        int projectId, int reviewId, string? token,
        Func<int, string, Task<DesignReviewResponse?>> action, string auditAction)
    {
        var userId = UserId();
        if (userId is null) return Unauthorized();
        var version = CrmConcurrency.ResolveRequiredRequestToken(Request, token);
        try
        {
            var result = await action(userId.Value, version);
            if (result is null) return NotFound();
            Log(auditAction, result);
            CrmConcurrency.SetResponseEntityTag(Response, result.RowVersion);
            return Ok(result);
        }
        catch (ApprovalEmailMissingException exception)
        {
            return BadRequest(new
            {
                code = exception.Code,
                message = exception.Message,
                people = exception.People.Select(person => new { userId = person.UserId, name = person.Name }),
            });
        }
        catch (DesignReviewOperationException exception) { return BadRequest(new { message = exception.Message }); }
    }

    private void Log(string action, DesignReviewResponse value) => audit.Log(new AuditEvent
    {
        Action = action,
        ResourceType = "DesignReview",
        ResourceId = value.Id.ToString(),
        Message = $"Design review #{value.Id} changed.",
        NewValue = value,
    });

    private int? UserId()
    {
        var raw = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");
        return int.TryParse(raw, out var id) ? id : null;
    }
}

internal sealed class DesignDecisionErrorsAttribute : Attribute, IAlwaysRunResultFilter
{
    public void OnResultExecuting(ResultExecutingContext context)
    {
        context.Result = context.Result switch
        {
            ObjectResult { Value: ValidationProblemDetails problem } =>
                DesignWriteIdempotencyGuard.Error(400, "VALIDATION_FAILED", "Kiểm tra dữ liệu đã nhập.",
                    problem.Errors.Keys.FirstOrDefault() is { Length: > 0 } field && field.StartsWith("$.", StringComparison.Ordinal)
                        ? field[2..] : null),
            StatusCodeResult { StatusCode: 401 } =>
                DesignWriteIdempotencyGuard.Error(401, "UNAUTHENTICATED", "Vui lòng đăng nhập."),
            StatusCodeResult { StatusCode: 403 } =>
                DesignWriteIdempotencyGuard.Error(403, "DESIGN_STAGE_FORBIDDEN", "Bạn chưa có quyền ghi quyết định này."),
            StatusCodeResult { StatusCode: 404 } =>
                DesignWriteIdempotencyGuard.Error(404, "NOT_FOUND", "Không tìm thấy hồ sơ trong phạm vi của bạn."),
            _ => context.Result,
        };
    }

    public void OnResultExecuted(ResultExecutedContext context) { }
}
