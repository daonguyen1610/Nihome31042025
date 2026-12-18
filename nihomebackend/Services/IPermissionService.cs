using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.Rbac;

namespace NihomeBackend.Services;

/// <summary>
/// Resolves the effective set of permission codes for a user. Source of truth
/// is the <c>role_permissions</c> join table; the resolution chain is:
///   1. If <see cref="ApplicationUser.RoleEntityId"/> is set AND the role is
///      active, use that role's permissions.
///   2. Otherwise fall back to a system role whose <c>Code</c> matches the
///      legacy <see cref="ApplicationUser.Role"/> enum (also active-only).
///   3. Otherwise return an empty set (no implicit grants — fail closed).
///
/// Inactive users always resolve to an empty set regardless of role state,
/// so this service is safe to call without separate user-active checks.
/// </summary>
public interface IPermissionService
{
    Task<IReadOnlySet<string>> GetForUserAsync(int userId, CancellationToken ct = default);
    // Role grants only; membership-derived view capabilities are excluded.
    Task<IReadOnlySet<int>> FilterByRolePermissionAsync(IReadOnlyCollection<int> userIds,
        string permissionCode, CancellationToken ct = default);
    // Role grants only: the users whose role holds every one of the codes, read once.
    Task<IReadOnlySet<int>> FilterByRolePermissionsAsync(IReadOnlyCollection<int> userIds,
        IReadOnlyCollection<string> permissionCodes, CancellationToken ct = default);
    // Who a workflow step offers: active people in the step's roles or role groups who also hold every
    // permission that opens the record. A role only says who may be picked; it grants no feature.
    Task<IReadOnlySet<int>> FilterByApproverRuleAsync(IReadOnlyCollection<int> userIds, ApproverRule rule,
        IReadOnlyCollection<string> recordPermissions, CancellationToken ct = default);
    Task<bool> HasAsync(int userId, string permissionCode, CancellationToken ct = default);
}

public static class PermissionHolders
{
    /// <summary>Every active user whose role grants the code, whatever their role or department.</summary>
    public static async Task<IReadOnlySet<int>> ActiveHoldersAsync(this IPermissionService permissions, AppDbContext db,
        string permissionCode, CancellationToken ct = default) =>
        await permissions.FilterByRolePermissionAsync(
            await db.Users.AsNoTracking().Where(user => user.IsActive).Select(user => user.Id).ToListAsync(ct),
            permissionCode, ct);
}
