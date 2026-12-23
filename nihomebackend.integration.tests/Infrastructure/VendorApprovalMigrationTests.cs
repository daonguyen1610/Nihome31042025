using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using NihomeBackend.Data;
using NihomeBackend.Models;

namespace NihomeBackend.IntegrationTests.Infrastructure;

/// <summary>Issue #752: the upgrade keeps suppliers already in use on the approved list.</summary>
public class VendorApprovalMigrationTests
{
    private const string Previous = "20261223185032_AddContractAppendixArchive";

    [SqlEvidenceFact]
    public async Task Upgrade_ApprovesActiveSuppliersOnly_WithOneHistoryLine()
    {
        await using var db = NewDatabase();
        try
        {
            var migrator = db.GetService<IMigrator>();
            await migrator.MigrateAsync();
            db.Database.HasPendingModelChanges().Should().BeFalse();
            var user = new ApplicationUser { PhoneNumber = "0911000076", FullName = "NICON buyer", IsActive = true };
            db.Users.Add(user);
            await db.SaveChangesAsync();
            db.Vendors.AddRange(
                new Vendor { VendorCode = "NCC-USED", CompanyName = "Steel supplier", CreatedByUserId = user.Id, IsActive = true },
                new Vendor { VendorCode = "NCC-STOP", CompanyName = "Stopped supplier", CreatedByUserId = user.Id, IsActive = false });
            await db.SaveChangesAsync();

            await migrator.MigrateAsync(Previous);
            await migrator.MigrateAsync();

            var vendors = await db.Vendors.AsNoTracking().ToDictionaryAsync(x => x.VendorCode);
            vendors["NCC-USED"].ApprovedAt.Should().NotBeNull();
            vendors["NCC-STOP"].ApprovedAt.Should().BeNull();
            var history = await db.VendorApprovalEvents.AsNoTracking().SingleAsync();
            (history.VendorId, history.Approved, history.ActorUserId)
                .Should().Be((vendors["NCC-USED"].Id, true, (int?)null));
            history.Note.Should().Contain("BB-10");
        }
        finally { await db.Database.EnsureDeletedAsync(); }
    }

    private static AppDbContext NewDatabase()
    {
        var builder = new SqlConnectionStringBuilder(Environment.GetEnvironmentVariable("NICON_SQL_TEST_CONNECTION"))
        { InitialCatalog = $"NiconVendorApprovalTest_{Guid.NewGuid():N}", Pooling = false };
        return new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(builder.ConnectionString).Options);
    }
}
