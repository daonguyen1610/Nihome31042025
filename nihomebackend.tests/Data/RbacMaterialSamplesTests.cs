using NihomeBackend.Data;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Data;

/// <summary>
/// The material sample slips (#522) add two permissions. Site commander and site QA/QC write; project,
/// design, procurement and the department heads concerned only look; accounting, warehouse and legal stay out.
/// </summary>
public class RbacMaterialSamplesTests : IDisposable
{
    private static readonly string[] Writers = ["SITE_COMMANDER", "SITE_QAQC"];
    private static readonly string[] ViewOnly =
    [
        "PM", "SITE_QS", "ARCHITECT", "MEP_ENGINEER", "STRUCT_ENGINEER", "DESIGN_MANAGER", "PROCUREMENT",
    ];
    private static readonly string[] WithoutAccess = ["ACCOUNTANT", "WAREHOUSE", "LEGAL_OFFICER", "HR", "TENDER_QS", "SALE"];

    private readonly AppDbContext _db = DbContextFactory.Create();

    public void Dispose() => _db.Dispose();

    [Fact]
    public void FreshDatabase_GivesTheRightRolesTheSlips()
    {
        RbacSeeder.Seed(_db);

        AssertGrants();
    }

    [Fact]
    public void DatabaseSeededBeforeTheSlips_GainsThePermissionsOnTheNextStart()
    {
        RbacSeeder.Seed(_db);
        var permissions = _db.Permissions.Where(item => item.Module == "construction.material-samples").ToList();
        _db.RolePermissions.RemoveRange(_db.RolePermissions.Where(item => item.Permission.Module == "construction.material-samples"));
        _db.Permissions.RemoveRange(permissions);
        _db.SaveChanges();
        Assert.NotEmpty(permissions);

        RbacSeeder.Seed(_db);

        AssertGrants();
    }

    private void AssertGrants()
    {
        foreach (var code in Writers)
            foreach (var action in new[] { "view", "manage" })
                Assert.True(Has(code, action), $"{code} lacks construction.material-samples.{action}");
        foreach (var code in ViewOnly)
        {
            Assert.True(Has(code, "view"), $"{code} lacks construction.material-samples.view");
            Assert.False(Has(code, "manage"), $"{code} must not write the slips");
        }
        foreach (var code in WithoutAccess)
            Assert.False(Has(code, "view"), $"{code} must not see the slips by default");
        foreach (var group in new[] { "DESIGN", "CONSTRUCTION", "PROCUREMENT" })
        {
            Assert.True(HasHead(group, "view"), $"The {group} department head lacks view");
            Assert.False(HasHead(group, "manage"), $"The {group} department head must not write the slips");
        }
        Assert.False(HasHead("FINANCE", "view"));
        Assert.False(HasHead("CRM", "view"));
    }

    private bool Has(string roleCode, string action) => _db.RolePermissions.Any(item =>
        item.Role.Code == roleCode && item.Permission.Module == "construction.material-samples" && item.Permission.Action == action);

    private bool HasHead(string group, string action) => _db.RolePermissions.Any(item =>
        item.Role.Code == "DEPT_HEAD" && item.RoleGroupId == _db.RoleGroups.Single(g => g.Code == group).Id &&
        item.Permission.Module == "construction.material-samples" && item.Permission.Action == action);
}
