using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NihomeBackend.Services;

namespace NihomeBackend.Controllers;

[ApiController, Authorize]
[Route("api/procurement/registers")]
[Route("api/v1/procurement/registers")]
public sealed class ProcurementRegistersController(IProcurementRegisterService service) : ControllerBase
{
    [HttpGet("{register}")]
    public async Task<ActionResult<ProcurementRegisterPage>> List(string register,
        [FromQuery] ConstructionRegisterQuery parameters, CancellationToken ct)
    {
        if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub"), out var userId))
            return Unauthorized();

        var page = await service.ListAsync(register, parameters, userId, ct);
        return page is null ? Forbid() : Ok(page);
    }
}
