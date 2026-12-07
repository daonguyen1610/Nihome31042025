using System.Reflection;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using nihomebackend.Migrations;

namespace NihomeBackend.IntegrationTests.Infrastructure;

/// <summary>
/// Q-16 step 2. The integration factory uses an in-memory database, so the migration SQL never runs there.
/// These tests pin the order and the guards of the SQL text; the SQL Server rehearsal proves the rest.
/// </summary>
public class ConstructionWorkKeysMigrationTests
{
    private static readonly string[] Tables = ["construction_tasks", "site_diaries", "punch_items"];

    [Fact]
    public void DuplicateCheck_IsReadOnlyAndRunsBeforeTheIndexesChange()
    {
        var operations = GetOperations("Up");
        var firstChange = operations.FindIndex(operation => operation is not SqlOperation);
        var sqlBefore = string.Join('\n', operations.Take(firstChange).OfType<SqlOperation>().Select(operation => operation.Sql));

        sqlBefore.Should().Contain("THROW 51035");
        sqlBefore.Should().NotContainAny("UPDATE ", "INSERT ", "DELETE ");
        sqlBefore.Should().Contain("GROUP BY OperationalProjectId, TaskCode")
            .And.Contain("GROUP BY OperationalProjectId, DiaryDate")
            .And.Contain("GROUP BY OperationalProjectId, PunchCode");
    }

    [Fact]
    public void Up_MakesTheSourceDossierOptional_AndMovesUniquenessToTheProject()
    {
        var operations = GetOperations("Up");

        operations.OfType<AlterColumnOperation>().Should().OnlyContain(operation =>
            operation.Name == "DesignProjectId" && operation.IsNullable);
        operations.OfType<AlterColumnOperation>().Select(operation => operation.Table).Should().BeEquivalentTo(Tables);
        operations.OfType<DropIndexOperation>().Select(operation => operation.Name).Should().BeEquivalentTo(
            "IX_construction_tasks_DesignProjectId_TaskCode", "IX_site_diaries_DesignProjectId_DiaryDate",
            "IX_punch_items_DesignProjectId_PunchCode");
        operations.OfType<CreateIndexOperation>().Should().HaveCount(3).And.OnlyContain(operation =>
            operation.IsUnique && operation.Columns[0] == "OperationalProjectId");
        // Deleting a dossier unlinks its construction work in the service, never through a cascade.
        operations.OfType<AddForeignKeyOperation>().Should().HaveCount(3)
            .And.OnlyContain(operation => operation.OnDelete == ReferentialAction.Restrict);
    }

    [Fact]
    public void Down_StopsBeforeAnyChangeWhenARecordHasNoSourceDossier()
    {
        var operations = GetOperations("Down");

        var guard = operations[0].Should().BeOfType<SqlOperation>().Subject.Sql;
        guard.Should().Contain("THROW 51036");
        foreach (var table in Tables)
            guard.Should().Contain($"SELECT 1 FROM {table} WHERE DesignProjectId IS NULL");
        guard.Should().Contain("cm_schedule_baselines");
    }

    private static List<MigrationOperation> GetOperations(string direction)
    {
        var migration = new MoveConstructionWorkKeysToProject();
        var migrationBuilder = new MigrationBuilder("Microsoft.EntityFrameworkCore.SqlServer");
        typeof(MoveConstructionWorkKeysToProject)
            .GetMethod(direction, BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(migration, [migrationBuilder]);
        return migrationBuilder.Operations.ToList();
    }
}
