using Microsoft.AspNetCore.Mvc;
using NihomeBackend.Models.DTOs.Requests;

namespace NihomeBackend.Services;

public sealed class RfqSelectionReplayGuard(RfqIdempotencyGuard project, IPermissionService permissions)
    : ReplayRecordGuard
{
    protected override async Task<IActionResult?> CheckAsync(HttpContext context, int userId, CancellationToken ct)
    {
        var request = await BodyAsync<RfqSelectionDecisionRequest>(context, ct);
        if (request is null) return new NotFoundResult();
        if (request.Decision != RfqSelectionDecision.Withdraw) return null;

        // Withdrawal is a write by the submitter or a manager, without the pending-approver exception.
        if (await project.ValidateAsync(context, ct) is { } refused) return refused;
        return await RfqService.HasSelectionManageAsync(permissions, userId, ct) ? null : new ForbidResult();
    }
}
