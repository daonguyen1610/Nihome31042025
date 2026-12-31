using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NihomeBackend.Authorization;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Services;

namespace NihomeBackend.Controllers;

/// <summary>Cổng 6 (bàn giao và quyết toán) và cổng 7 (đóng dự án) của dự án (QT-06 bước 6, QT-07 bước 6, Q-06).</summary>
[ApiController, Authorize]
[Route("api/operational-projects/{projectId:int}/closure")]
[Route("api/v1/operational-projects/{projectId:int}/closure")]
public sealed class ProjectClosureController(IProjectClosureService service, IApprovalDelegationService delegations) : ControllerBase
{
    private const string Module = ProjectClosureService.Module;

    [HttpGet, RequirePermission("operations.projects", "view")]
    public Task<IActionResult> Get(int projectId, CancellationToken ct, [FromQuery] ProjectClosureGateKind gate = ProjectClosureGateKind.HandoverSettlement) =>
        Run(uid => service.GetAsync(projectId, gate, uid, ct));

    [HttpGet("approvers"), RequirePermission(Module, "submit")]
    public Task<IActionResult> Approvers(int projectId, CancellationToken ct) => Run(uid => service.ListApproversAsync(projectId, uid, ct));

    [HttpPost("submit"), RequirePermission(Module, "submit"), Idempotency("operations.closure.submit", requireKey: true)]
    public Task<IActionResult> Submit(int projectId, ClosureSubmitRequest request, CancellationToken ct) =>
        Run(uid => service.SubmitAsync(projectId, request, uid, ct));

    // No permission attribute: the service checks the approve right of the decider, who is the delegator when a delegate acts.
    [HttpPost("{gateId:int}/decision"), Idempotency("operations.closure.decide", requireKey: true)]
    [DelegableDecision(PendingApprovalSources.ProjectClosure)]
    [ReplayGuard(typeof(ProjectClosureReplayGuard))]
    public Task<IActionResult> Decide(int projectId, int gateId, ClosureDecisionRequest request, CancellationToken ct)
    {
        request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion);
        return Run(uid => delegations.DecideAsync(uid, PendingApprovalSources.ProjectClosure, gateId, ApprovalDelegationActions.Of(request.Approve),
            actor => service.DecideAsync(projectId, gateId, request, actor, ct, uid), ct));
    }

    private static readonly Dictionary<string, int> StatusByCode = new()
    {
        ["CLOSURE_NOT_APPROVER"] = StatusCodes.Status403Forbidden,
        ["CLOSURE_STATE_INVALID"] = StatusCodes.Status409Conflict,
        ["CLOSURE_GATE_ALREADY_OPEN"] = StatusCodes.Status409Conflict,
    };

    private async Task<IActionResult> Run<T>(Func<int, Task<T>> action)
    {
        if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub"), out var userId)) return Unauthorized();
        try
        {
            var value = await action(userId);
            return value is null ? NotFound() : Ok(value);
        }
        catch (ContractValidationException ex) when (ApprovalEmailErrors.BodyOf(ex) is { } body) { return BadRequest(body); }
        catch (ProjectClosureException ex) { return StatusCode(StatusByCode.GetValueOrDefault(ex.Code, StatusCodes.Status400BadRequest), new { code = ex.Code, message = ex.Message, missing = ex.Missing }); }
    }
}
