using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Authorization;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Services;

namespace NihomeBackend.Controllers;

/// <summary>
/// Phiếu nhân sự nội bộ (PH-14): tuyển dụng, nghỉ phép, nghỉ việc. Separate from the public
/// website's recruitment.
/// </summary>
[ApiController]
[Route("api/hr-requests")]
[Route("api/v1/hr-requests")]
[Authorize]
[RequirePermission(Module, "view")]
public sealed class HrRequestsController(IHrRequestService service, IApprovalDelegationService delegations) : ControllerBase
{
    private const string Module = "hr.requests";
    private const string Resignations = "hr.resignations";

    [HttpGet]
    public Task<IActionResult> List([FromQuery] HrRequestType? type, [FromQuery] HrRequestStatus? status,
        [FromQuery] string? search, [FromQuery] int skip, [FromQuery] int take, CancellationToken ct) =>
        Run(userId => service.ListAsync(userId, type, status, search, skip, take, ct));

    [HttpGet("{id:int}")]
    public Task<IActionResult> Get(int id, CancellationToken ct) => Run(userId => service.GetAsync(id, userId, ct));

    [HttpGet("calendar")]
    public Task<IActionResult> Calendar([FromQuery] string? from, [FromQuery] string? to,
        [FromQuery] string? lang, CancellationToken ct) =>
        Run(userId => service.CalendarAsync(userId, from, to, lang ?? "vi", ct));

    [HttpGet("approval-chain")]
    public Task<IActionResult> Chain([FromQuery] HrRequestType type, CancellationToken ct) =>
        Run(userId => service.ChainAsync(type, userId, ct));

    /// <summary>Department heads who may receive what a leaver still holds.</summary>
    [HttpGet("people")]
    public Task<IActionResult> Receivers([FromQuery] int leaverUserId, CancellationToken ct) =>
        Run(_ => service.ReceiversAsync(leaverUserId, ct));

    [HttpPost]
    public Task<IActionResult> Create(HrRequestUpsertRequest request, CancellationToken ct) =>
        Run(userId => service.CreateAsync(request, userId, ct));

    [HttpPut("{id:int}")]
    public Task<IActionResult> Resubmit(int id, HrRequestUpsertRequest request, CancellationToken ct) => Run(userId =>
    {
        request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion);
        return service.ResubmitAsync(id, request, userId, ct);
    });

    [HttpPost("{id:int}/decision")]
    [DelegableDecision(PendingApprovalSources.HrRequest)]
    public Task<IActionResult> Decide(int id, HrDecisionRequest request, CancellationToken ct) => Run(userId =>
    {
        request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion);
        var action = request.Action switch
        {
            HrDecisionAction.Approve => ApprovalDelegationActions.Approve,
            HrDecisionAction.Return => ApprovalDelegationActions.Return,
            _ => ApprovalDelegationActions.Reject,
        };
        return delegations.DecideAsync(userId, PendingApprovalSources.HrRequest, id, action,
            actor => service.DecideAsync(id, request, actor, userId, ct), ct);
    });

    [HttpPost("{id:int}/withdraw")]
    public Task<IActionResult> Withdraw(int id, HrRequestNoteRequest request, CancellationToken ct) => Run(userId =>
        service.WithdrawAsync(id, CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion), userId, ct));

    [HttpPost("{id:int}/cancel-approved-leave")]
    [RequirePermission("hr.leave", HrRequestService.ManageApprovedLeaveAction)]
    public Task<IActionResult> CancelApprovedLeave(int id, HrRequestNoteRequest request, CancellationToken ct) =>
        CorrectApprovedLeave(id, request, returnForCorrection: false, ct);

    [HttpPost("{id:int}/return-approved-leave")]
    [RequirePermission("hr.leave", HrRequestService.ManageApprovedLeaveAction)]
    public Task<IActionResult> ReturnApprovedLeave(int id, HrRequestNoteRequest request, CancellationToken ct) =>
        CorrectApprovedLeave(id, request, returnForCorrection: true, ct);

    private Task<IActionResult> CorrectApprovedLeave(int id, HrRequestNoteRequest request, bool returnForCorrection,
        CancellationToken ct) => Run(userId =>
    {
        request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion);
        return service.CorrectApprovedLeaveAsync(id, request, userId, returnForCorrection, ct);
    });

    [HttpPost("{id:int}/cancel")]
    [RequirePermission(Resignations, "manage")]
    public Task<IActionResult> Cancel(int id, HrRequestNoteRequest request, CancellationToken ct) => Run(userId =>
    {
        request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion);
        return service.CancelAsync(id, request, userId, ct);
    });

    [HttpPut("{id:int}/receiver")]
    [RequirePermission(Resignations, "manage")]
    public Task<IActionResult> Receiver(int id, HrReceiverRequest request, CancellationToken ct) => Run(userId =>
    {
        request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion);
        return service.SetReceiverAsync(id, request, userId, ct);
    });

    [HttpPost("{id:int}/resignation-decision")]
    [RequirePermission(Resignations, "manage")]
    public Task<IActionResult> ResignationDecision(int id, HrResignationDecisionRequest request, CancellationToken ct) =>
        Run(userId =>
        {
            request.RowVersion = CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion);
            return service.RecordDecisionAsync(id, request, userId, ct);
        });

    [HttpPost("{id:int}/drive-access-removed")]
    [RequirePermission(Resignations, "confirm-access")]
    public Task<IActionResult> DriveRemoved(int id, HrRequestNoteRequest request, CancellationToken ct) => Run(userId =>
        service.ConfirmDriveRemovedAsync(id, CrmConcurrency.ResolveRequiredRequestToken(Request, request.RowVersion), userId, ct));

    private async Task<IActionResult> Run<T>(Func<int, Task<T>> action)
    {
        if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub"), out var userId))
            return Unauthorized();
        try
        {
            var result = await action(userId);
            return result is null ? NotFound() : Ok(result);
        }
        catch (HrRequestException error) { return Refused(error.Status, error.Code, error.Message); }
        catch (CrmConcurrencyException error) { return Refused(StatusCodes.Status409Conflict, "HR_CONFLICT", error.Message); }
        catch (CrmConcurrencyTokenException error) { return Refused(StatusCodes.Status400BadRequest, "HR_ROW_VERSION", error.Message); }
        catch (DbUpdateException)
        {
            return Refused(StatusCodes.Status409Conflict, "HR_CONFLICT", "Có người khác vừa lưu phiếu. Tải lại rồi thử lại.");
        }
    }

    private ObjectResult Refused(int status, string code, string message) => StatusCode(status, new { code, message });
}
