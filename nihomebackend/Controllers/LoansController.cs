using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NihomeBackend.Authorization;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Services;

namespace NihomeBackend.Controllers;

/// <summary>007-finance FR-075 to FR-078: the loans of the company.</summary>
[ApiController]
[Route("api/finance/loans")]
[Route("api/v1/finance/loans")]
[Authorize]
// Every answer shows the records, so managing them also needs the right to see them.
[RequirePermission("finance.loans", "view")]
public sealed class LoansController(ILoanService service) : ControllerBase
{
    [HttpGet]
    [RequirePermission("finance.loans", "view")]
    public async Task<IActionResult> List(CancellationToken ct) => Ok(await service.ListAsync(ct));

    [HttpGet("people")]
    [RequirePermission("finance.loans", "manage")]
    public async Task<IActionResult> People(CancellationToken ct) => Ok(await service.PeopleAsync(ct));

    [HttpGet("{id:int}")]
    [RequirePermission("finance.loans", "view")]
    public async Task<IActionResult> Get(int id, CancellationToken ct) => Found(await service.GetAsync(id, ct));

    [HttpGet("{id:int}/history")]
    [RequirePermission("finance.loans", "view")]
    public async Task<IActionResult> History(int id, CancellationToken ct) => Found(await service.HistoryAsync(id, ct));

    [HttpPost]
    [RequirePermission("finance.loans", "manage")]
    [Idempotency("finance.loans.create", requireKey: true)]
    public Task<IActionResult> Create([FromBody] UpsertLoanRequest request, CancellationToken ct) =>
        ExecuteAsync(async userId =>
            StatusCode(StatusCodes.Status201Created, await service.CreateAsync(request, userId, ct)));

    [HttpPut("{id:int}")]
    [RequirePermission("finance.loans", "manage")]
    public Task<IActionResult> Update(int id, [FromBody] UpsertLoanRequest request, CancellationToken ct) =>
        ExecuteAsync(async userId => Found(await service.UpdateAsync(
            id, request with { RowVersion = Token(request.RowVersion) }, userId, ct)));

    [HttpPost("{id:int}/cancel")]
    [RequirePermission("finance.loans", "manage")]
    public Task<IActionResult> Cancel(int id, [FromBody] LoanActionRequest request, CancellationToken ct) =>
        ExecuteAsync(async userId => Found(await service.CancelAsync(
            id, request with { RowVersion = Token(request.RowVersion) }, userId, ct)));

    [HttpPost("{id:int}/settle")]
    [RequirePermission("finance.loans", "manage")]
    public Task<IActionResult> Settle(int id, [FromBody] LoanActionRequest request, CancellationToken ct) =>
        ExecuteAsync(async userId => Found(await service.SettleAsync(
            id, request with { RowVersion = Token(request.RowVersion) }, userId, ct)));

    [HttpPost("{id:int}/drawdowns")]
    [RequirePermission("finance.loans", "manage")]
    [Idempotency("finance.loans.drawdown", requireKey: true)]
    public Task<IActionResult> AddDrawdown(int id, [FromBody] UpsertLoanDrawdownRequest request, CancellationToken ct) =>
        ExecuteAsync(async userId => Found(await service.SaveDrawdownAsync(
            id, null, request with { RowVersion = Token(request.RowVersion) }, userId, ct)));

    [HttpPut("{id:int}/drawdowns/{drawdownId:int}")]
    [RequirePermission("finance.loans", "manage")]
    public Task<IActionResult> UpdateDrawdown(int id, int drawdownId, [FromBody] UpsertLoanDrawdownRequest request,
        CancellationToken ct) =>
        ExecuteAsync(async userId => Found(await service.SaveDrawdownAsync(
            id, drawdownId, request with { RowVersion = Token(request.RowVersion) }, userId, ct)));

    [HttpPost("{id:int}/drawdowns/{drawdownId:int}/cancel")]
    [RequirePermission("finance.loans", "manage")]
    public Task<IActionResult> CancelDrawdown(int id, int drawdownId, [FromBody] LoanActionRequest request,
        CancellationToken ct) =>
        ExecuteAsync(async userId => Found(await service.CancelDrawdownAsync(
            id, drawdownId, request with { RowVersion = Token(request.RowVersion) }, userId, ct)));

    [HttpPut("{id:int}/drawdowns/{drawdownId:int}/schedule")]
    [RequirePermission("finance.loans", "manage")]
    public Task<IActionResult> Schedule(int id, int drawdownId, [FromBody] LoanScheduleRequest request,
        CancellationToken ct) =>
        ExecuteAsync(async userId => Found(await service.ReplaceScheduleAsync(
            id, drawdownId, request with { RowVersion = Token(request.RowVersion) }, userId, ct)));

    [HttpPost("{id:int}/drawdowns/{drawdownId:int}/repayments")]
    [RequirePermission("finance.loans", "manage")]
    [Idempotency("finance.loans.repayment", requireKey: true, atomic: true)]
    public Task<IActionResult> Repay(int id, int drawdownId, [FromBody] LoanRepaymentRequest request,
        CancellationToken ct) =>
        ExecuteAsync(async userId => Found(await service.RepayAsync(
            id, drawdownId, request with { RowVersion = Token(request.RowVersion) }, userId, ct)));

    [HttpPost("repayments/{repaymentId:int}/reverse")]
    [RequirePermission("finance.loans", "view")]
    [RequirePermission("finance.corrections", "reverse")]
    [Idempotency("finance.loans.reverse", requireKey: true, atomic: true)]
    public Task<IActionResult> Reverse(int repaymentId, [FromBody] CashReversalRequest request, CancellationToken ct) =>
        ExecuteAsync(async userId => Found(await service.ReverseAsync(
            repaymentId, request with { RowVersion = Token(request.RowVersion) }, userId, ct)));

    [HttpPost("{id:int}/files"), Consumes("multipart/form-data")]
    [RequirePermission("finance.loans", "manage")]
    [RequestSizeLimit(BusinessDocumentStorageService.MaxFileSize + 1024 * 1024)]
    public Task<IActionResult> AddFile(int id, IFormFile? file, [FromForm] int? drawdownId,
        [FromForm] string? rowVersion, CancellationToken ct) =>
        ExecuteAsync(async userId => Found(await service.AddFileAsync(
            id, file, drawdownId, Token(rowVersion), userId, ct)));

    [HttpGet("{id:int}/files/{fileId:int}")]
    [RequirePermission("finance.loans", "view")]
    public async Task<IActionResult> File(int id, int fileId, CancellationToken ct)
    {
        var content = await service.GetFileAsync(id, fileId, ct);
        return content is null
            ? NotFound()
            : PhysicalFile(content.FullPath, content.ContentType, content.OriginalFileName, enableRangeProcessing: true);
    }

    [HttpPost("{id:int}/files/{fileId:int}/remove")]
    [RequirePermission("finance.loans", "manage")]
    public Task<IActionResult> RemoveFile(int id, int fileId, [FromBody] LoanActionRequest request, CancellationToken ct) =>
        ExecuteAsync(async userId => Found(await service.RemoveFileAsync(
            id, fileId, request with { RowVersion = Token(request.RowVersion) }, userId, ct)));

    private string Token(string? bodyToken) => CrmConcurrency.ResolveRequiredRequestToken(Request, bodyToken);

    private IActionResult Found(object? value) => value is null ? NotFound() : Ok(value);

    private async Task<IActionResult> ExecuteAsync(Func<int, Task<IActionResult>> action)
    {
        if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Unauthorized();
        try
        {
            return await action(userId);
        }
        catch (FinanceOperationException error)
        {
            return StatusCode(error.Status, new { code = error.Code, message = error.Message, @params = error.Values });
        }
        catch (BusinessDocumentStorageException error)
        {
            return BadRequest(new { code = "LOAN_FILE_INVALID", message = error.Message });
        }
        catch (CrmConcurrencyTokenException error)
        {
            return BadRequest(new { message = error.Message });
        }
        catch (CrmConcurrencyException error)
        {
            return Conflict(new { code = "LOAN_STALE", message = error.Message });
        }
    }
}
