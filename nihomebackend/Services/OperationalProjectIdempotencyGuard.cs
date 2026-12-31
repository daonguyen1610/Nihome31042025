using Microsoft.AspNetCore.Mvc;
using NihomeBackend.Models;

namespace NihomeBackend.Services;

public sealed class OperationalProjectIdempotencyGuard(
    IOperationalProjectService projects,
    IPermissionService permissions,
    IProjectAccessService projectAccess,
    IProjectDocumentService documents) : ReplayRecordGuard
{
    protected override async Task<IActionResult?> CheckAsync(HttpContext context, int userId, CancellationToken ct)
    {
        if (Id(context) is not int projectId) return new NotFoundResult();
        if (Operation(context) == "Manage")
        {
            var canSeeAll = await permissions.HasAsync(userId, "operations.projects.view.all", ct);
            return Visible((await projects.GetAsync(projectId, userId, canSeeAll, ct))?.CanManage == true);
        }

        if (!context.Request.HasFormContentType) return new NotFoundResult();
        var form = await context.Request.ReadFormAsync(ct);
        var sourceType = form["sourceEntityType"].FirstOrDefault();
        var sourceId = long.TryParse(form["sourceRecordId"].FirstOrDefault(), out var recordId) ? recordId : (long?)null;
        if (await projectAccess.IsClosedDesignSourceAsync(sourceType, sourceId, ct)) return new NotFoundResult();
        Enum.TryParse<ProjectDocumentSourceModule>(form["sourceModule"].FirstOrDefault(), true, out var module);
        Enum.TryParse<ProjectDocumentCategory>(form["category"].FirstOrDefault(), true, out var category);
        var (_, denial) = await UploadScopeAsync(projects, permissions, projectAccess, documents,
            userId, projectId, module, sourceType, sourceId, category, ct);
        return denial;
    }

    internal static async Task<(bool CanSeeAll, ActionResult? Denial)> UploadScopeAsync(
        IOperationalProjectService projects, IPermissionService permissions, IProjectAccessService projectAccess,
        IProjectDocumentService documents, int userId, int projectId, ProjectDocumentSourceModule module,
        string? sourceType, long? sourceId, ProjectDocumentCategory category, CancellationToken ct)
    {
        var operationsManager = await permissions.HasAsync(userId, "operations.projects.manage", ct);
        var designManager = module == ProjectDocumentSourceModule.Design &&
            await projectAccess.CanManageDesignDocumentSourceAsync(userId, projectId, sourceType, sourceId, ct);
        if (!operationsManager && !designManager) return (false, new ForbidResult());
        var canSeeAll = designManager || await permissions.HasAsync(userId, "operations.projects.view.all", ct);
        if (await projects.GetAsync(projectId, userId, canSeeAll, ct) is null) return (false, new NotFoundResult());
        if (ProjectDocumentService.FinanceFolders.Contains(category) &&
            !await documents.CanOpenFinanceFoldersAsync(projectId, userId, ct))
            return (false, new BadRequestObjectResult(new
            {
                code = ProjectDocumentService.FinanceFolderCode,
                message = ProjectDocumentService.FinanceFolderMessage,
            }));
        return (canSeeAll, null);
    }
}
