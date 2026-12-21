using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NihomeBackend.Authorization;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Services;

namespace NihomeBackend.Controllers;

/// <summary>Site register of shop drawing submittals (NICON PH-07, form TC-M04) of an operational project.</summary>
[ApiController, Authorize]
[Route("api/operational-projects/{projectId:int}/construction/site-submittals")]
[Route("api/v1/operational-projects/{projectId:int}/construction/site-submittals")]
public sealed class SiteSubmittalsController(
    ISiteSubmittalService service, IProjectAccessService access, ISiteSubmittalRegisterExportService register) : ControllerBase
{
    private const string Module = "construction.shop-drawings";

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

    [HttpGet("members"), RequirePermission(Module, "view")]
    public Task<IActionResult> Members(int projectId, CancellationToken ct) => Run(projectId, _ => service.GetMembersAsync(projectId, ct));

    [HttpGet("{id:int}"), RequirePermission(Module, "view")]
    public Task<IActionResult> Get(int projectId, int id, CancellationToken ct) => Run(projectId, _ => service.GetAsync(projectId, id, ct));

    [HttpPost, RequirePermission(Module, "manage"), Idempotency("construction.site-submittals.create", requireKey: true)]
    public Task<IActionResult> Create(int projectId, SiteSubmittalCreateRequest request, CancellationToken ct) =>
        Run(projectId, uid => service.CreateAsync(projectId, request, uid, ct), created: true);

    [HttpPost("issued"), RequirePermission(Module, "manage"), Idempotency("construction.site-submittals.issued", requireKey: true)]
    public Task<IActionResult> CreateIssued(int projectId, [FromForm] SiteSubmittalIssuedRequest request, CancellationToken ct) =>
        Run(projectId, uid => service.CreateIssuedAsync(projectId, request, uid, ct), created: true);

    [HttpPatch("{id:int}"), RequirePermission(Module, "manage"), Idempotency("construction.site-submittals.update", requireKey: true)]
    public Task<IActionResult> Update(int projectId, int id, SiteSubmittalUpdateRequest request, CancellationToken ct)
    {
        request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion);
        return Run(projectId, _ => service.UpdateAsync(projectId, id, request, ct));
    }

    [HttpPost("{id:int}/submit"), RequirePermission(Module, "manage"), Idempotency("construction.site-submittals.submit", requireKey: true)]
    public Task<IActionResult> Submit(int projectId, int id, [FromForm] SiteSubmittalSubmitRequest request, CancellationToken ct)
    {
        request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion);
        return Run(projectId, uid => service.SubmitAsync(projectId, id, request, uid, ct));
    }

    [HttpPost("{id:int}/request-changes"), RequirePermission(Module, "manage"), Idempotency("construction.site-submittals.request-changes", requireKey: true)]
    public Task<IActionResult> RequestChanges(int projectId, int id, SiteSubmittalChangesRequest request, CancellationToken ct)
    {
        request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion);
        return Run(projectId, _ => service.RequestChangesAsync(projectId, id, request, ct));
    }

    [HttpPost("{id:int}/approve"), RequirePermission(Module, "manage"), Idempotency("construction.site-submittals.approve", requireKey: true)]
    public Task<IActionResult> Approve(int projectId, int id, [FromForm] SiteSubmittalApproveRequest request, CancellationToken ct)
    {
        request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion);
        return Run(projectId, _ => service.ApproveAsync(projectId, id, request, ct));
    }

    [HttpPost("{id:int}/distribute"), RequirePermission(Module, "manage"), Idempotency("construction.site-submittals.distribute", requireKey: true)]
    public Task<IActionResult> Distribute(int projectId, int id, SiteSubmittalDistributeRequest request, CancellationToken ct)
    {
        request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion);
        return Run(projectId, uid => service.DistributeAsync(projectId, id, request, uid, ct));
    }

    [HttpPost("{id:int}/recall"), RequirePermission(Module, "manage"), Idempotency("construction.site-submittals.recall", requireKey: true)]
    public Task<IActionResult> Recall(int projectId, int id, SiteSubmittalReasonRequest request, CancellationToken ct)
    {
        request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion);
        return Run(projectId, uid => service.RecallAsync(projectId, id, request, uid, ct));
    }

    [HttpPost("{id:int}/cancel"), RequirePermission(Module, "manage"), Idempotency("construction.site-submittals.cancel", requireKey: true)]
    public Task<IActionResult> Cancel(int projectId, int id, SiteSubmittalReasonRequest request, CancellationToken ct)
    {
        request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion);
        return Run(projectId, uid => service.CancelAsync(projectId, id, request, uid, ct));
    }

    [HttpGet("{id:int}/submissions/{submissionId:int}/content"), RequirePermission(Module, "view")]
    public Task<IActionResult> Content(int projectId, int id, int submissionId, CancellationToken ct) => Download(projectId, id, submissionId, false, ct);

    [HttpGet("{id:int}/submissions/{submissionId:int}/approved-content"), RequirePermission(Module, "view")]
    public Task<IActionResult> ApprovedContent(int projectId, int id, int submissionId, CancellationToken ct) => Download(projectId, id, submissionId, true, ct);

    /// <summary>PH-07: exports the register as form TC-M04, files it in the project documents and returns the workbook.</summary>
    [HttpPost("export"), RequirePermission(Module, "manage")]
    public async Task<IActionResult> Export(int projectId, CancellationToken ct)
    {
        if (!TryUserId(out var userId)) return Unauthorized();
        if (!await access.CanViewOperationalProjectAsync(userId, projectId, ct)) return NotFound();
        try
        {
            var result = await register.ExportAsync(projectId, userId, ct);
            return File(result.Content, SiteSubmittalRegisterExportService.ContentType, result.FileName);
        }
        catch (SiteSubmittalException ex) { return BadRequest(new { code = ex.Code, field = ex.Field, message = ex.Message }); }
        catch (ConstructionOperationException ex) { return BadRequest(new { message = ex.Message }); }
        catch (ProjectDocumentValidationException ex) { return BadRequest(new { message = ex.Message }); }
    }

    private async Task<IActionResult> Download(int projectId, int id, int submissionId, bool approved, CancellationToken ct)
    {
        if (!TryUserId(out var userId)) return Unauthorized();
        if (!await access.CanViewOperationalProjectAsync(userId, projectId, ct)) return NotFound();
        var content = await service.GetFileAsync(projectId, id, submissionId, approved, ct);
        return content is null
            ? NotFound()
            : PhysicalFile(content.FullPath, content.ContentType, content.OriginalFileName, enableRangeProcessing: true);
    }

    private async Task<IActionResult> Run<T>(int projectId, Func<int, Task<T>> action, bool created = false)
    {
        if (!TryUserId(out var userId)) return Unauthorized();
        if (!await access.CanViewOperationalProjectAsync(userId, projectId, HttpContext.RequestAborted)) return NotFound();
        try
        {
            var value = await action(userId);
            if (value is null) return NotFound();
            return created ? StatusCode(StatusCodes.Status201Created, value) : Ok(value);
        }
        catch (SiteSubmittalException ex)
        {
            var body = new { code = ex.Code, field = ex.Field, message = ex.Message };
            return ex.Code == SiteSubmittalCodes.NumberConflict ? Conflict(body) : BadRequest(body);
        }
    }

    private bool TryUserId(out int userId) =>
        int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub"), out userId);
}
