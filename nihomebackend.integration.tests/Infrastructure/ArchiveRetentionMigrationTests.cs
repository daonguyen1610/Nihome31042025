using System.Reflection;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using nihomebackend.Migrations;

namespace NihomeBackend.IntegrationTests.Infrastructure;

public class ArchiveRetentionMigrationTests
{
    [Fact]
    public void Upgrade_KeepsThePromisedDeadline_AndRollbackRefusesToBreakIt()
    {
        GetSql("Up").Should().Contain("SET [RestoreUntil] = DATEADD(day, 30, [DisabledAt])");
        GetSql("Down").Should().Contain("WHERE [ArchivedAt] IS NOT NULL")
            .And.Contain("WHERE [RestoreUntil] <> DATEADD(day, 30, [DisabledAt])");
    }

    private static string GetSql(string direction)
    {
        var migration = (Migration)Activator.CreateInstance(typeof(AddArchiveRetention))!;
        var builder = new MigrationBuilder("Microsoft.EntityFrameworkCore.SqlServer");
        typeof(AddArchiveRetention).GetMethod(direction, BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(migration, [builder]);
        return string.Join('\n', builder.Operations.OfType<SqlOperation>().Select(operation => operation.Sql));
    }
}
