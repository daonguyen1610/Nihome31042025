using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Constants;
using NihomeBackend.Data;
using NihomeBackend.Models;

namespace NihomeBackend.Services;

internal static class PermitUploadAccess
{
    public static async Task<bool> CanAccessAsync(AppDbContext db, IProjectAccessService access,
        int userId, int resourceId, CancellationToken ct)
    {
        var projectId = await db.PermitChecklistItems.AsNoTracking().Where(item => item.Id == resourceId)
            .Select(item => (int?)item.OperationalProjectId).SingleOrDefaultAsync(ct);
        return projectId.HasValue && await access.CanViewOperationalProjectAsync(userId, projectId.Value, ct);
    }

    public static async Task<bool> CanOperateAsync(AppDbContext db, IProjectAccessService access,
        IPermissionService permissions, int userId, int resourceId, CancellationToken ct)
    {
        if (!await CanAccessAsync(db, access, userId, resourceId, ct)) return false;
        if (await permissions.HasAsync(userId, "permit.all-checklists.manage", ct)) return true;
        return await db.PermitChecklistItems.AsNoTracking().AnyAsync(item => item.Id == resourceId &&
            (item.OperationalProject.ProjectManagerUserId == userId ||
             item.WorkTask != null && (item.WorkTask.AssigneeUserId == userId ||
                 item.WorkTask.WorkPackage.LeadUserId == userId)), ct);
    }

    public static async Task<bool> CanUploadAsync(AppDbContext db, IProjectAccessService access,
        IPermissionService permissions, int userId, int resourceId, PermitDocumentKind kind, CancellationToken ct) =>
        await CanOperateAsync(db, access, permissions, userId, resourceId, ct) &&
        (kind != PermitDocumentKind.IssuedPermit ||
            await permissions.HasAsync(userId, "permit.checklists.mark-issued", ct));
}

public sealed class PermitReplayGuard(AppDbContext db, IProjectAccessService access, IPermissionService permissions)
    : ReplayRecordGuard
{
    protected override async Task<IActionResult?> CheckAsync(HttpContext context, int userId, CancellationToken ct)
    {
        if (Id(context) is not int id ||
            !Enum.TryParse<PermitDocumentKind>(context.Request.RouteValues["kind"]?.ToString(), true, out var kind) ||
            !await db.PermitChecklistItems.AsNoTracking().AnyAsync(item => item.Id == id, ct))
            return new NotFoundResult();

        return await PermitUploadAccess.CanUploadAsync(db, access, permissions, userId, id, kind, ct)
            ? null : new ForbidResult();
    }
}
