using NihomeBackend.Data;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Data;

/// <summary>
/// The site register of shop drawings (#513) adds two permissions. Roles seeded before them must
/// receive them on the next start, so the register works on databases that already exist.
/// </summary>
public class RbacShopDrawingsTests : IDisposable
{
    private static readonly string[] Managers =
    [
        "PM", "SITE_COMMANDER", "SITE_QAQC", "SITE_QS",
        "ARCHITECT", "MEP_ENGINEER", "STRUCT_ENGINEER", "DESIGN_MANAGER",
    ];

    private static readonly string[] WithoutAccess = ["PROCUREMENT", "ACCOUNTANT", "WAREHOUSE", "LEGAL_OFFICER"];

    private readonly AppDbContext _db = DbContextFactory.Create();

    public void Dispose() => _db.Dispose();

    [Fact]
    public void FreshDatabase_GivesTheSiteAndDesignRolesTheRegister_AndLeavesOtherRolesOut()
    {
        RbacSeeder.Seed(_db);

        AssertGrants();
    }

    [Fact]
    public void DatabaseSeededBeforeTheRegister_GainsThePermissionsOnTheNextStart()
    {
        RbacSeeder.Seed(_db);
        // Take the register out as a database from before this change would have it.
        var permissions = _db.Permissions.Where(item => item.Module == "construction.shop-drawings").ToList();
        _db.RolePermissions.RemoveRange(_db.RolePermissions.Where(item => item.Permission.Module == "construction.shop-drawings"));
        _db.Permissions.RemoveRange(permissions);
        _db.SaveChanges();
        Assert.NotEmpty(permissions);

        RbacSeeder.Seed(_db);

        AssertGrants();
    }

    private void AssertGrants()
    {
        foreach (var code in Managers)
            foreach (var action in new[] { "view", "manage" })
                Assert.True(Has(code, action), $"{code} lacks construction.shop-drawings.{action}");
        foreach (var code in WithoutAccess)
            Assert.False(Has(code, "view"), $"{code} must not see the register by default");
        // The design department head and the construction department head can look, only the roles above write.
        Assert.True(HasHead("DESIGN", "view"));
        Assert.False(HasHead("DESIGN", "manage"));
        Assert.True(HasHead("CONSTRUCTION", "view"));
    }

    private bool Has(string roleCode, string action) => _db.RolePermissions.Any(item =>
        item.Role.Code == roleCode && item.Permission.Module == "construction.shop-drawings" && item.Permission.Action == action);

    private bool HasHead(string group, string action) => _db.RolePermissions.Any(item =>
        item.Role.Code == "DEPT_HEAD" && item.RoleGroupId == _db.RoleGroups.Single(g => g.Code == group).Id &&
        item.Permission.Module == "construction.shop-drawings" && item.Permission.Action == action);
}
