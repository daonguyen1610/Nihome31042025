using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NihomeBackend.Authorization;
using NihomeBackend.Services;

namespace NihomeBackend.Controllers;

/// <summary>Project profit and cost against the BOQ (007-finance FR-055 to FR-060).</summary>
[ApiController]
[Route("api/finance/project-profit")]
[Route("api/v1/finance/project-profit")]
[Authorize]
[RequirePermission("finance.profit", "view")]
public sealed class ProjectProfitController(IProjectProfitService service) : ControllerBase
{
    [HttpGet]
    public Task<IActionResult> List([FromQuery] int year, CancellationToken ct) =>
        Execute(async userId => await service.ListAsync(year, userId, ct));

    [HttpGet("{projectId:int}")]
    public Task<IActionResult> Get(int projectId, [FromQuery] int year, CancellationToken ct) =>
        Execute(async userId => await service.GetAsync(projectId, year, userId, ct));

    [HttpGet("{projectId:int}/cost")]
    public Task<IActionResult> GetCost(int projectId, CancellationToken ct) =>
        Execute(async userId => await service.GetCostAsync(projectId, userId, ct));

    private async Task<IActionResult> Execute(Func<int, Task<object?>> read)
    {
        var raw = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");
        if (!int.TryParse(raw, out var userId)) return Unauthorized();
        try
        {
            return await read(userId) is { } result ? Ok(result) : NotFound();
        }
        catch (FinanceOperationException ex)
        {
            return StatusCode(ex.Status, new { code = ex.Code, message = ex.Message, @params = ex.Values });
        }
    }
}
