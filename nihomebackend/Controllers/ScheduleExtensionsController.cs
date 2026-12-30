using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NihomeBackend.Authorization;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Services;
using NihomeBackend.Services.Audit;

namespace NihomeBackend.Controllers;

/// <summary>Phiếu gia hạn tiến độ (PH-09, M-08) of an operational project.</summary>
[ApiController, Authorize]
[Route("api/operational-projects/{projectId:int}/construction/schedule-extensions")]
[Route("api/v1/operational-projects/{projectId:int}/construction/schedule-extensions")]
public sealed class ScheduleExtensionsController(IScheduleExtensionService service, IProjectAccessService access,
    IApprovalDelegationService delegations, IProjectDocumentService documents, IAuditLogger audit) : ControllerBase
{
    private const string Module = ScheduleExtensionService.Module;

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

    /// <summary>One evidence file of the request. Whoever may read the request reads it, a delegate included.</summary>
    [HttpGet("{id:int}/evidence/{documentId:long}"), RequirePermission(Module, "view")]
    public async Task<IActionResult> Evidence(int projectId, int id, long documentId, CancellationToken ct)
    {
        if (CurrentUserId() is not { } userId) return Unauthorized();
        if (!await access.CanViewOperationalProjectAsync(userId, projectId, ct)) return NotFound();
        if (await service.GetAsync(projectId, id, ct) is not { } extension || !extension.EvidenceDocumentIds.Contains(documentId))
            return NotFound();
        ProjectDocumentDownload? file;
        try
        {
            // Project access and the attachment are checked above.
            file = await documents.DownloadLinkedAsync(projectId, documentId, userId, ct);
        }
        catch (ProjectDocumentFileMissingException exception)
        {
            return Conflict(new { code = "DRIVE_FILE_MISSING", message = exception.Message });
        }
        if (file is null) return NotFound();
        Response.ContentType = file.ContentType;
        Response.Headers.ContentDisposition = new System.Net.Http.Headers.ContentDispositionHeaderValue("attachment")
        { FileNameStar = file.OriginalFileName }.ToString();
        await file.WriteToAsync(Response.Body, ct);
        ct.ThrowIfCancellationRequested();
        audit.Log("schedule-extension.download", "ProjectDocument", documentId.ToString(), $"Downloaded evidence for extension #{id} in project #{projectId}.");
        return new EmptyResult();
    }

    [HttpPost, RequirePermission(Module, "create"), Idempotency("construction.schedule-extensions.create", requireKey: true)]
    public Task<IActionResult> Create(int projectId, ScheduleExtensionUpsertRequest request, CancellationToken ct) =>
        Run(projectId, uid => service.CreateAsync(projectId, request, uid, ct), created: true);

    [HttpPut("{id:int}"), RequirePermission(Module, "create")]
    public Task<IActionResult> Update(int projectId, int id, ScheduleExtensionUpsertRequest request, CancellationToken ct)
    {
        request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion);
        return Run(projectId, uid => service.UpdateAsync(projectId, id, request, uid, ct));
    }

    [HttpPost("{id:int}/submit"), RequirePermission(Module, "create"), Idempotency("construction.schedule-extensions.submit", requireKey: true)]
    public Task<IActionResult> Submit(int projectId, int id, ProcurementTransitionRequest request, CancellationToken ct)
    {
        request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion);
        return Run(projectId, uid => service.SubmitAsync(projectId, id, request.RowVersion, uid, ct));
    }

    /// <summary>The PM of the project approves the request, or returns it with a reason.</summary>
    [HttpPost("{id:int}/decision"), RequirePermission(Module, "approve"), Idempotency("construction.schedule-extensions.decision", requireKey: true)]
    [DelegableDecision(PendingApprovalSources.ScheduleExtension)]
    public Task<IActionResult> Decide(int projectId, int id, ScheduleExtensionDecisionRequest request, CancellationToken ct)
    {
        request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion);
        return Run(projectId, uid => delegations.DecideAsync(uid, PendingApprovalSources.ScheduleExtension, id,
            ApprovalDelegationActions.Of(request.Approved), actor => service.DecideAsync(projectId, id, request, actor, ct), ct));
    }

    private int? CurrentUserId() =>
        int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub"), out var id) ? id : null;

    private async Task<IActionResult> Run<T>(int projectId, Func<int, Task<T>> action, bool created = false)
    {
        if (CurrentUserId() is not { } userId) return Unauthorized();
        if (!await access.CanViewOperationalProjectAsync(userId, projectId, HttpContext.RequestAborted)) return NotFound();
        try
        {
            var value = await action(userId);
            if (value is null) return NotFound();
            return created ? StatusCode(StatusCodes.Status201Created, value) : Ok(value);
        }
        catch (ConstructionOperationException ex) { return BadRequest(new { code = ex.Code, message = ex.Message }); }
    }
}
