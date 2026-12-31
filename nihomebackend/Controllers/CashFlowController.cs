using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NihomeBackend.Authorization;
using NihomeBackend.Constants;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Services;
using NihomeBackend.Services.Audit;

namespace NihomeBackend.Controllers;

[ApiController]
[Route("api/finance/cash-flow")]
[Route("api/v1/finance/cash-flow")]
[Authorize]
[RequirePermission("finance.cashflow", "view")]
public sealed class CashFlowController(ICashFlowService service, SiteSettingsService settings, IAuditLogger audit)
    : ControllerBase
{
    [HttpGet]
    public Task<IActionResult> List([FromQuery] int year, CancellationToken ct) =>
        Execute(async userId => Ok(await service.ListAsync(year, userId, ct)));

    [HttpGet("{projectId:int}")]
    public Task<IActionResult> Get(int projectId, [FromQuery] int year, CancellationToken ct) =>
        Execute(async userId => await service.GetAsync(projectId, year, userId, ct) is { } report
            ? Ok(report)
            : NotFound());

    [HttpGet("{projectId:int}/export")]
    public Task<IActionResult> Export(int projectId, [FromQuery] int year, CancellationToken ct) =>
        Execute(async userId => await service.GetAsync(projectId, year, userId, ct) is { } report
            ? File(CashFlowWorkbook.Build(report), CashFlowWorkbook.ContentType,
                $"dong-tien-{report.Project.ProjectCode}-{year}.xlsx")
            : NotFound());

    [HttpGet("vouchers")]
    public Task<IActionResult> ListVouchers([FromQuery] DateOnly from, [FromQuery] DateOnly to,
        [FromServices] IVoucherService vouchers, CancellationToken ct) =>
        Execute(async userId => Ok(await vouchers.ListAsync(from, to, userId, ct)));

    [HttpGet("entry-contracts")]
    [RequirePermission("finance.payments", "manage")]
    public Task<IActionResult> EntryContracts([FromQuery] ContractDirection direction,
        [FromServices] IVoucherService vouchers, [FromServices] IPermissionService permissions, CancellationToken ct) =>
        Execute(async userId =>
        {
            if (direction == ContractDirection.Upstream && !await permissions.HasAsync(userId, "crm.contracts.view", ct))
                return Forbid();
            return Ok(await vouchers.EntryContractsAsync(direction, userId, ct));
        });

    [HttpGet("vouchers/export")]
    public Task<IActionResult> ExportVouchers([FromQuery] DateOnly from, [FromQuery] DateOnly to, CancellationToken ct) =>
        Execute(async userId =>
        {
            var vouchers = await service.VouchersAsync(from, to, userId, ct);
            var layout = await settings.GetAccountingLayoutAsync(ct);
            return File(AccountingExport.Build(layout, vouchers), CashFlowWorkbook.ContentType,
                $"phieu-thu-chi-{from:yyyyMMdd}-{to:yyyyMMdd}.xlsx");
        });

    [HttpGet("vouchers/layout")]
    public async Task<IActionResult> GetVoucherLayout(CancellationToken ct) =>
        Ok(await settings.GetAccountingLayoutAsync(ct));

    [HttpPut("vouchers/layout")]
    [RequirePermission("system.settings", "manage")]
    public Task<IActionResult> SaveVoucherLayout(AccountingLayout request, CancellationToken ct) =>
        Execute(async _ =>
        {
            var previous = await settings.GetAccountingLayoutAsync(ct);
            var result = await settings.UpdateAccountingLayoutAsync(request, ct);
            audit.Log(new AuditEvent
            {
                Action = "finance.accounting-layout.update",
                ResourceType = "SiteSettings",
                Message = "Columns of the accounting export saved.",
                OldValue = previous,
                NewValue = result,
            });
            return Ok(result);
        });

    [HttpPut("{projectId:int}/opening")]
    [RequirePermission("finance.payments", "manage")]
    public Task<IActionResult> SaveOpening(int projectId, CashOpeningRequest request, CancellationToken ct) =>
        Execute(async userId =>
        {
            var result = await service.SaveOpeningAsync(projectId, request, userId, ct);
            if (result is null) return NotFound();
            audit.Log(new AuditEvent
            {
                Action = "finance.cashflow.opening",
                ResourceType = EntityTypes.OperationalProject,
                ResourceId = projectId.ToString(System.Globalization.CultureInfo.InvariantCulture),
                Message = $"Opening cash balance of project #{projectId} saved.",
                NewValue = result,
            });
            return Ok(result);
        });

    private async Task<IActionResult> Execute(Func<int, Task<IActionResult>> operation)
    {
        var raw = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");
        if (!int.TryParse(raw, out var userId)) return Unauthorized();
        try
        {
            return await operation(userId);
        }
        catch (FinanceOperationException ex)
        {
            return StatusCode(ex.Status, new { code = ex.Code, message = ex.Message, @params = ex.Values });
        }
        catch (Exception ex) when (SqlErrors.IsDeadlock(ex))
        {
            return Conflict(new { code = SqlErrors.RetryCode, message = SqlErrors.RetryMessage });
        }
    }
}
