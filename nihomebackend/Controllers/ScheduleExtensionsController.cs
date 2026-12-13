using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NihomeBackend.Authorization;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Services;

namespace NihomeBackend.Controllers;

/// <summary>Phiếu gia hạn tiến độ (PH-09, M-08) of an operational project.</summary>
[ApiController, Authorize]
[Route("api/operational-projects/{projectId:int}/construction/schedule-extensions")]
[Route("api/v1/operational-projects/{projectId:int}/construction/schedule-extensions")]
public sealed class ScheduleExtensionsController(IScheduleExtensionService service, IProjectAccessService access) : ControllerBase
{
    private const string Module = ScheduleExtensionService.Module;

    [HttpGet, RequirePermission(Module, "view")]
    public Task<IActionResult> List(int projectId, CancellationToken ct) => Run(projectId, _ => service.ListAsync(projectId, ct));

    [HttpGet("references"), RequirePermission(Module, "view")]
    public Task<IActionResult> References(int projectId, CancellationToken ct) => Run(projectId, _ => service.GetReferencesAsync(projectId, ct));

    [HttpGet("{id:int}"), RequirePermission(Module, "view")]
    public Task<IActionResult> Get(int projectId, int id, CancellationToken ct) => Run(projectId, _ => service.GetAsync(projectId, id, ct));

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
    public Task<IActionResult> Decide(int projectId, int id, ScheduleExtensionDecisionRequest request, CancellationToken ct)
    {
        request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion);
        return Run(projectId, uid => service.DecideAsync(projectId, id, request, uid, ct));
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
        catch (ConstructionOperationException ex) { return BadRequest(new { message = ex.Message }); }
    }
}
