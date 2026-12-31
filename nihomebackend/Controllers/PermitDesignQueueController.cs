using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NihomeBackend.Authorization;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Services;

namespace NihomeBackend.Controllers;

/// <summary>
/// The design department head's queue of design tasks that Pháp lý raised for an authority request and
/// that no project designer took (QT-04 bước 4). Access is by assignment, as in the RFI queue.
/// </summary>
[ApiController, Authorize]
[Route("api/permit-design-queue")]
[Route("api/v1/permit-design-queue")]
public sealed class PermitDesignQueueController(IPermitDesignTaskService service) : ControllerBase
{
    private const string Module = "work.packages";

    [HttpGet, RequirePermission(Module, "view")]
    public async Task<IActionResult> List(CancellationToken ct, [FromQuery] int? page = null)
    {
        if (UserId is not int userId) return Unauthorized();
        var pagination = page.HasValue ? new ConstructionProjectPage { Number = page.Value } : null;
        var items = await service.ListQueueAsync(userId, ct, pagination);
        if (pagination is not null)
            Response.Headers["X-Total-Count"] = pagination.Total.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return Ok(items);
    }

    [HttpPost("{id:int}/assign"), RequirePermission(Module, "view"), Idempotency("permits.design-task.assign", requireKey: true)]
    [ReplayGuard(typeof(PermitDesignAssignmentReplayGuard))]
    public async Task<IActionResult> Assign(int id, RfiAssignRequest request, CancellationToken ct)
    {
        if (UserId is not int userId) return Unauthorized();
        request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion);
        try
        {
            await service.AssignAsync(id, request.UserId, request.RowVersion, userId, ct);
            return NoContent();
        }
        catch (PermitChecklistOperationException ex) { return BadRequest(new { message = ex.Message }); }
        catch (ProjectTeamOperationException ex) { return BadRequest(new { message = ex.Message }); }
    }

    private int? UserId =>
        int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub"), out var id) ? id : null;
}
