using Microsoft.AspNetCore.Mvc;

namespace NihomeBackend.Services;

public sealed class VendorRfqReplayGuard(RfqService rfqs) : IIdempotencyRequestGuard
{
    public async Task<IActionResult?> ValidateAsync(HttpContext context, CancellationToken ct = default)
    {
        context.Response.Headers.CacheControl = "no-store";
        var token = context.Request.Headers["X-RFQ-Portal-Token"].FirstOrDefault();
        return !string.IsNullOrWhiteSpace(token) && await rfqs.CanSubmitPortalBidAsync(token, ct)
            ? null : new NotFoundResult();
    }
}
