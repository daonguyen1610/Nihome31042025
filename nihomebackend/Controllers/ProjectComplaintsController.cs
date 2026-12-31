using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NihomeBackend.Authorization;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Services;

namespace NihomeBackend.Controllers;

/// <summary>Phiếu khiếu nại và bảo hành (PH-12, Q-06). Not under a project: the author may sit outside its team.</summary>
[ApiController, Authorize]
[Route("api/complaints")]
[Route("api/v1/complaints")]
public sealed class ProjectComplaintsController(IProjectComplaintService service) : ControllerBase
{
    private const string Module = ProjectComplaintService.Module;

    /// <summary>Anyone who files, sees their own tickets, or sees project tickets reaches the list; the service narrows it.</summary>
    [HttpGet]
    public Task<IActionResult> List(int? projectId, string? status, CancellationToken ct) =>
        Run(uid => service.ListAsync(uid, projectId, status, ct));

    [HttpGet("references")]
    public Task<IActionResult> References(CancellationToken ct) => Run(uid => service.GetReferencesAsync(uid, ct));

    [HttpGet("{id:int}")]
    public Task<IActionResult> Get(int id, CancellationToken ct) => Run(uid => service.GetAsync(uid, id, ct));

    [HttpGet("{id:int}/files/{fileId:int}")]
    public async Task<IActionResult> File(int id, int fileId, CancellationToken ct)
    {
        if (CurrentUserId() is not { } userId) return Unauthorized();
        var content = await service.DownloadFileAsync(id, fileId, userId, ct);
        return content is null ? NotFound() : PhysicalFile(content.FullPath, content.ContentType, content.OriginalFileName);
    }

    [HttpPost, RequirePermission(Module, "create"), Idempotency("complaints.create", requireKey: true)]
    public Task<IActionResult> Create(ComplaintCreateRequest request, CancellationToken ct) =>
        Run(uid => service.CreateAsync(request, uid, ct), created: true);

    // No permission attribute: the service lets only the author (a new ticket) or the assigned handler add a file.
    [HttpPost("{id:int}/files"), Consumes("multipart/form-data")]
    [RequestSizeLimit(25 * 1024 * 1024)]
    [ReplayGuard(typeof(ComplaintReplayGuard), Operation = "Upload")]
    public Task<IActionResult> AddFile(int id, [FromForm] string kind, [FromForm] IFormFile? file, CancellationToken ct) =>
        Run(uid => service.AddFileAsync(id, kind, file, uid, ct));

    [HttpPost("{id:int}/assign"), RequirePermission(Module, "assign"), Idempotency("complaints.assign", requireKey: true)]
    [ReplayGuard(typeof(ComplaintReplayGuard))]
    public Task<IActionResult> Assign(int id, ComplaintAssignRequest request, CancellationToken ct)
    {
        request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion);
        return Run(uid => service.AssignAsync(id, request, uid, ct));
    }

    [HttpPost("{id:int}/resolution"), RequirePermission(Module, "handle")]
    public Task<IActionResult> Resolution(int id, ComplaintResolutionRequest request, CancellationToken ct)
    {
        request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion);
        return Run(uid => service.RecordResolutionAsync(id, request, uid, ct));
    }

    [HttpPost("{id:int}/close"), RequirePermission(Module, "handle"), Idempotency("complaints.close", requireKey: true)]
    [ReplayGuard(typeof(ComplaintReplayGuard), Operation = "Handle")]
    public Task<IActionResult> Close(int id, ComplaintCloseRequest request, CancellationToken ct)
    {
        request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion);
        return Run(uid => service.CloseAsync(id, request, uid, ct));
    }

    // No permission attribute: the service lets the assigned handler or a holder of the assign permission reopen.
    [HttpPost("{id:int}/reopen"), Idempotency("complaints.reopen", requireKey: true)]
    [ReplayGuard(typeof(ComplaintReplayGuard), Operation = "Reopen")]
    public Task<IActionResult> Reopen(int id, ComplaintReopenRequest request, CancellationToken ct)
    {
        request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion);
        return Run(uid => service.ReopenAsync(id, request, uid, ct));
    }

    [HttpGet("{id:int}/task-people"), RequirePermission(Module, "handle")]
    public Task<IActionResult> TaskPeople(int id, CancellationToken ct) => Run(uid => service.TaskPeopleAsync(id, uid, ct));
    [HttpPut("{id:int}/improvement"), RequirePermission(Module, "handle")]
    public Task<IActionResult> Improvement(int id, ComplaintImprovementRequest request, CancellationToken ct) =>
        Run(uid => service.SaveImprovementAsync(id, request, uid, ct));

    private int? CurrentUserId() =>
        int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub"), out var id) ? id : null;

    private async Task<IActionResult> Run<T>(Func<int, Task<T>> action, bool created = false)
    {
        if (CurrentUserId() is not { } userId) return Unauthorized();
        try
        {
            var value = await action(userId);
            if (value is null) return NotFound();
            return created ? StatusCode(StatusCodes.Status201Created, value) : Ok(value);
        }
        catch (ProjectComplaintException ex) { return BadRequest(new { code = ex.Code, message = ex.Message }); }
    }
}
