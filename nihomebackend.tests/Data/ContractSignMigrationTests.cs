using System.Reflection;
using System.Text.Json;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using nihomebackend.Migrations;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Models.Rbac;
using nihomebackend.tests.Helpers;

namespace nihomebackend.tests.Data;

/// <summary>
/// NICON D1: step 1 of "contracts / sign" becomes Pháp chế and Kế toán together. The seeder never
/// overwrites a row, so a migration moves existing rows, but only unedited ones.
/// </summary>
public class ContractSignMigrationTests : IDisposable
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);
    private readonly AppDbContext _db = DbContextFactory.Create();

    public void Dispose() => _db.Dispose();

    [Fact]
    public void PreviousSteps_AreExactlyWhatTheEarlierSeedStored()
    {
        // The seeder stores List<WorkflowStepResponse> serialised with the Web defaults.
        var earlierSeed = JsonSerializer.Serialize(new List<WorkflowStepResponse>
        {
            new() { Order = 1, Name = "Pháp chế soát xét", ApproverRoleCode = "LEGAL_OFFICER", SlaHours = 24 },
            new() { Order = 2, Name = "Trưởng phòng Kinh doanh xác nhận", ApproverRoleCode = "DEPT_HEAD:CRM", SlaHours = 24 },
            new() { Order = 3, Name = "Ban Giám đốc ký", ApproverRoleCode = "BGD", SlaHours = 48, RequireAllApprovers = true },
        }, Web);

        Assert.Equal(earlierSeed, ContractSignLegalAndAccountant.PreviousStepsJson);
    }

    [Fact]
    public void NewSeed_StoresTheSameStepsAsTheMigration()
    {
        _db.Roles.Add(new Role { Code = "BGD", Name = "BGD" });
        _db.Roles.Add(new Role { Code = "DEPT_HEAD", Name = "DEPT_HEAD", GrantsByDepartment = true });
        _db.Roles.Add(new Role { Code = "LEGAL_OFFICER", Name = "LEGAL_OFFICER" });
        _db.Roles.Add(new Role { Code = "TENDER_QS", Name = "TENDER_QS" });
        _db.Roles.Add(new Role { Code = "DESIGN_MANAGER", Name = "DESIGN_MANAGER" });
        _db.Roles.Add(new Role { Code = "PM", Name = "PM" });
        _db.Roles.Add(new Role { Code = "ACCOUNTANT", Name = "ACCOUNTANT" });
        _db.RoleGroups.AddRange(
            new RoleGroup { Code = "CRM", LabelKey = "rbac.group.crm" },
            new RoleGroup { Code = "PROCUREMENT", LabelKey = "rbac.group.procurement" });
        _db.SaveChanges();

        WorkflowConfigSeeder.Seed(_db);

        var sign = _db.WorkflowConfigs.Single(w => w.Module == "contracts" && w.Action == "sign");
        Assert.Equal(ContractSignLegalAndAccountant.StepsJson, sign.StepsJson);
        using var doc = JsonDocument.Parse(sign.StepsJson);
        var first = doc.RootElement[0];
        Assert.Equal("LEGAL_OFFICER", first.GetProperty("approverRoleCode").GetString());
        Assert.Equal(["ACCOUNTANT"], first.GetProperty("additionalApproverRoleCodes").EnumerateArray().Select(x => x.GetString()));
        Assert.False(doc.RootElement[1].TryGetProperty("additionalApproverRoleCodes", out _));
    }

    [Fact]
    public void Up_ChangesOnlyARowWhoseStepsStillEqualTheEarlierSeed()
    {
        var sql = Sql("Up");

        Assert.Contains("Module = N'contracts' AND Action = N'sign'", sql);
        Assert.Contains($"StepsJson = N'{ContractSignLegalAndAccountant.PreviousStepsJson}'", sql);
        Assert.Contains($"SET StepsJson = N'{ContractSignLegalAndAccountant.StepsJson}'", sql);
        Assert.Contains("Kế toán", sql);
    }

    [Fact]
    public void Down_RestoresTheEarlierStepsOnlyWhileTheyAreStillTheMigrationOnes()
    {
        var sql = Sql("Down");

        Assert.Contains($"SET StepsJson = N'{ContractSignLegalAndAccountant.PreviousStepsJson}'", sql);
        Assert.Contains($"StepsJson = N'{ContractSignLegalAndAccountant.StepsJson}'", sql);
    }

    private static string Sql(string direction)
    {
        var migrationBuilder = new MigrationBuilder("Microsoft.EntityFrameworkCore.SqlServer");
        typeof(ContractSignLegalAndAccountant)
            .GetMethod(direction, BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(new ContractSignLegalAndAccountant(), [migrationBuilder]);
        return migrationBuilder.Operations.OfType<SqlOperation>().Single().Sql;
    }
}
