using Microsoft.AspNetCore.Mvc;

namespace NihomeBackend.Services;

public sealed class PaymentBatchReplayGuard(IPaymentBatchService batches) : ReplayRecordGuard
{
    protected override async Task<IActionResult?> CheckAsync(HttpContext context, int userId, CancellationToken ct) =>
        Id(context) is int id && Id(context, "itemId") is int itemId &&
            await batches.CanReplayDecisionAsync(id, itemId, userId, ct) ? null : new ForbidResult();
}
