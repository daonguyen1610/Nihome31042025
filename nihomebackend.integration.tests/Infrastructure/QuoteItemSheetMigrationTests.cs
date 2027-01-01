using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using NihomeBackend.Data;
using NihomeBackend.Models;

namespace NihomeBackend.IntegrationTests.Infrastructure;

/// <summary>Quotes made before the upgrade get their BOQ sheets when every line still matches.</summary>
public class QuoteItemSheetMigrationTests
{
    private const string Previous = "20261225045221_AddHrRequestListIndexes";

    [SqlEvidenceFact]
    public async Task Upgrade_FillsSheetAndMissingPrice_OnlyForLinesThatStillMatch()
    {
        await using var db = NewDatabase();
        try
        {
            var migrator = db.GetService<IMigrator>();
            await migrator.MigrateAsync();
            db.Database.HasPendingModelChanges().Should().BeFalse();
            var user = new ApplicationUser { PhoneNumber = "0911000077", FullName = "NICON sales", IsActive = true };
            var customer = new Customer { Name = "Chủ đầu tư" };
            var project = new OperationalProject { Code = "PJ-QIS", Name = "Nhà xưởng", Customer = customer };
            var revision = new ProjectBoqRevision
            {
                OperationalProject = project,
                RevisionNumber = 1,
                PreparedBy = user,
                Lines =
                [
                    new ProjectBoqLine { ItemCode = "A", Description = "Bê tông", Unit = "m3", SortOrder = 1, SheetName = "KẾT CẤU" },
                    new ProjectBoqLine { ItemCode = "B", Description = "Ống", Unit = "m", SortOrder = 2, SheetName = "NƯỚC", PriceMissing = true },
                    new ProjectBoqLine { ItemCode = "C", Description = "Cáp", Unit = "m", SortOrder = 3, SheetName = "ĐIỆN" },
                ],
            };
            db.ProjectBoqRevisions.Add(revision);
            await db.SaveChangesAsync();
            db.Quotes.Add(new Quote
            {
                Code = "BG-QIS-OK",
                Customer = customer,
                Opportunity = new Opportunity { Name = "Gói khớp đủ", Customer = customer, Owner = user },
                Owner = user,
                ProjectBoqRevisionId = revision.Id,
                Items =
                [
                    new QuoteItem { ItemCode = "A", Name = "Bê tông", Unit = "m3", SortOrder = 1 },
                    new QuoteItem { ItemCode = "B", Name = "Ống", Unit = "m", SortOrder = 2 },
                ],
            });
            db.Quotes.Add(new Quote
            {
                Code = "BG-QIS",
                Customer = customer,
                Opportunity = new Opportunity { Name = "Gói thầu", Customer = customer, Owner = user },
                Owner = user,
                ProjectBoqRevisionId = revision.Id,
                Items =
                [
                    new QuoteItem { ItemCode = "A", Name = "Bê tông", Unit = "m3", SortOrder = 1 },
                    new QuoteItem { ItemCode = "B", Name = "Ống", Unit = "m", SortOrder = 2 },
                    new QuoteItem { ItemCode = "C", Name = "Dòng đã khác", Unit = "m", SortOrder = 3 },
                ],
            });
            await db.SaveChangesAsync();

            await migrator.MigrateAsync(Previous);
            await migrator.MigrateAsync();

            var items = await db.Set<QuoteItem>().AsNoTracking().Include(x => x.Quote)
                .OrderBy(x => x.SortOrder).ToListAsync();
            items.Where(x => x.Quote.Code == "BG-QIS-OK").Select(x => (x.SheetName, x.PriceMissing))
                .Should().Equal(("KẾT CẤU", false), ("NƯỚC", true));
            // One line no longer matches, so the whole quote keeps its single list.
            items.Where(x => x.Quote.Code == "BG-QIS").Select(x => (x.SheetName, x.PriceMissing))
                .Should().Equal((null, false), (null, false), (null, false));
        }
        finally { await db.Database.EnsureDeletedAsync(); }
    }

    private static AppDbContext NewDatabase()
    {
        var builder = new SqlConnectionStringBuilder(Environment.GetEnvironmentVariable("NICON_SQL_TEST_CONNECTION"))
        { InitialCatalog = $"NiconQuoteItemSheetTest_{Guid.NewGuid():N}", Pooling = false };
        return new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(builder.ConnectionString).Options);
    }
}
