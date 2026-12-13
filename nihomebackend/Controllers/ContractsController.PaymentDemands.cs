using Microsoft.AspNetCore.Mvc;
using NihomeBackend.Authorization;
using NihomeBackend.Constants;
using NihomeBackend.Services;
using NihomeBackend.Services.Audit;

namespace NihomeBackend.Controllers;

public partial class ContractsController
{
    private const string DocxContentType = "application/vnd.openxmlformats-officedocument.wordprocessingml.document";

    public sealed class PaymentDemandSentRequest
    {
        public DateTime SentDate { get; set; }
    }

    // PRD v2: 07_TaiChinh is read by accounting, the PM and BGĐ; QT-10 adds the contract's sales person.
    [HttpGet("{id:int}/payment-demands")]
    [RequirePermission("finance.payment-demands", "view")]
    public async Task<IActionResult> ListPaymentDemands(
        int id, [FromServices] IPaymentDemandService demands, CancellationToken ct) =>
        await CanSeeContractAsync(id, ct) ? Ok(await demands.ListAsync(id, ct)) : NotFound();

    [HttpGet("{id:int}/payment-demands/{demandId:int}/file")]
    [RequirePermission("finance.payment-demands", "view")]
    public async Task<IActionResult> DownloadPaymentDemand(
        int id, int demandId, [FromServices] IPaymentDemandService demands, CancellationToken ct)
    {
        if (!await CanSeeContractAsync(id, ct)) return NotFound();
        var file = await demands.GetFileAsync(id, demandId, ct);
        return file is null ? NotFound() : File(file.Content, DocxContentType, file.FileName);
    }

    [HttpPut("{id:int}/payment-demands/{demandId:int}/sent")]
    [RequirePermission("finance.payment-demands", "view")]
    public async Task<IActionResult> MarkPaymentDemandSent(
        int id, int demandId, [FromBody] PaymentDemandSentRequest request,
        [FromServices] IPaymentDemandService demands, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return Unauthorized();
        if (!await permissions.HasAsync(userId.Value, "finance.payments.manage", ct)) return Forbid();
        if (!await CanSeeContractAsync(id, ct)) return NotFound();
        try
        {
            var updated = await demands.MarkSentAsync(id, demandId, request.SentDate, userId.Value, ct);
            if (updated is null) return NotFound();
            audit.Log(new AuditEvent
            {
                Action = "contract.payment_demand.sent",
                ResourceType = EntityTypes.Contract,
                ResourceId = id.ToString(),
                Message = $"Contract #{id} payment demand #{demandId} sent on {updated.SentDate:yyyy-MM-dd}.",
            });
            return Ok(updated);
        }
        catch (PaymentDemandException ex)
        {
            return BadRequest(ex.ToResponse());
        }
    }

    private async Task<bool> CanSeeContractAsync(int id, CancellationToken ct)
    {
        var userId = GetUserId();
        if (userId is null) return false;
        var canSeeAll = await CanReadContractAcrossOwnersAsync(userId.Value, id, ct);
        return await svc.GetAsync(id, userId.Value, canSeeAll, ct) is not null;
    }
}
