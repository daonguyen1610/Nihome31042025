using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NihomeBackend.Authorization;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Services;
using NihomeBackend.Services.Audit;

namespace NihomeBackend.Controllers;

[ApiController, Authorize, RequirePermission("construction.hse", "view")]
[Route("api/operational-projects/{projectId:int}/hse-violations/{violationId:int}/fines")]
[Route("api/v1/operational-projects/{projectId:int}/hse-violations/{violationId:int}/fines")]
public sealed class HseFinesController(IHseFineService service, IProjectAccessService access,
    IPermissionService permissions, IApprovalDelegationService delegations, IAuditLogger audit) : ControllerBase
{
    private const string Module = "construction.hse";

    [HttpGet]
    public Task<IActionResult> List(int projectId, int violationId, CancellationToken ct) =>
        Run(projectId, async uid =>
        {
            if (!HseFineService.CanRead(await permissions.GetForUserAsync(uid, ct)))
                throw new HseViolationOperationException("Bạn không có quyền xem tiền phạt.", "HSE_FINE_FORBIDDEN");
            return await service.ListAsync(projectId, violationId, ct);
        }, ct);

    [HttpGet("contracts"), RequirePermission(Module, "confirm")]
    public Task<IActionResult> Contracts(int projectId, int violationId, CancellationToken ct) =>
        Run(projectId, _ => service.ContractsAsync(projectId, violationId, ct), ct);

    [HttpPost, RequirePermission(Module, "confirm")]
    [Idempotency("hse.fine.propose", typeof(RfqIdempotencyGuard), requireKey: true)]
    public Task<IActionResult> Propose(int projectId, int violationId, ProposeHseFineRequest request, CancellationToken ct) =>
        Run(projectId, uid => service.ProposeAsync(projectId, violationId, request, uid, ct), ct, HseFineAction.Propose);

    [HttpGet("{id:int}/approval-candidates"), RequirePermission(Module, "confirm")]
    public Task<IActionResult> Candidates(int projectId, int violationId, int id, CancellationToken ct) =>
        Run(projectId, uid => service.CandidatesAsync(projectId, violationId, id, uid, ct), ct);

    [HttpPost("{id:int}/submit"), RequirePermission(Module, "confirm")]
    [Idempotency("hse.fine.submit", typeof(RfqIdempotencyGuard), requireKey: true)]
    public Task<IActionResult> Submit(int projectId, int violationId, int id, HseFineActionRequest request, CancellationToken ct) =>
        Act(projectId, violationId, id, HseFineAction.Submit, request, ct);

    [HttpPost("{id:int}/cancel"), RequirePermission(Module, "confirm")]
    [Idempotency("hse.fine.cancel", typeof(RfqIdempotencyGuard), requireKey: true)]
    public Task<IActionResult> Cancel(int projectId, int violationId, int id, HseFineActionRequest request, CancellationToken ct) =>
        Act(projectId, violationId, id, HseFineAction.Cancel, request, ct);

    [HttpPost("{id:int}/notify"), RequirePermission(Module, "confirm")]
    [Idempotency("hse.fine.notify", typeof(RfqIdempotencyGuard), requireKey: true)]
    public Task<IActionResult> Notify(int projectId, int violationId, int id, HseFineActionRequest request, CancellationToken ct) =>
        Act(projectId, violationId, id, HseFineAction.Notify, request, ct);

    [HttpPost("{id:int}/consent"), RequirePermission(Module, "confirm")]
    [Idempotency("hse.fine.consent", typeof(RfqIdempotencyGuard), requireKey: true)]
    public Task<IActionResult> Consent(int projectId, int violationId, int id, HseFineActionRequest request, CancellationToken ct) =>
        Act(projectId, violationId, id, HseFineAction.Consent, request, ct);

    [HttpPost("{id:int}/dispute"), RequirePermission(Module, "confirm")]
    [Idempotency("hse.fine.dispute", typeof(RfqIdempotencyGuard), requireKey: true)]
    public Task<IActionResult> Dispute(int projectId, int violationId, int id, HseFineActionRequest request, CancellationToken ct) =>
        Act(projectId, violationId, id, HseFineAction.Dispute, request, ct);

    [HttpPost("{id:int}/collect"), RequirePermission("finance.payments", "manage")]
    [Idempotency("hse.fine.collect", typeof(RfqIdempotencyGuard), requireKey: true)]
    public Task<IActionResult> Collect(
        int projectId,
        int violationId,
        int id,
        HseFineActionRequest request,
        CancellationToken ct) =>
        Act(projectId, violationId, id, HseFineAction.Collect, request, ct);

    [HttpPost("{id:int}/reverse"), RequirePermission("finance.corrections", "reverse")]
    [Idempotency("hse.fine.reverse", typeof(RfqIdempotencyGuard), requireKey: true)]
    public Task<IActionResult> Reverse(
        int projectId,
        int violationId,
        int id,
        HseFineActionRequest request,
        CancellationToken ct) =>
        Act(projectId, violationId, id, HseFineAction.Reverse, request, ct);

    [HttpPost("{id:int}/decision"), RequirePermission(Module, "fine.approve")]
    [Idempotency("hse.fine.decision", typeof(RfqIdempotencyGuard), requireKey: true)]
    [DelegableDecision(PendingApprovalSources.HseFine)]
    public Task<IActionResult> Decision(int projectId, int violationId, int id, HseFineActionRequest request, CancellationToken ct)
    {
        if (request.Approved is not bool approved)
            return Task.FromResult<IActionResult>(BadRequest(new { code = "HSE_FINE_DECISION", message = "Chọn duyệt hoặc từ chối." }));
        return Act(projectId, violationId, id, approved ? HseFineAction.Approve : HseFineAction.Reject, request, ct);
    }

    [HttpPost("{id:int}/resolve"), RequirePermission(Module, "fine.approve")]
    [Idempotency("hse.fine.resolve", typeof(RfqIdempotencyGuard), requireKey: true)]
    [DelegableDecision(PendingApprovalSources.HseFine)]
    public Task<IActionResult> Resolve(int projectId, int violationId, int id, HseFineActionRequest request, CancellationToken ct) =>
        Act(projectId, violationId, id, HseFineAction.Resolve, request, ct);

    private Task<IActionResult> Act(int projectId, int violationId, int id, HseFineAction action,
        HseFineActionRequest request, CancellationToken ct)
    {
        request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion);
        return Run(projectId, uid =>
        {
            Task<HseFineResponse?> Apply(int actor) => service.ActAsync(projectId, violationId, id, action, request, uid, actor, ct);
            return action is HseFineAction.Approve or HseFineAction.Reject or HseFineAction.Resolve
                ? delegations.DecideAsync(uid, PendingApprovalSources.HseFine, id,
                    action == HseFineAction.Resolve ? ApprovalDelegationActions.Resolve :
                        ApprovalDelegationActions.Of(action == HseFineAction.Approve), Apply, ct)
                : Apply(uid);
        }, ct, action);
    }

    private async Task<IActionResult> Run<T>(int projectId, Func<int, Task<T>> operation, CancellationToken ct,
        HseFineAction? action = null)
    {
        if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub"), out var uid))
            return Unauthorized();
        if (!await access.CanViewOperationalProjectAsync(uid, projectId, ct)) return NotFound();
        try
        {
            var result = await operation(uid);
            if (result is null) return NotFound();
            if (action != null && result is HseFineResponse fine)
                audit.Log(new AuditEvent
                {
                    Action = "hse.fine." + action.ToString()!.ToLowerInvariant(),
                    OldValue = fine.PreviousNotice,
                    NewValue = action == HseFineAction.Notify
                        ? new { fine.NotifiedOn, fine.ReplyDueOn, fine.ConsentDocumentId }
                        : null,
                    ResourceType = nameof(HseFine),
                    ResourceId = fine.Id.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    Message = $"HSE fine {fine.Id} changed in project {projectId}.",
                });
            return Ok(result);
        }
        catch (HseViolationOperationException ex)
        {
            return StatusCode(ex.Code is "HSE_FINE_NOT_APPROVER" or "HSE_FINE_FORBIDDEN" ? 403 : 400,
                new { code = ex.Code, message = ex.Message });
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
