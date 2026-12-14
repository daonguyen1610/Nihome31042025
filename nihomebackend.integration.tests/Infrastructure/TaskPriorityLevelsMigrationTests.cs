using System.Reflection;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using nihomebackend.Migrations;

namespace NihomeBackend.IntegrationTests.Infrastructure;

/// <summary>The integration database is in memory, so these pin the order of the migration's operations.</summary>
public class TaskPriorityLevelsMigrationTests
{
    [Fact]
    public void Up_CopiesTheOldFlagToHighBeforeDroppingIt()
    {
        var migration = new TaskPriorityLevels();
        var builder = new MigrationBuilder("Microsoft.EntityFrameworkCore.SqlServer");
        typeof(TaskPriorityLevels).GetMethod("Up", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(migration, [builder]);
        var operations = builder.Operations.ToList();

        var added = operations.OfType<AddColumnOperation>().ToList();
        added.Should().HaveCount(3).And.OnlyContain(operation => (string)operation.DefaultValue! == "Medium");
        var copy = operations.FindIndex(operation =>
            operation is SqlOperation sql && sql.Sql.Contains("Priority = N''High'' WHERE IsPriority = 1"));
        var drop = operations.FindIndex(operation => operation is DropColumnOperation { Name: "IsPriority" });
        copy.Should().BeGreaterThan(operations.LastIndexOf(added[^1]));
        drop.Should().BeGreaterThan(copy);
    }
}
