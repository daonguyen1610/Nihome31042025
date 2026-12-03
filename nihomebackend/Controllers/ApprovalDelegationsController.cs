using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Services;

namespace NihomeBackend.Controllers;

/// <summary>
/// Ủy quyền duyệt: an approver hands their approvals to a colleague of the same role for a date range.
/// Everyone manages their own; holders of <see cref="ApprovalDelegationService.ManagePermission"/> manage everyone's.
/// </summary>
[ApiController]
[Route("api/approval-delegations")]
[Route("api/v1/approval-delegations")]
[Authorize]
public sealed class ApprovalDelegationsController(IApprovalDelegationService service) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<ApprovalDelegationListResponse>> List(CancellationToken ct) =>
        Ok(await service.ListAsync(UserId(), ct));

    /// <summary>People who may receive the delegation: active, same role (and department for a department role).</summary>
    [HttpGet("candidates")]
    public Task<ActionResult<IReadOnlyList<ApprovalDelegationPersonResponse>>> Candidates(
        [FromQuery] int? delegatorUserId, CancellationToken ct) =>
        Execute(() => service.CandidatesAsync(UserId(), delegatorUserId, ct));

    /// <summary>People an administrator can create a delegation for.</summary>
    [HttpGet("delegators")]
    public Task<ActionResult<IReadOnlyList<ApprovalDelegationPersonResponse>>> Delegators(CancellationToken ct) =>
        Execute(() => service.DelegatorsAsync(UserId(), ct));

    [HttpPost]
    public Task<ActionResult<ApprovalDelegationResponse>> Create(CreateApprovalDelegationRequest request, CancellationToken ct) =>
        Execute(() => service.CreateAsync(UserId(), request, ct));

    [HttpPost("{id:int}/revoke")]
    public async Task<ActionResult<ApprovalDelegationResponse>> Revoke(int id, CancellationToken ct)
    {
        try
        {
            var result = await service.RevokeAsync(UserId(), id, ct);
            return result is null ? NotFound() : Ok(result);
        }
        catch (ApprovalDelegationException exception) { return Refused(exception); }
    }

    private async Task<ActionResult<T>> Execute<T>(Func<Task<T>> operation)
    {
        try { return Ok(await operation()); }
        catch (ApprovalDelegationException exception) { return Refused(exception); }
    }

    private ObjectResult Refused(ApprovalDelegationException exception) =>
        StatusCode(exception.Forbidden ? StatusCodes.Status403Forbidden : StatusCodes.Status400BadRequest,
            new { code = exception.Code, message = exception.Message });

    // [Authorize] guarantees an authenticated numeric user id.
    private int UserId() => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub")!);
}
