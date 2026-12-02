using System.Reflection;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using nihomebackend.Migrations;

namespace nihomebackend.tests.Data;

/// <summary>
/// Internal tasks completed under the old rule count as confirmed, so they do not come back to anyone's
/// "Chờ xác nhận". Tasks that already needed a confirmer, and tasks the assigner gave to themselves, stay as they are.
/// </summary>
public class ConfirmEarlierInternalTaskCompletionsMigrationTests
{
    [Fact]
    public void Up_ConfirmsOnlyCompletedInternalTasksGivenToSomeoneElse()
    {
        var sql = Sql("Up");

        Assert.Contains("SET task.[Status] = N'Verified', task.[VerifiedAt] = task.[CompletedAt]", sql);
        Assert.Contains("task.[Status] = N'Completed'", sql);
        Assert.Contains("package.[Kind] = N'Internal'", sql);
        Assert.Contains("task.[KpiDefinitionId] IS NULL", sql);
        Assert.Contains("package.[Purpose] <> N'LegalPermitting'", sql);
        Assert.Contains("NOT (package.[SourceTenderId] IS NOT NULL AND package.[Purpose] IN (N'TenderPlanning', N'General'))", sql);
        Assert.Contains("COALESCE(task.[ApproverUserId], package.[LeadUserId]) <> task.[AssigneeUserId]", sql);
    }

    [Fact]
    public void Down_ChangesNothing()
    {
        var migrationBuilder = Run("Down");

        Assert.Empty(migrationBuilder.Operations);
    }

    private static string Sql(string direction) =>
        Run(direction).Operations.OfType<SqlOperation>().Single().Sql;

    private static MigrationBuilder Run(string direction)
    {
        var migrationBuilder = new MigrationBuilder("Microsoft.EntityFrameworkCore.SqlServer");
        typeof(ConfirmEarlierInternalTaskCompletions)
            .GetMethod(direction, BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(new ConfirmEarlierInternalTaskCompletions(), [migrationBuilder]);
        return migrationBuilder;
    }
}
