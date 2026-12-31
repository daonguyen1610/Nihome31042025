using Microsoft.AspNetCore.Mvc;
using NihomeBackend.Models;

namespace NihomeBackend.Services;

public sealed class BasicDesignDocReplayGuard(IProjectAccessService access) : ReplayRecordGuard
{
    protected override async Task<IActionResult?> CheckAsync(HttpContext context, int userId, CancellationToken ct) =>
        Visible(Id(context) is int id && await access.CanWriteDesignResourceAsync(
            userId, DesignProjectResourceType.BasicDesignDoc, id, DesignProjectAction.Update, ct));
}

public sealed class ShopDrawingReplayGuard(IProjectAccessService access) : ReplayRecordGuard
{
    protected override async Task<IActionResult?> CheckAsync(HttpContext context, int userId, CancellationToken ct) =>
        Visible(Id(context) is int id && await access.CanWriteDesignResourceAsync(
            userId, DesignProjectResourceType.ShopDrawing, id, DesignProjectAction.Update, ct));
}

public sealed class ConceptOptionReplayGuard(IProjectAccessService access) : ReplayRecordGuard
{
    public static async Task<bool> CanAccessAsync(IProjectAccessService access,
        int userId, int id, DesignProjectAction action, CancellationToken ct)
    {
        var projectId = await access.ResolveDesignProjectIdAsync(DesignProjectResourceType.ConceptOption, id, ct);
        return projectId.HasValue && (action == DesignProjectAction.View
            ? await access.CanViewDesignProjectAsync(userId, projectId.Value, ct)
            : await access.HasDesignProjectPermissionAsync(userId, projectId.Value, action, ct));
    }

    protected override async Task<IActionResult?> CheckAsync(HttpContext context, int userId, CancellationToken ct) =>
        Visible(Id(context) is int id && await CanAccessAsync(access, userId, id,
            Operation(context) == nameof(DesignProjectAction.Create) ? DesignProjectAction.Create : DesignProjectAction.Update, ct));
}

public sealed class PunchItemReplayGuard(IProjectAccessService access) : ReplayRecordGuard
{
    protected override async Task<IActionResult?> CheckAsync(HttpContext context, int userId, CancellationToken ct) =>
        Visible(Id(context) is int id &&
            await access.CanAccessConstructionRecordsAsync(userId, ConstructionRecordType.PunchItem, [id], ct));
}

public sealed class SurveyReplayGuard(ISurveyService surveys, IPermissionService permissions) : ReplayRecordGuard
{
    public static Task<bool> CanManageAllAsync(IPermissionService permissions, int userId, CancellationToken ct) =>
        permissions.HasAsync(userId, "crm.surveys.manage.all", ct);

    protected override async Task<IActionResult?> CheckAsync(HttpContext context, int userId, CancellationToken ct) =>
        Visible(Id(context) is int id && await surveys.CanAccessAsync(id, userId,
            await CanManageAllAsync(permissions, userId, ct), ct));
}
