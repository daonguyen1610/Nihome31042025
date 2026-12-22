using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NihomeBackend.Authorization;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Services;

namespace NihomeBackend.Controllers;

/// <summary>Phát sinh (VO, NICON PH-05 / M-10) of an operational project.</summary>
[ApiController, Authorize]
[Route("api/operational-projects/{projectId:int}/construction/variation-orders")]
[Route("api/v1/operational-projects/{projectId:int}/construction/variation-orders")]
public sealed class VariationOrdersController(IVariationOrderService service, IProjectAccessService access,
    IApprovalDelegationService delegations, IVariationOrderConfirmationService confirmations) : ControllerBase
{
    private const string Module = "construction.variation-orders";

    [HttpGet, RequirePermission(Module, "view")]
    public Task<IActionResult> List(int projectId, CancellationToken ct, [FromQuery] int? page = null, [FromQuery] int? recordId = null) =>
        Run(projectId, async _ =>
        {
            var pagination = page.HasValue || recordId.HasValue
                ? new ConstructionProjectPage { Number = page ?? 1, Id = recordId } : null;
            var items = await service.ListAsync(projectId, ct, pagination);
            if (pagination is not null)
                Response.Headers["X-Total-Count"] = pagination.Total.ToString(System.Globalization.CultureInfo.InvariantCulture);
            return items;
        });

    [HttpGet("references"), RequirePermission(Module, "view")]
    public Task<IActionResult> References(int projectId, CancellationToken ct) => Run(projectId, _ => service.GetReferencesAsync(projectId, ct));

    [HttpGet("{id:int}"), RequirePermission(Module, "view")]
    public Task<IActionResult> Get(int projectId, int id, CancellationToken ct) => Run(projectId, _ => service.GetAsync(projectId, id, ct));

    [HttpPost, RequirePermission(Module, "create"), Idempotency("construction.variation-orders.create", requireKey: true)]
    public Task<IActionResult> Create(int projectId, VariationOrderUpsertRequest request, CancellationToken ct) =>
        Run(projectId, uid => service.CreateAsync(projectId, request, uid, ct), created: true);

    [HttpPut("{id:int}"), RequirePermission(Module, "create")]
    public Task<IActionResult> Update(int projectId, int id, VariationOrderUpsertRequest request, CancellationToken ct)
    {
        request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion);
        return Run(projectId, uid => service.UpdateAsync(projectId, id, request, uid, ct));
    }

    [HttpPost("{id:int}/submit"), RequirePermission(Module, "create"), Idempotency("construction.variation-orders.submit", requireKey: true)]
    public Task<IActionResult> Submit(int projectId, int id, ProcurementTransitionRequest request, CancellationToken ct)
    {
        request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion);
        return Run(projectId, uid => service.SubmitAsync(projectId, id, request.RowVersion, uid, ct));
    }

    /// <summary>Phòng CM checks the VO, or returns it with a reason.</summary>
    [HttpPost("{id:int}/cm-check"), RequirePermission(Module, "cm-review"), Idempotency("construction.variation-orders.cm-check", requireKey: true)]
    [DelegableDecision(PendingApprovalSources.VariationOrderCheck)]
    public Task<IActionResult> Check(int projectId, int id, VariationOrderDecisionRequest request, CancellationToken ct)
    {
        request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion);
        return Run(projectId, uid => delegations.DecideAsync(uid, PendingApprovalSources.VariationOrderCheck, id, ApprovalDelegationActions.Of(request.Approved),
            actor => service.CheckAsync(projectId, id, request, actor, ct, uid), ct));
    }

    /// <summary>The PM (up to limit B) or BGĐ (above it) approves, or returns it with a reason.</summary>
    [HttpPost("{id:int}/decision"), RequirePermission(Module, "approve"), Idempotency("construction.variation-orders.decision", requireKey: true)]
    [DelegableDecision(PendingApprovalSources.VariationOrder)]
    public Task<IActionResult> Decide(int projectId, int id, VariationOrderDecisionRequest request, CancellationToken ct)
    {
        request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion);
        return Run(projectId, uid => delegations.DecideAsync(uid, PendingApprovalSources.VariationOrder, id, ApprovalDelegationActions.Of(request.Approved),
            actor => service.DecideAsync(projectId, id, request, actor, ct, uid), ct));
    }

    /// <summary>Records, or records again, the client's signed confirmation (#743).</summary>
    [HttpPost("{id:int}/client-confirmation"), RequirePermission(Module, "create")]
    [Consumes("multipart/form-data")]
    [Idempotency("construction.variation-orders.client-confirmation", requireKey: true)]
    [RequestSizeLimit(ProjectDocumentStorageService.MultipartBodyLengthLimit)]
    [RequestFormLimits(MultipartBodyLengthLimit = ProjectDocumentStorageService.MultipartBodyLengthLimit)]
    public Task<IActionResult> ConfirmByClient(int projectId, int id,
        [FromForm] VariationOrderClientConfirmationRequest request, CancellationToken ct)
    {
        request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion);
        return Run(projectId, uid => confirmations.RecordAsync(projectId, id, request.File, request.ConfirmedOn,
            request.RowVersion, uid, ct));
    }

    [HttpDelete("{id:int}/client-confirmation"), RequirePermission(Module, "create")]
    public Task<IActionResult> WithdrawClientConfirmation(int projectId, int id,
        VariationOrderConfirmationWithdrawRequest request, CancellationToken ct)
    {
        request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion);
        return Run(projectId, uid => confirmations.WithdrawAsync(projectId, id, request.RowVersion, request.Reason, uid, ct));
    }

    [HttpGet("{id:int}/client-confirmation/file"), RequirePermission(Module, "view")]
    public async Task<IActionResult> ClientConfirmationFile(int projectId, int id, CancellationToken ct)
    {
        var raw = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");
        if (!int.TryParse(raw, out var userId)) return Unauthorized();
        if (!await access.CanViewOperationalProjectAsync(userId, projectId, ct)) return NotFound();
        ProjectDocumentDownload? file;
        try
        {
            file = await confirmations.DownloadAsync(projectId, id, userId, ct);
        }
        catch (ProjectDocumentFileMissingException exception)
        {
            return Conflict(new { code = "DRIVE_FILE_MISSING", message = exception.Message });
        }
        if (file is null) return NotFound();
        Response.ContentType = file.ContentType;
        Response.Headers.ContentDisposition = new Microsoft.Net.Http.Headers.ContentDispositionHeaderValue("attachment")
        { FileNameStar = file.OriginalFileName }.ToString();
        await file.WriteToAsync(Response.Body, ct);
        return new EmptyResult();
    }

    private async Task<IActionResult> Run<T>(int projectId, Func<int, Task<T>> action, bool created = false)
    {
        var raw = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");
        if (!int.TryParse(raw, out var userId)) return Unauthorized();
        if (!await access.CanViewOperationalProjectAsync(userId, projectId, HttpContext.RequestAborted)) return NotFound();
        try
        {
            var value = await action(userId);
            if (value is null) return NotFound();
            return created ? StatusCode(StatusCodes.Status201Created, value) : Ok(value);
        }
        catch (ConstructionOperationException ex) { return BadRequest(new { code = ex.Code, message = ex.Message, @params = ex.Values }); }
        catch (ProjectDocumentValidationException ex) { return BadRequest(new { message = ex.Message }); }
        catch (ContractValidationException ex) when (ApprovalEmailErrors.BodyOf(ex) is { } body) { return BadRequest(body); }
    }
}
