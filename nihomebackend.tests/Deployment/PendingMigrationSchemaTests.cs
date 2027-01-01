using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using NihomeBackend.Data;

namespace nihomebackend.tests.Deployment;

public sealed class PendingMigrationSchemaTests
{
    [Fact]
    public void ArchiveAndTenderSql_UsesTheConnectionDefaultSchemaInBothDirections()
    {
        using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer("Server=unused;Database=unused")
            .Options);
        var migrator = db.GetService<IMigrator>();
        const string previous = "20261229000000_AddResourceRequestBoardFlag";
        const string current = "20261231190000_SyncCrmQuoteTenderLabels";

        var upgrade = migrator.GenerateScript(previous, current);
        Assert.Contains("UPDATE [hard_delete_operations]", upgrade);
        Assert.Contains("FROM [quotes] AS q", upgrade);
        Assert.Contains("JOIN [opportunities] AS o", upgrade);
        Assert.Contains("LEFT JOIN [customers] AS c", upgrade);
        Assert.Contains("UPDATE [tender_checklist_items]", upgrade);
        Assert.Contains("Quote customer backfill is incomplete.", upgrade);

        var rollback = migrator.GenerateScript(current, previous);
        Assert.Contains("FROM [customers] WHERE ArchivedAt IS NOT NULL", rollback);
        Assert.Contains("FROM [hard_delete_operations]", rollback);

        foreach (var script in new[] { upgrade, rollback })
        {
            Assert.DoesNotMatch(@"(?i)\b(?:dbo|niconNew)\b\]?\s*\.", script);
        }
    }
}
