using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NihomeBackend.Authorization;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Services;

namespace NihomeBackend.Controllers;

/// <summary>007-finance FR-073, FR-074: the company tax tasks. Progress, approval and files use the task endpoints.</summary>
[ApiController]
[Route("api/finance/tax-tasks")]
[Route("api/v1/finance/tax-tasks")]
[Authorize]
// Every answer shows the records, so managing them also needs the right to see them.
[RequirePermission("finance.tax", "view")]
public sealed class TaxTasksController(ITaxTaskService service) : ControllerBase
{
    [HttpGet]
    [RequirePermission("finance.tax", "view")]
    public async Task<IActionResult> List([FromQuery] int? assigneeId, [FromQuery] string? status,
        [FromQuery] DateOnly? dueFrom, [FromQuery] DateOnly? dueTo, CancellationToken ct) =>
        Ok(await service.ListAsync(new TaxTaskQuery(assigneeId, status, dueFrom, dueTo), ct));

    [HttpGet("people")]
    [RequirePermission("finance.tax", "manage")]
    public async Task<IActionResult> People(CancellationToken ct) => Ok(await service.PeopleAsync(ct));

    [HttpPost]
    [RequirePermission("finance.tax", "manage")]
    [Idempotency("finance.tax-tasks.create", requireKey: true)]
    public Task<IActionResult> Create([FromBody] UpsertTaxTaskRequest request, CancellationToken ct) =>
        ExecuteAsync(async userId =>
            StatusCode(StatusCodes.Status201Created, await service.CreateAsync(request, userId, ct)));

    [HttpPut("{taskId:int}")]
    [RequirePermission("finance.tax", "manage")]
    public Task<IActionResult> Update(int taskId, [FromBody] UpsertTaxTaskRequest request, CancellationToken ct) =>
        ExecuteAsync(async userId =>
        {
            request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion);
            return await service.UpdateAsync(taskId, request, userId, ct) is { } task ? Ok(task) : NotFound();
        });

    [HttpDelete("{taskId:int}")]
    [RequirePermission("finance.tax", "manage")]
    public Task<IActionResult> Archive(int taskId, CancellationToken ct) =>
        ExecuteAsync(async userId =>
        {
            var rowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, null);
            return await service.ArchiveAsync(taskId, rowVersion, userId, ct) ? NoContent() : NotFound();
        });

    private async Task<IActionResult> ExecuteAsync(Func<int, Task<IActionResult>> action)
    {
        if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Unauthorized();
        try
        {
            return await action(userId);
        }
        catch (DepartmentWorkPackageScopeException)
        {
            return NotFound();
        }
        catch (DepartmentWorkPackageOperationException error)
        {
            return BadRequest(new { message = error.Message, code = error.Code, field = error.Field });
        }
        catch (CrmConcurrencyTokenException error)
        {
            return BadRequest(new { message = error.Message });
        }
        catch (CrmConcurrencyException error)
        {
            return Conflict(new { message = error.Message });
        }
    }
}
