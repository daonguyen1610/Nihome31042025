using Microsoft.AspNetCore.Mvc;
using NihomeBackend.Models.DTOs.Requests;

namespace NihomeBackend.Services;

public sealed class KpiReplayGuard(IKpiService kpi) : ReplayRecordGuard
{
    protected override async Task<IActionResult?> CheckAsync(HttpContext context, int userId, CancellationToken ct)
    {
        var request = await BodyAsync<CalculateKpiPeriodRequest>(context, ct);
        return request is not null &&
            await kpi.CanViewAsync(request.Year, request.Month, userId, request.UserId ?? userId, ct)
            ? null : new ForbidResult();
    }
}
