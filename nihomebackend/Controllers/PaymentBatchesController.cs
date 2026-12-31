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

/// <summary>Đợt chi tuần (HD-03): khóa và trình, BGĐ duyệt hoặc trả lại từng khoản, xuất Excel.</summary>
[ApiController, Authorize]
[Route("api/finance/payment-batches")]
[Route("api/v1/finance/payment-batches")]
public sealed class PaymentBatchesController(
    IPaymentBatchService service, IApprovalDelegationService delegations, IAuditLogger audit) : ControllerBase
{
    private const string Module = PaymentBatchService.Module;

    [HttpGet, RequirePermission(Module, "view")]
    public Task<IActionResult> Board(CancellationToken ct) => Run(uid => service.GetBoardAsync(uid, ct)!);

    [HttpGet("{id:int}"), RequirePermission(Module, "view")]
    public Task<IActionResult> Get(int id, CancellationToken ct) => Run(uid => service.GetAsync(id, uid, ct));

    [HttpGet("approvers"), RequirePermission(Module, "submit-batch")]
    public Task<IActionResult> Approvers([FromQuery] int? batchId, CancellationToken ct) =>
        Run(uid => service.ListApproversAsync(batchId, uid, ct));

    [HttpPost, RequirePermission(Module, "submit-batch"), Idempotency("finance.payment-batches.submit", requireKey: true)]
    public Task<IActionResult> Submit(PaymentBatchSubmitRequest request, CancellationToken ct) =>
        Run(uid => service.SubmitAsync(request, uid, ct)!, "finance.payment-batch.submit");

    [HttpPost("{id:int}/approver"), RequirePermission(Module, "submit-batch"),
     Idempotency("finance.payment-batches.reassign", requireKey: true)]
    public Task<IActionResult> Reassign(int id, PaymentBatchApproverRequest request, CancellationToken ct)
    {
        request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion);
        return Run(uid => service.ReassignAsync(id, request, uid, ct), "finance.payment-batch.reassign");
    }

    // No permission attribute: the service checks the approve right of the decider, who is the delegator when a delegate acts.
    [HttpPost("{id:int}/items/{itemId:int}/decision"), Idempotency("finance.payment-batches.decide", requireKey: true)]
    [DelegableDecision(PendingApprovalSources.PaymentBatch)]
    [ReplayGuard(typeof(PaymentBatchReplayGuard))]
    public Task<IActionResult> Decide(int id, int itemId, PaymentBatchDecisionRequest request, CancellationToken ct)
    {
        request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion);
        return Run(uid => delegations.DecideAsync(uid, PendingApprovalSources.PaymentBatch, id,
            ApprovalDelegationActions.Of(request.Approved),
            actor => service.DecideAsync(id, itemId, request, actor, uid, ct), ct), "finance.payment-batch.decision");
    }

    [HttpGet("{id:int}/export"), RequirePermission(Module, "view")]
    public async Task<IActionResult> Export(int id, CancellationToken ct)
    {
        if (!TryGetUserId(out var userId)) return Unauthorized();
        var file = await service.ExportAsync(id, userId, ct);
        return file is { } value ? File(value.Content, PaymentBatchWorkbook.ContentType, value.FileName) : NotFound();
    }

    private bool TryGetUserId(out int userId) =>
        int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub"), out userId);

    private async Task<IActionResult> Run<T>(Func<int, Task<T?>> action, string? auditAction = null) where T : class
    {
        if (!TryGetUserId(out var userId)) return Unauthorized();
        try
        {
            var value = await action(userId);
            if (value is null) return NotFound();
            if (auditAction is not null && value is PaymentBatchResponse batch)
                audit.Log(new AuditEvent
                {
                    Action = auditAction,
                    ResourceType = EntityTypes.PaymentBatch,
                    ResourceId = batch.Id.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    Message = "Weekly payment run changed.",
                    NewValue = value,
                });
            return Ok(value);
        }
        catch (ContractValidationException ex) when (ApprovalEmailErrors.BodyOf(ex) is { } body) { return BadRequest(body); }
        catch (FinanceOperationException ex) { return StatusCode(ex.Status, new { code = ex.Code, message = ex.Message, @params = ex.Values }); }
        catch (Exception ex) when (SqlErrors.IsDeadlock(ex)) { return Conflict(new { code = SqlErrors.RetryCode, message = SqlErrors.RetryMessage }); }
    }
}
