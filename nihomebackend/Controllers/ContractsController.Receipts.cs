using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Authorization;
using NihomeBackend.Constants;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Services;
using NihomeBackend.Services.Audit;

namespace NihomeBackend.Controllers;

public partial class ContractsController
{
    [HttpGet("{id:int}/receipts")]
    [RequirePermission("crm.contracts", "view")]
    public async Task<IActionResult> Receipts(int id, [FromServices] IContractReceiptService receipts, CancellationToken ct)
    {
        if (GetUserId() is not int userId) return Unauthorized();
        if (!await CashRules.CanViewReceiptsAsync(permissions, userId, ct)) return Forbid();
        return await CanSeeContractAsync(id, ct) ? Ok(await receipts.ListAsync(id, ct)) : NotFound();
    }

    [HttpPost("{id:int}/receipts")]
    [RequirePermission("finance.payments", "manage")]
    [Idempotency("finance.receipts.record", requireKey: true, atomic: true)]
    [ReplayGuard(typeof(ContractReplayGuard), Operation = "Receipts")]
    public Task<IActionResult> RecordReceipt(int id, RecordReceiptRequest request,
        [FromServices] IContractReceiptService receipts, CancellationToken ct) =>
        ChangeReceipt(id, "record", (userId, canChange) => receipts.RecordAsync(id, request, userId, canChange, ct), ct);

    [HttpPost("{id:int}/receipts/{receiptId:int}/verify")]
    [RequirePermission("finance.payments", "manage")]
    [Idempotency("finance.receipts.verify", requireKey: true)]
    [ReplayGuard(typeof(ContractReplayGuard), Operation = "Receipts")]
    public Task<IActionResult> VerifyReceipt(int id, int receiptId, VerifyReceiptRequest request,
        [FromServices] IContractReceiptService receipts, CancellationToken ct) =>
        ChangeReceipt(id, "verify", (userId, canChange) => receipts.VerifyAsync(id, receiptId, request with
        {
            RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion),
        }, userId, canChange, ct), ct);

    [HttpPost("{id:int}/receipts/{receiptId:int}/reverse")]
    [RequirePermission("finance.corrections", "reverse")]
    [Idempotency("finance.receipts.reverse", requireKey: true)]
    [ReplayGuard(typeof(ContractReplayGuard), Operation = "Receipts")]
    public Task<IActionResult> ReverseReceipt(int id, int receiptId, CashReversalRequest request,
        [FromServices] IContractReceiptService receipts, CancellationToken ct) =>
        ChangeReceipt(id, "reverse", (userId, canChange) => receipts.ReverseAsync(id, receiptId, request with
        {
            RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion),
        }, userId, canChange, ct), ct);

    private async Task<IActionResult> ChangeReceipt(int id, string action,
        Func<int, Func<CancellationToken, Task<bool>>, Task<ContractReceiptResponse?>> operation, CancellationToken ct)
    {
        if (GetUserId() is not int userId) return Unauthorized();
        if (!await permissions.HasAsync(userId, "crm.contracts.view", ct)) return Forbid();
        async Task<bool> CanChange(CancellationToken token)
        {
            return await ContractAccess.CanChangeReceiptsAsync(db, projectAccess, id, userId, token);
        }
        try
        {
            var result = await operation(userId, CanChange);
            if (result is null) return NotFound();
            IdempotencyAttribute.AfterCommit(HttpContext, () => audit.Log(new AuditEvent
            {
                Action = $"finance.receipt.{action}",
                ResourceType = EntityTypes.Contract,
                ResourceId = id.ToString(),
                Message = $"Contract #{id} receipt #{result.Id} {action}.",
                NewValue = result,
            }));
            return Ok(result);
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
