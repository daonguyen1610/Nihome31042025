using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using NihomeBackend.Data;
using NihomeBackend.Models;

namespace NihomeBackend.IntegrationTests.Infrastructure;

/// <summary>Issue #750: the real migration on a fresh and on an upgraded SQL Server database.</summary>
public class PunchEvidenceMigrationTests
{
    private const string Previous = "20261222120343_AddArchiveRetention";

    [SqlEvidenceFact]
    public async Task FreshDatabase_HasThePunchTables_AndNoPendingModelChange()
    {
        await using var db = NewDatabase();
        try
        {
            await db.Database.MigrateAsync();

            db.Database.HasPendingModelChanges().Should().BeFalse();
            (await TableCountAsync(db)).Should().Be(2);
            (await db.PunchEvidence.CountAsync() + await db.PunchPins.CountAsync()).Should().Be(0);
        }
        finally { await db.Database.EnsureDeletedAsync(); }
    }

    [SqlEvidenceFact]
    public async Task UpgradedDatabase_KeepsItsPunchItems_AndRollsBack()
    {
        await using var db = NewDatabase();
        try
        {
            var migrator = db.GetService<IMigrator>();
            // EF writes every column of today's model, so the rows go in at the latest schema and survive the trip back.
            await migrator.MigrateAsync();
            var user = new ApplicationUser { PhoneNumber = "0911000076", FullName = "NICON site engineer", IsActive = true };
            var punch = new PunchItem
            {
                OperationalProject = new OperationalProject
                {
                    Code = "PJ-UPGRADE",
                    Name = "An Phu works",
                    Customer = new Customer { Name = "NICON client" },
                },
                PunchCode = "P-0001",
                Title = "Cracked column base",
                Status = PunchStatus.Fixed,
                ReopenCount = 2,
            };
            db.AddRange(user, punch);
            await db.SaveChangesAsync();

            await migrator.MigrateAsync(Previous);
            (await TableCountAsync(db)).Should().Be(0);
            await migrator.MigrateAsync();

            (await TableCountAsync(db)).Should().Be(2);
            var kept = await db.PunchItems.AsNoTracking().SingleAsync();
            (kept.Status, kept.ReopenCount).Should().Be((PunchStatus.Fixed, 2));
            db.PunchEvidence.Add(new PunchEvidence
            {
                PunchItemId = punch.Id,
                ProjectDocument = new ProjectDocument
                {
                    OperationalProjectId = punch.OperationalProjectId,
                    OriginalFileName = "crack.jpg",
                    LocalPath = "/files/upgrade.jpg",
                    SourceSlot = "upgrade",
                },
                Sha256 = new string('a', 64),
                CreatedByUserId = user.Id,
            });
            await db.SaveChangesAsync();

            await migrator.MigrateAsync(Previous);

            (await TableCountAsync(db)).Should().Be(0);
            (await db.PunchItems.CountAsync()).Should().Be(1);
            (await db.ProjectDocuments.CountAsync()).Should().Be(1);
        }
        finally { await db.Database.EnsureDeletedAsync(); }
    }

    private static Task<int> TableCountAsync(AppDbContext db) => db.Database
        .SqlQueryRaw<int>("SELECT COUNT(*) AS [Value] FROM sys.tables WHERE name IN ('punch_evidence', 'punch_pins')")
        .SingleAsync();

    private static AppDbContext NewDatabase()
    {
        var builder = new SqlConnectionStringBuilder(Environment.GetEnvironmentVariable("NICON_SQL_TEST_CONNECTION"))
        { InitialCatalog = $"NiconPunchMigrationTest_{Guid.NewGuid():N}", Pooling = false };
        return new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(builder.ConnectionString).Options);
    }
}
