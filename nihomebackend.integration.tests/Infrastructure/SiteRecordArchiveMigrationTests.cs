using System.Reflection;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using NihomeBackend.Migrations;

namespace NihomeBackend.IntegrationTests.Infrastructure;

public class SiteRecordArchiveMigrationTests
{
    [Fact]
    public void Rollback_IsRefusedWhileAnySiteRecordIsArchived()
    {
        var builder = new MigrationBuilder("Microsoft.EntityFrameworkCore.SqlServer");
        typeof(AddSiteRecordArchive).GetMethod("Down", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(Activator.CreateInstance(typeof(AddSiteRecordArchive)), [builder]);

        var guards = builder.Operations.TakeWhile(x => x is SqlOperation).Cast<SqlOperation>().Select(x => x.Sql).ToList();

        // Every guard runs before the first column is dropped.
        guards.Should().HaveCount(6);
        foreach (var table in new[] { "construction_tasks", "punch_items", "hse_violations", "qa_qc_dossiers",
                     "construction_resource_requests", "construction_qs_batches" })
            guards.Should().ContainSingle(sql => sql.Contains($"FROM [{table}] WHERE [ArchivedAt] IS NOT NULL"));
    }
}
