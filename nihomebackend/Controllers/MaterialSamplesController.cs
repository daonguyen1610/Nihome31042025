using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NihomeBackend.Authorization;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Services;

namespace NihomeBackend.Controllers;

/// <summary>Material sample slips (NICON PH-06, form TC-M06) of an operational project.</summary>
[ApiController, Authorize]
[Route("api/operational-projects/{projectId:int}/construction/material-samples")]
[Route("api/v1/operational-projects/{projectId:int}/construction/material-samples")]
public sealed class MaterialSamplesController(
    IMaterialSampleService service, IProjectAccessService access, IMaterialSampleRegisterExportService register) : ControllerBase
{
    private const string Module = "construction.material-samples";

    [HttpGet, RequirePermission(Module, "view")]
    public Task<IActionResult> List(int projectId, CancellationToken ct, [FromQuery] int? page = null,
        [FromQuery] string? search = null, [FromQuery] string? status = null) =>
        Run(projectId, async _ =>
        {
            var pagination = page.HasValue || search is not null || status is not null
                ? new ConstructionProjectPage { Number = page ?? 1, Search = search } : null;
            var counts = new Dictionary<string, int>();
            var items = await service.ListAsync(projectId, ct, pagination, status, counts);
            if (pagination is not null)
                Response.Headers["X-Total-Count"] = pagination.Total.ToString(System.Globalization.CultureInfo.InvariantCulture);
            Response.Headers["X-Status-Counts"] = JsonSerializer.Serialize(counts);
            return items;
        });

    [HttpGet("boq-lines"), RequirePermission(Module, "view")]
    public Task<IActionResult> BoqLines(int projectId, CancellationToken ct) => Run(projectId, _ => service.GetBoqLinesAsync(projectId, ct));

    [HttpGet("buyers"), RequirePermission(Module, "manage")]
    public Task<IActionResult> Buyers(int projectId, CancellationToken ct) => Run(projectId, _ => service.GetBuyersAsync(projectId, ct));

    /// <summary>PH-06: downloads the slips of the project as form TC-M05, as Excel (default) or Word.</summary>
    [HttpGet("export"), RequirePermission(Module, "view")]
    public async Task<IActionResult> Export(int projectId, CancellationToken ct, [FromQuery] string? format = null)
    {
        if (!TryUserId(out var userId)) return Unauthorized();
        if (!await access.CanViewOperationalProjectAsync(userId, projectId, ct)) return NotFound();
        if (format is not (null or "xlsx" or "docx"))
            return BadRequest(new
            {
                code = MaterialSampleCodes.ExportFormatInvalid,
                field = "format",
                message = "Chỉ xuất được Excel (xlsx) hoặc Word (docx).",
            });
        var result = await register.ExportAsync(
            projectId, ct, format == "docx" ? MaterialSampleRegisterFormat.Docx : MaterialSampleRegisterFormat.Xlsx);
        return File(result.Content, result.ContentType, result.FileName);
    }

    /// <summary>PH-06: form TC-M06 of a round, or of the lines to send next when no round is named.</summary>
    [HttpGet("{id:int}/slip"), RequirePermission(Module, "view")]
    public async Task<IActionResult> Slip(int projectId, int id, CancellationToken ct, [FromQuery] int? roundId = null)
    {
        if (!TryUserId(out var userId)) return Unauthorized();
        if (!await access.CanViewOperationalProjectAsync(userId, projectId, ct)) return NotFound();
        try
        {
            var result = await register.ExportSlipAsync(projectId, id, roundId, ct);
            return result is null ? NotFound() : File(result.Content, result.ContentType, result.FileName);
        }
        catch (MaterialSampleException ex)
        {
            return BadRequest(new { code = ex.Code, field = ex.Field, message = ex.Message });
        }
    }

    [HttpGet("{id:int}"), RequirePermission(Module, "view")]
    public Task<IActionResult> Get(int projectId, int id, CancellationToken ct) => Run(projectId, _ => service.GetAsync(projectId, id, ct));

    [HttpPost, RequirePermission(Module, "manage"), Idempotency("construction.material-samples.create", requireKey: true)]
    public Task<IActionResult> Create(int projectId, MaterialSampleUpsertRequest request, CancellationToken ct) =>
        Run(projectId, uid => service.CreateAsync(projectId, request, uid, ct), created: true);

    [HttpPatch("{id:int}"), RequirePermission(Module, "manage"), Idempotency("construction.material-samples.update", requireKey: true)]
    public Task<IActionResult> Update(int projectId, int id, MaterialSampleUpsertRequest request, CancellationToken ct)
    {
        request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion);
        return Run(projectId, _ => service.UpdateAsync(projectId, id, request, ct));
    }

    [HttpPost("{id:int}/submit"), RequirePermission(Module, "manage"), Idempotency("construction.material-samples.submit", requireKey: true)]
    [RequestSizeLimit(MaterialSampleService.MaxRequestBytes), RequestFormLimits(MultipartBodyLengthLimit = MaterialSampleService.MaxRequestBytes)]
    public Task<IActionResult> Submit(int projectId, int id, [FromForm] MaterialSampleSubmitRequest request, CancellationToken ct)
    {
        request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion);
        return Run(projectId, uid => service.SubmitAsync(projectId, id, request, uid, ct));
    }

    [HttpPost("{id:int}/result"), RequirePermission(Module, "manage"), Idempotency("construction.material-samples.result", requireKey: true)]
    [RequestSizeLimit(MaterialSampleService.MaxRequestBytes), RequestFormLimits(MultipartBodyLengthLimit = MaterialSampleService.MaxRequestBytes)]
    public Task<IActionResult> Result(int projectId, int id, [FromForm] MaterialSampleResultRequest request, CancellationToken ct)
    {
        request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion);
        request.HasUnboundResults = Request.Form.Keys
            .Where(key => key.StartsWith("results[", StringComparison.OrdinalIgnoreCase))
            .Select(key => key[..(key.IndexOf(']') + 1)])
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Count() != (request.Results?.Count ?? 0);
        return Run(projectId, uid => service.RecordResultAsync(projectId, id, request, uid, ct));
    }

    [HttpPost("{id:int}/cancel"), RequirePermission(Module, "manage"), Idempotency("construction.material-samples.cancel", requireKey: true)]
    public Task<IActionResult> Cancel(int projectId, int id, MaterialSampleCancelRequest request, CancellationToken ct)
    {
        request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion);
        return Run(projectId, uid => service.CancelAsync(projectId, id, request, uid, ct));
    }

    [HttpGet("{id:int}/rounds/{roundId:int}/files/{fileId:int}"), RequirePermission(Module, "view")]
    public Task<IActionResult> File(int projectId, int id, int roundId, int fileId, CancellationToken ct) =>
        Download(projectId, () => service.GetFileAsync(projectId, id, roundId, fileId, ct));

    [HttpGet("{id:int}/rounds/{roundId:int}/confirmation"), RequirePermission(Module, "view")]
    public Task<IActionResult> Confirmation(int projectId, int id, int roundId, CancellationToken ct) =>
        Download(projectId, () => service.GetConfirmationAsync(projectId, id, roundId, ct));

    private async Task<IActionResult> Download(int projectId, Func<Task<ManagedDocumentContent?>> load)
    {
        if (!TryUserId(out var userId)) return Unauthorized();
        if (!await access.CanViewOperationalProjectAsync(userId, projectId, HttpContext.RequestAborted)) return NotFound();
        var content = await load();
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
        catch (MaterialSampleException ex)
        {
            var body = new { code = ex.Code, field = ex.Field, message = ex.Message };
            return ex.Code == MaterialSampleCodes.NumberConflict ? Conflict(body) : BadRequest(body);
        }
    }

    private bool TryUserId(out int userId) =>
        int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub"), out userId);
}
