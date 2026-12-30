using Microsoft.AspNetCore.Mvc;
using NihomeBackend.Services;

namespace NihomeBackend.Controllers;

internal static class ConstructionCreateAccess
{
    /// <summary>Who a construction record of this Project can be given to, for a caller who sees the Project.</summary>
    public static async Task<ActionResult<IReadOnlySet<int>>> ConstructionAssigneesAsync(this ControllerBase controller,
        IProjectAccessService access, int userId, int? operationalProjectId, int? designProjectId, CancellationToken ct,
        string? viewAllPermission = null, Func<int, Task<IReadOnlySet<int>>>? list = null)
    {
        if (await access.ResolveConstructionCreateProjectIdAsync(operationalProjectId, designProjectId, ct) is not { } projectId ||
            !await access.CanAccessConstructionProjectsAsync(userId, [projectId], ct, viewAllPermission))
            return controller.NotFound();
        return controller.Ok(list is null
            ? await access.GetConstructionAssigneeIdsAsync(projectId, ct, viewAllPermission)
            : await list(projectId));
    }

    /// <summary>
    /// The refusal for a create request, or null when it may go on: 404 when the caller cannot see the target
    /// Project, 400 when they attach a source design dossier they cannot view.
    /// </summary>
    public static async Task<ActionResult?> RefuseConstructionCreateAsync(this ControllerBase controller,
        IProjectAccessService access, int userId, int? operationalProjectId, int? designProjectId, CancellationToken ct,
        string? viewAllPermission = null)
    {
        // No target Project: the service answers with what is missing.
        if (await access.ResolveConstructionCreateProjectIdAsync(operationalProjectId, designProjectId, ct) is not { } projectId)
            return null;
        if (!await access.CanAccessConstructionProjectsAsync(userId, [projectId], ct, viewAllPermission)) return controller.NotFound();
        if (designProjectId is { } dossierId && !await access.CanViewDesignProjectAsync(userId, dossierId, ct))
            return controller.BadRequest(new
            {
                code = ConstructionProjectKey.DossierForbiddenCode,
                field = "designProjectId",
                message = ConstructionProjectKey.DossierForbiddenMessage,
            });
        return null;
    }
}
