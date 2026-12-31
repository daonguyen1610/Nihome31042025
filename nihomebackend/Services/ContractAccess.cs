using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;

namespace NihomeBackend.Services;

public static class ContractAccess
{
    public static Task<bool> ExistsAsync(AppDbContext db, int id, int userId, bool canSeeAll, CancellationToken ct) =>
        db.Contracts.AsNoTracking().AnyAsync(contract => contract.Id == id && (canSeeAll || contract.OwnerUserId == userId), ct);

    public static async Task<(bool CanSeeAll, ActionResult? Denial)> MilestoneScopeAsync(
        IPermissionService permissions, IProjectAccessService access, int id, int userId, CancellationToken ct)
    {
        var canManageMaster = await permissions.HasAsync(userId, "crm.contracts.manage", ct);
        var canManageFinance = await permissions.HasAsync(userId, "finance.payments.manage", ct);
        if (!canManageMaster && !canManageFinance) return (false, new ForbidResult());
        var canSeeAll = await access.CanReadContractAcrossOwnersAsync(userId, id, ct);
        return (canSeeAll, !canManageMaster && !canSeeAll ? new NotFoundResult() : null);
    }

    public static async Task<bool> CanChangeReceiptsAsync(AppDbContext db, IProjectAccessService access,
        int id, int userId, CancellationToken ct)
    {
        var contracts = await db.Contracts.AsNoTracking().Where(contract => contract.Id == id).ToListAsync(ct);
        return (await access.ReceiptContractIdsAsync(userId, contracts, ct)).Contains(id);
    }

    /// <summary>Whether the user lists every owner's contracts of a direction, not only their own.</summary>
    public static async Task<bool> CanListAcrossOwnersAsync(IPermissionService permissions, int userId,
        ContractDirection? direction, CancellationToken ct)
    {
        if (await permissions.HasAsync(userId, "crm.contracts.view.all", ct)) return true;
        var scopedPermission = ProjectAccessService.DirectionPortfolioPermission(direction);
        return scopedPermission is not null &&
            await permissions.HasAsync(userId, scopedPermission, ct) &&
            await permissions.HasAsync(userId, "operations.projects.view.all", ct);
    }
}
