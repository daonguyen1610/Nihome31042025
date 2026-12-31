using NihomeBackend.Data;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Data;

/// <summary>
/// 007-finance FR-065: tax and loan permissions start with the accountant and the head of Finance,
/// the board only views, and an ADMIN revoke survives a restart.
/// </summary>
public class RbacFinanceTaxLoanTests : IDisposable
{
    private readonly AppDbContext _db = DbContextFactory.Create();

    public void Dispose() => _db.Dispose();

    [Theory]
    [InlineData("finance.tax")]
    [InlineData("finance.loans")]
    public void Seed_GrantsOnce_AndKeepsALaterRevoke(string module)
    {
        RbacSeeder.Seed(_db);

        Assert.Contains("ACCOUNTANT", Holders(module, "manage"));
        Assert.Contains("BGD", Holders(module, "view"));
        Assert.DoesNotContain("BGD", Holders(module, "manage"));

        _db.RolePermissions.RemoveRange(_db.RolePermissions.Where(item =>
            item.Permission.Module == module && item.Role.Code == "ACCOUNTANT"));
        _db.SaveChanges();
        RbacSeeder.Seed(_db);

        Assert.DoesNotContain("ACCOUNTANT", Holders(module, "manage"));
    }

    private List<string> Holders(string module, string action) => _db.RolePermissions
        .Where(item => item.Permission.Module == module && item.Permission.Action == action)
        .Select(item => item.Role.Code)
        .ToList();
}
