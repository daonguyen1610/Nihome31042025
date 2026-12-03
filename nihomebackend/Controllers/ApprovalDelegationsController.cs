using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NihomeBackend.Authorization;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Services;

namespace NihomeBackend.Controllers;

/// <summary>
/// Ủy quyền duyệt: an approver hands their approvals to a colleague of the same role for a date range.
/// Everyone manages their own from Việc của tôi (work packages view right); ADMIN manages everyone's.
/// The two record endpoints serve the decision pages of every flow and check access themselves.
/// </summary>
[ApiController]
[Route("api/approval-delegations")]
[Route("api/v1/approval-delegations")]
[Authorize]
public sealed class ApprovalDelegationsController(IApprovalDelegationService service) : ControllerBase
{
    [HttpGet]
    [RequirePermission("work.packages", "view")]
    public async Task<ActionResult<ApprovalDelegationListResponse>> List(CancellationToken ct) =>
        Ok(await service.ListAsync(UserId(), ct));

    /// <summary>People who may receive the delegation: active, same role (and department for a department role).</summary>
    [HttpGet("candidates")]
    [RequirePermission("work.packages", "view")]
    public Task<ActionResult<IReadOnlyList<ApprovalDelegationPersonResponse>>> Candidates(
        [FromQuery] int? delegatorUserId, CancellationToken ct) =>
        Execute(() => service.CandidatesAsync(UserId(), delegatorUserId, ct));

    /// <summary>People an administrator can create a delegation for.</summary>
    [HttpGet("delegators")]
    [RequirePermission("work.packages", "view")]
    public Task<ActionResult<IReadOnlyList<ApprovalDelegationPersonResponse>>> Delegators(CancellationToken ct) =>
        Execute(() => service.DelegatorsAsync(UserId(), ct));

    [HttpPost]
    [RequirePermission("work.packages", "view")]
    public Task<ActionResult<ApprovalDelegationResponse>> Create(CreateApprovalDelegationRequest request, CancellationToken ct) =>
        Execute(() => service.CreateAsync(UserId(), request, ct));

    [HttpPost("{id:int}/revoke")]
    [RequirePermission("work.packages", "view")]
    public async Task<ActionResult<ApprovalDelegationResponse>> Revoke(int id, CancellationToken ct)
    {
        try
        {
            var result = await service.RevokeAsync(UserId(), id, ct);
            return result is null ? NotFound() : Ok(result);
        }
        catch (ApprovalDelegationException exception) { return Refused(exception); }
    }

    /// <summary>The records the caller decides today for an away approver; decision pages show their buttons for these.</summary>
    [HttpGet("on-behalf")]
    public async Task<ActionResult<IReadOnlyList<ApprovalDelegationOnBehalfResponse>>> OnBehalf(CancellationToken ct) =>
        Ok(await service.OnBehalfAsync(UserId(), ct));

    /// <summary>The "duyệt thay" history of one record, for people with the view right of its flow.</summary>
    [HttpGet("uses")]
    public async Task<ActionResult<IReadOnlyList<ApprovalDelegationRecordUseResponse>>> Uses(
        [FromQuery] string source, [FromQuery] int recordId, CancellationToken ct) =>
        Ok(await service.UsesAsync(UserId(), source, recordId, ct));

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
