using Microsoft.AspNetCore.Mvc;

namespace NihomeBackend.Services;

public sealed class RfiAssignmentReplayGuard(IRfiService rfis) : ReplayRecordGuard
{
    protected override async Task<IActionResult?> CheckAsync(HttpContext context, int userId, CancellationToken ct)
    {
        if (Id(context) is not int id) return new NotFoundResult();
        return Operation(context) == "Answer"
            ? Visible(Id(context, "projectId") is int projectId && await rfis.CanAnswerAsync(projectId, id, userId, ct))
            : Visible(await rfis.CanAssignAsync(id, userId, ct));
    }
}

public sealed class PermitDesignAssignmentReplayGuard(IPermitDesignTaskService tasks) : ReplayRecordGuard
{
    protected override async Task<IActionResult?> CheckAsync(HttpContext context, int userId, CancellationToken ct) =>
        Visible(Id(context) is int id && await tasks.CanAssignAsync(id, userId, ct));
}

public sealed class EquipmentRequestReplayGuard(IEquipmentRequestService requests) : ReplayRecordGuard
{
    protected override async Task<IActionResult?> CheckAsync(HttpContext context, int userId, CancellationToken ct) =>
        Visible(Id(context, "requestId") is int id &&
            await requests.CanActAsync(id, userId, Operation(context), ct));
}

public sealed class EquipmentTransferReplayGuard(IEquipmentTransferService transfers) : ReplayRecordGuard
{
    protected override async Task<IActionResult?> CheckAsync(HttpContext context, int userId, CancellationToken ct) =>
        Visible(Id(context, "transferId") is int id && (Operation(context) == "Confirm"
            ? await transfers.CanReplayConfirmationAsync(id, ct)
            : await transfers.CanCancelAsync(id, userId, ct)));
}
