using System.Reflection;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using nihomebackend.Migrations;

namespace NihomeBackend.IntegrationTests.Infrastructure;

/// <summary>
/// The integration factory uses an in-memory database, so the migration SQL never runs there.
/// These tests pin the order and the guards of the SQL text; the SQL Server rehearsal proves the rest.
/// </summary>
public class ConstructionProjectBackfillMigrationTests
{
    private static readonly string[] Tables =
        ["construction_tasks", "site_diaries", "punch_items", "acceptance_records", "as_built_documents", "handover_records"];

    [Fact]
    public void Preflight_IsReadOnlyAndRunsBeforeAnyWrite()
    {
        var operations = GetOperations();
        var firstWrite = operations.FindIndex(operation =>
            operation is not SqlOperation sql || sql.Sql.Contains("UPDATE ", StringComparison.Ordinal));
        var sqlBefore = string.Join('\n', operations.Take(firstWrite).OfType<SqlOperation>().Select(operation => operation.Sql));

        sqlBefore.Should().Contain("THROW 51032").And.Contain("THROW 51033");
        sqlBefore.Should().NotContainAny("UPDATE ", "INSERT ", "DELETE ");
        // Only dossiers that own construction records can stop the app from starting.
        foreach (var table in Tables)
            sqlBefore.Should().Contain($"SELECT DesignProjectId FROM {table}");
    }

    [Fact]
    public void Migration_AttachesThroughContractOnlyWhereTheDossierHasNoProject_AndKeepsOldThrowCodes()
    {
        var sql = GetSql();

        sql.Should().Contain("dp.OperationalProjectId IS NULL");
        sql.Should().Contain("c.OperationalProjectId IS NOT NULL");
        sql.Should().NotContain("THROW 51030").And.NotContain("THROW 51031");
    }

    [Fact]
    public void Integrity_IsCheckedBeforeTheColumnsBecomeNotNull()
    {
        var operations = GetOperations();
        var check = operations.FindIndex(operation =>
            operation is SqlOperation sql && sql.Sql.Contains("post-migration integrity validation failed", StringComparison.Ordinal));
        var firstAlter = operations.FindIndex(operation => operation is AlterColumnOperation);

        check.Should().BePositive();
        check.Should().BeLessThan(firstAlter);
        operations.OfType<AddColumnOperation>().Where(operation => operation.Name == "OperationalProjectId")
            .Select(operation => operation.Table).Should().BeEquivalentTo(Tables);
        operations.OfType<AddColumnOperation>().Should().OnlyContain(operation => operation.IsNullable);
        operations.OfType<AlterColumnOperation>().Select(operation => operation.Table).Should().BeEquivalentTo(Tables);
        operations.OfType<AlterColumnOperation>().Should().OnlyContain(operation => !operation.IsNullable);
    }

    [Fact]
    public void Migration_KeepsTheOldUniqueIndexesAndRestrictsDeletes()
    {
        var operations = GetOperations();

        operations.OfType<DropIndexOperation>().Should().BeEmpty();
        operations.OfType<AddForeignKeyOperation>().Should().HaveCount(Tables.Length)
            .And.OnlyContain(operation => operation.OnDelete == ReferentialAction.Restrict);
        operations.OfType<CreateIndexOperation>().Should().OnlyContain(operation => !operation.IsUnique);
    }

    private static string GetSql() =>
        string.Join('\n', GetOperations().OfType<SqlOperation>().Select(operation => operation.Sql));

    private static List<MigrationOperation> GetOperations()
    {
        var migration = new AddOperationalProjectToConstructionRecords();
        var migrationBuilder = new MigrationBuilder("Microsoft.EntityFrameworkCore.SqlServer");
        typeof(AddOperationalProjectToConstructionRecords)
            .GetMethod("Up", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(migration, [migrationBuilder]);
        return migrationBuilder.Operations.ToList();
    }
}
