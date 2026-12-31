using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NihomeBackend.Authorization;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Services;

namespace NihomeBackend.Controllers;

/// <summary>
/// The design department head's queue of RFIs sent to Thiết kế without a named person
/// (Góp ý v2 §7 câu 3). The head may sit outside the project team, so access is by assignment.
/// </summary>
[ApiController, Authorize]
[Route("api/rfi-queue")]
[Route("api/v1/rfi-queue")]
public sealed class RfiQueueController(IRfiService service) : ControllerBase
{
    private const string Module = "construction.rfis";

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

    [HttpGet("designers"), RequirePermission(Module, "view")]
    public async Task<IActionResult> Designers(CancellationToken ct) => Ok(await service.GetDesignersAsync(ct));

    [HttpPost("{id:int}/assign"), RequirePermission(Module, "view"), Idempotency("construction.rfis.assign", requireKey: true)]
    [ReplayGuard(typeof(RfiAssignmentReplayGuard))]
    public async Task<IActionResult> Assign(int id, RfiAssignRequest request, CancellationToken ct)
    {
        if (UserId is not int userId) return Unauthorized();
        request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion);
        try
        {
            var result = await service.AssignAsync(id, request, userId, ct);
            return result is null ? NotFound() : Ok(result);
        }
        catch (ConstructionOperationException ex) { return BadRequest(new { message = ex.Message }); }
        catch (ProjectTeamOperationException ex) { return BadRequest(new { message = ex.Message }); }
    }

    private int? UserId =>
        int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub"), out var id) ? id : null;
}
