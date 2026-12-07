using NihomeBackend.Data;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Data;

/// <summary>The site commander checks QA/QC dossiers (#521); a database seeded before that gains the permission on the next start.</summary>
public class RbacQaQcSiteCheckTests : IDisposable
{
    private readonly AppDbContext _db = DbContextFactory.Create();

    public void Dispose() => _db.Dispose();

    [Fact]
    public void DatabaseSeededBeforeTheSiteCheck_GivesItToTheSiteCommanderOnTheNextStart()
    {
        RbacSeeder.Seed(_db);
        _db.RolePermissions.RemoveRange(_db.RolePermissions.Where(item => item.Permission.Module == "construction.qa-qc" && item.Permission.Action == "site-check"));
        _db.SaveChanges();
        Assert.False(Has("SITE_COMMANDER"));

        RbacSeeder.Seed(_db);

        Assert.True(Has("SITE_COMMANDER"));
        Assert.False(Has("SITE_QAQC"));
        Assert.False(Has("ACCOUNTANT"));
    }

    private bool Has(string roleCode) => _db.RolePermissions.Any(item =>
        item.Role.Code == roleCode && item.Permission.Module == "construction.qa-qc" && item.Permission.Action == "site-check");
}
