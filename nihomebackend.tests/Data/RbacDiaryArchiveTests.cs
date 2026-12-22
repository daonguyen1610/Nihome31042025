using NihomeBackend.Data;
using NihomeBackend.Models.Rbac;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Data;

/// <summary>
/// 010-platform FR-027: archive and restore go to whoever manages the diary, permanent delete only to
/// SUPER_ADMIN and ADMIN. Existing databases receive the grants once.
/// </summary>
public class RbacDiaryArchiveTests : IDisposable
{
    private const string Module = "construction.diary";

    private readonly AppDbContext _db = DbContextFactory.Create();

    public void Dispose() => _db.Dispose();

    [Fact]
    public void FreshDatabase_PairsArchiveAndRestoreWithManage_AndKeepsPurgeForAdministrators()
    {
        RbacSeeder.Seed(_db);

        Assert.Equal(Holders("manage"), Holders("archive"));
        Assert.Equal(Holders("manage"), Holders("restore"));
        Assert.Contains("SITE_COMMANDER:", Holders("archive"));
        Assert.Equal(["ADMIN:", "SUPER_ADMIN:"], Holders("purge"));
        Assert.Equal(GroupHolders("manage"), GroupHolders("archive"));
        Assert.Equal(GroupHolders("manage"), GroupHolders("restore"));
        Assert.Empty(GroupHolders("purge").Except(["ADMIN", "SUPER_ADMIN"]));
    }

    [Fact]
    public void ExistingDatabase_GrantsArchiveToCurrentManagersOnce_AndKeepsALaterRevoke()
    {
        RbacSeeder.Seed(_db);
        _db.RolePermissions.RemoveRange(_db.RolePermissions.Where(item =>
            item.Permission.Module == Module && item.Permission.Action != "view" &&
            item.Permission.Action != "manage" && item.Permission.Action != "confirm"));
        _db.Permissions.RemoveRange(_db.Permissions.Where(item => item.Module == Module &&
            (item.Action == "archive" || item.Action == "restore" || item.Action == "purge")));
        // An administrator had given this role the diary by hand.
        var roleId = _db.Roles.Single(role => role.Code == "ACCOUNTANT").Id;
        var manageId = _db.Permissions.Single(item => item.Module == Module && item.Action == "manage").Id;
        _db.RolePermissions.Add(new RolePermission { RoleId = roleId, PermissionId = manageId });
        _db.SaveChanges();

        RbacSeeder.Seed(_db);

        Assert.Contains("ACCOUNTANT:", Holders("archive"));
        Assert.Contains("ACCOUNTANT:", Holders("restore"));
        Assert.DoesNotContain("ACCOUNTANT:", Holders("purge"));

        _db.RolePermissions.RemoveRange(_db.RolePermissions.Where(item =>
            item.RoleId == roleId && item.Permission.Module == Module && item.Permission.Action == "archive"));
        _db.SaveChanges();
        RbacSeeder.Seed(_db);

        Assert.DoesNotContain("ACCOUNTANT:", Holders("archive"));
    }

    private string[] GroupHolders(string action) => _db.RoleGroupPermissions
        .Where(item => item.Permission.Module == Module && item.Permission.Action == action)
        .Select(item => item.RoleGroup.Code)
        .AsEnumerable()
        .Order(StringComparer.Ordinal)
        .ToArray();

    // "ROLE:DEPARTMENT", with an empty department for grants that do not depend on one.
    private string[] Holders(string action) => _db.RolePermissions
        .Where(item => item.Permission.Module == Module && item.Permission.Action == action)
        .Select(item => new { item.Role.Code, Group = item.RoleGroup == null ? "" : item.RoleGroup.Code })
        .AsEnumerable()
        .Select(item => $"{item.Code}:{item.Group}")
        .Distinct()
        .Order(StringComparer.Ordinal)
        .ToArray();
}
