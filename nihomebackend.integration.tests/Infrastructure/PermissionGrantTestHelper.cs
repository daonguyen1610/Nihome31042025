using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models.Rbac;

namespace NihomeBackend.IntegrationTests.Infrastructure;

/// <summary>
/// Takes a permission away from every role for one test and gives it back afterwards, because
/// the tests of a class share one database.
/// </summary>
internal static class PermissionGrantTestHelper
{
    public static async Task<List<RolePermission>> RevokeAsync(AppDbContext db, string module, string action)
    {
        var grants = await db.RolePermissions
            .Where(g => g.Permission.Module == module && g.Permission.Action == action)
            .AsNoTracking().ToListAsync();
        db.RolePermissions.RemoveRange(await db.RolePermissions
            .Where(g => g.Permission.Module == module && g.Permission.Action == action).ToListAsync());
        await db.SaveChangesAsync();
        return grants;
    }

    public static async Task RestoreAsync(AppDbContext db, IEnumerable<RolePermission> grants)
    {
        db.RolePermissions.AddRange(grants.Select(g => new RolePermission
        {
            RoleId = g.RoleId,
            PermissionId = g.PermissionId,
            RoleGroupId = g.RoleGroupId,
        }));
        await db.SaveChangesAsync();
    }
}
