using System.Reflection;
using System.Text.Json;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using nihomebackend.Migrations;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.Rbac;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Data;

/// <summary>
/// The director step of "contracts / sign" takes one person the sender chooses; "everyone approves"
/// put the administrators in front of the director. Existing databases keep the old value unless
/// the migration moves it, and only while the step is still the seeded one.
/// </summary>
public class ContractSignBoardStepTests : IDisposable
{
    private readonly AppDbContext _db = DbContextFactory.Create();

    public void Dispose() => _db.Dispose();

    [Fact]
    public void Seed_LetsTheSenderChooseTheDirector_AndKeepsTheOtherSteps()
    {
        _db.Roles.AddRange(
            new Role { Code = "BGD", Name = "BGD" },
            new Role { Code = "LEGAL_OFFICER", Name = "LEGAL_OFFICER" },
            new Role { Code = "ACCOUNTANT", Name = "ACCOUNTANT" });
        _db.SaveChanges();

        WorkflowConfigSeeder.Seed(_db);

        var steps = JsonDocument.Parse(_db.WorkflowConfigs
            .Single(w => w.Module == "contracts" && w.Action == "sign").StepsJson).RootElement
            .EnumerateArray().Select(step => (
                step.GetProperty("approverPermission").GetString(),
                step.GetProperty("requireAllApprovers").GetBoolean())).ToList();
        Assert.Equal(
        [
            ("approval.contracts.legal", false),
            ("approval.contracts.sales", false),
            ("approval.contracts.board", false),
        ], steps);
    }

    [Fact]
    public void Up_MovesOnlyAThirdStepThatIsStillTheSeededBoardStepWithEveryoneOn()
    {
        var sql = Sql("Up");

        Assert.Contains("Module = N'contracts' AND Action = N'sign'", sql);
        Assert.Contains("JSON_VALUE(StepsJson, '$[2].approverPermission') = N'approval.contracts.board'", sql);
        Assert.Contains("JSON_VALUE(StepsJson, '$[2].requireAllApprovers') = 'true'", sql);
        Assert.Contains("JSON_QUERY(StepsJson, '$[3]') IS NULL", sql);
        Assert.Contains("JSON_MODIFY(StepsJson, '$[2].requireAllApprovers', CAST(0 AS bit))", sql);
    }

    [Fact]
    public void Down_PutsEveryoneBackOnlyWhileTheStepIsStillTheMigrationOne()
    {
        var sql = Sql("Down");

        Assert.Contains("JSON_VALUE(StepsJson, '$[2].requireAllApprovers') = 'false'", sql);
        Assert.Contains("JSON_MODIFY(StepsJson, '$[2].requireAllApprovers', CAST(1 AS bit))", sql);
    }

    private static string Sql(string direction)
    {
        var migrationBuilder = new MigrationBuilder("Microsoft.EntityFrameworkCore.SqlServer");
        typeof(ContractSignBoardChosenBySender)
            .GetMethod(direction, BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(new ContractSignBoardChosenBySender(), [migrationBuilder]);
        return migrationBuilder.Operations.OfType<SqlOperation>().Single().Sql;
    }
}
