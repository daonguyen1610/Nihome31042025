using NihomeBackend.Data;
using NihomeBackend.Models.Rbac;

namespace nihomebackend.tests.Helpers;

/// <summary>Gives a role the permissions a test actor needs, as the seeded matrix would.</summary>
public static class RoleGrants
{
    public static void Grant(this AppDbContext db, Role role, int? roleGroupId, params string[] codes)
    {
        foreach (var code in codes)
        {
            var split = code.LastIndexOf('.');
            var (module, action) = (code[..split], code[(split + 1)..]);
            var permission = db.Permissions.SingleOrDefault(item => item.Module == module && item.Action == action)
                ?? new Permission { Module = module, Action = action, IsActive = true };
            db.RolePermissions.Add(new RolePermission { Role = role, Permission = permission, RoleGroupId = roleGroupId });
            db.SaveChanges();
        }
    }
}
