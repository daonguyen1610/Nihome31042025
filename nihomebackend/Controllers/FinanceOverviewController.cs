using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NihomeBackend.Authorization;
using NihomeBackend.Services;

namespace NihomeBackend.Controllers;

/// <summary>007-finance FR-066 to FR-068: the company figures of the finance overview.</summary>
[ApiController]
[Route("api/finance/overview")]
[Route("api/v1/finance/overview")]
[Authorize]
public sealed class FinanceOverviewController(IFinanceOverviewService service) : ControllerBase
{
    [HttpGet("contracts")]
    [RequirePermission("crm.contracts", "view")]
    public async Task<IActionResult> Contracts(CancellationToken ct)
    {
        if (UserId() is not int userId) return Unauthorized();
        return await service.ContractsAsync(userId, ct) is { } overview ? Ok(overview) : Forbid();
    }

    [HttpGet("cash")]
    [RequirePermission("finance.cashflow", "view")]
    [RequirePermission("finance.cashflow", "view.all")]
    public async Task<IActionResult> Cash([FromQuery] int year, CancellationToken ct)
    {
        if (UserId() is not int userId) return Unauthorized();
        try
        {
            return Ok(await service.CashAsync(year, userId, ct));
        }
        catch (FinanceOperationException error)
        {
            return StatusCode(error.Status, new { code = error.Code, message = error.Message, @params = error.Values });
        }
    }

    private int? UserId() =>
        int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;
}
