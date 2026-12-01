using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NihomeBackend.Authorization;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Services;

namespace NihomeBackend.Controllers;

/// <summary>Yêu cầu cung cấp thông tin (RFI, NICON PH-08) of an operational project.</summary>
[ApiController, Authorize]
[Route("api/operational-projects/{projectId:int}/construction/rfis")]
[Route("api/v1/operational-projects/{projectId:int}/construction/rfis")]
public sealed class RfisController(IRfiService service, IProjectAccessService access) : ControllerBase
{
    private const string Module = "construction.rfis";

    [HttpGet, RequirePermission(Module, "view")]
    public Task<IActionResult> List(int projectId, CancellationToken ct) => Run(projectId, _ => service.ListAsync(projectId, ct));

    [HttpGet("responders"), RequirePermission(Module, "view")]
    public Task<IActionResult> Responders(int projectId, CancellationToken ct) => Run(projectId, _ => service.GetRespondersAsync(projectId, ct));

    [HttpGet("{id:int}"), RequirePermission(Module, "view")]
    public Task<IActionResult> Get(int projectId, int id, CancellationToken ct) => Run(projectId, _ => service.GetAsync(projectId, id, ct));

    [HttpPost, RequirePermission(Module, "create"), Idempotency("construction.rfis.create", requireKey: true)]
    public Task<IActionResult> Create(int projectId, RfiCreateRequest request, CancellationToken ct) =>
        Run(projectId, uid => service.CreateAsync(projectId, request, uid, ct), created: true);

    /// <summary>The named responder answers; any project member with RFI view can be named.</summary>
    [HttpPost("{id:int}/answer"), RequirePermission(Module, "view"), Idempotency("construction.rfis.answer", requireKey: true)]
    public Task<IActionResult> Answer(int projectId, int id, RfiMessageRequest request, CancellationToken ct)
    {
        request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion);
        return Run(projectId, uid => service.AnswerAsync(projectId, id, request, uid, ct));
    }

    [HttpPost("{id:int}/follow-up"), RequirePermission(Module, "create"), Idempotency("construction.rfis.follow-up", requireKey: true)]
    public Task<IActionResult> FollowUp(int projectId, int id, RfiMessageRequest request, CancellationToken ct)
    {
        request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion);
        return Run(projectId, uid => service.FollowUpAsync(projectId, id, request, uid, ct));
    }

    [HttpPost("{id:int}/close"), RequirePermission(Module, "create"), Idempotency("construction.rfis.close", requireKey: true)]
    public Task<IActionResult> Close(int projectId, int id, RfiMessageRequest request, CancellationToken ct)
    {
        request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion);
        return Run(projectId, uid => service.CloseAsync(projectId, id, request, uid, ct));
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
