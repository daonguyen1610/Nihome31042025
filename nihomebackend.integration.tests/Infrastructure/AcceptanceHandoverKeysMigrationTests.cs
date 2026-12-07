using System.Reflection;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using nihomebackend.Migrations;

namespace NihomeBackend.IntegrationTests.Infrastructure;

/// <summary>
/// Q-16 step 3. The integration factory uses an in-memory database, so the migration SQL never runs there.
/// These tests pin the order and the guards of the SQL text; the SQL Server rehearsal proves the rest.
/// </summary>
public class AcceptanceHandoverKeysMigrationTests
{
    private static readonly string[] Tables = ["acceptance_records", "as_built_documents", "handover_records"];

    [Fact]
    public void DuplicateCheck_IsReadOnlyAndRunsBeforeTheIndexesChange()
    {
        var operations = GetOperations("Up");
        var firstChange = operations.FindIndex(operation => operation is not SqlOperation);
        var sqlBefore = string.Join('\n', operations.Take(firstChange).OfType<SqlOperation>().Select(operation => operation.Sql));

        sqlBefore.Should().Contain("THROW 51037");
        sqlBefore.Should().NotContainAny("UPDATE ", "INSERT ", "DELETE ");
        sqlBefore.Should().Contain("GROUP BY OperationalProjectId, AcceptanceCode")
            .And.Contain("GROUP BY OperationalProjectId, DocumentCode")
            .And.Contain("FROM handover_records GROUP BY OperationalProjectId HAVING");
    }

    [Fact]
    public void Up_MakesTheSourceDossierOptional_AndMovesUniquenessToTheProject()
    {
        var operations = GetOperations("Up");

        operations.OfType<AlterColumnOperation>().Should().OnlyContain(operation =>
            operation.Name == "DesignProjectId" && operation.IsNullable);
        operations.OfType<AlterColumnOperation>().Select(operation => operation.Table).Should().BeEquivalentTo(Tables);
        operations.OfType<CreateIndexOperation>().Where(operation => operation.IsUnique)
            .Should().HaveCount(3).And.OnlyContain(operation => operation.Columns[0] == "OperationalProjectId");
        operations.OfType<CreateIndexOperation>().Should().NotContain(operation =>
            operation.IsUnique && operation.Columns.Contains("DesignProjectId"));
        // Deleting a dossier unlinks its as-built documents in the service; the cascade is gone.
        operations.OfType<AddForeignKeyOperation>().Should().ContainSingle()
            .Which.OnDelete.Should().Be(ReferentialAction.Restrict);
    }

    [Fact]
    public void Down_StopsBeforeAnyChangeWhenARecordHasNoSourceDossier()
    {
        var operations = GetOperations("Down");

        var guard = operations[0].Should().BeOfType<SqlOperation>().Subject.Sql;
        guard.Should().Contain("THROW 51038");
        foreach (var table in Tables)
            guard.Should().Contain($"SELECT 1 FROM {table} WHERE DesignProjectId IS NULL");
    }

    private static List<MigrationOperation> GetOperations(string direction)
    {
        var migration = new MoveAcceptanceHandoverKeysToProject();
        var migrationBuilder = new MigrationBuilder("Microsoft.EntityFrameworkCore.SqlServer");
        typeof(MoveAcceptanceHandoverKeysToProject)
            .GetMethod(direction, BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(migration, [migrationBuilder]);
        return migrationBuilder.Operations.ToList();
    }
}
