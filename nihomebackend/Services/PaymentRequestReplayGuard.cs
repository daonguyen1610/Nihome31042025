using Microsoft.AspNetCore.Mvc;
using NihomeBackend.Models.DTOs.Requests;

namespace NihomeBackend.Services;

public sealed class PaymentRequestReplayGuard(IFinanceService finance) : ReplayRecordGuard
{
    protected override async Task<IActionResult?> CheckAsync(HttpContext context, int userId, CancellationToken ct)
    {
        if (Id(context) is int id && !await finance.CanAccessPaymentRequestAsync(id, userId, ct))
            return new NotFoundResult();
        if (Operation(context) != "Contract") return Visible(Id(context).HasValue);

        var request = await BodyAsync<PaymentRequestUpsertRequest>(context, ct);
        return Visible(request is not null &&
            await finance.CanUsePaymentContractAsync(request.ContractId, request.VendorId, userId, ct));
    }
}
