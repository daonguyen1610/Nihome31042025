using NihomeBackend.Models;

namespace NihomeBackend.Services;

public static class ContractAccess
{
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
