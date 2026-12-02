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
/// "tenders / submit" becomes Trưởng phòng Kinh doanh kiểm tra → Ban Giám đốc phê duyệt. The seeder
/// never overwrites a row, so a migration moves existing rows, but only unedited ones.
/// </summary>
public class TenderSubmitChainMigrationTests : IDisposable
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
            new() { Order = 1, Name = "QS soát chi phí", ApproverRoleCode = "TENDER_QS", SlaHours = 24 },
            new() { Order = 2, Name = "Trưởng phòng Kinh doanh duyệt cuối", ApproverRoleCode = "DEPT_HEAD:CRM", SlaHours = 24 },
        }, Web);

        Assert.Equal(earlierSeed, TenderSubmitChainTbpThenBgd.PreviousStepsJson);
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

        var submit = _db.WorkflowConfigs.Single(w => w.Module == "tenders" && w.Action == "submit");
        Assert.Equal(TenderSubmitChainTbpThenBgd.StepsJson, submit.StepsJson);
        using var doc = JsonDocument.Parse(submit.StepsJson);
        var roles = doc.RootElement.EnumerateArray().Select(s => s.GetProperty("approverRoleCode").GetString());
        Assert.Equal(["DEPT_HEAD:CRM", "BGD"], roles);
    }

    [Fact]
    public void Up_ChangesOnlyARowWhoseStepsStillEqualTheEarlierSeed()
    {
        var sql = Sql("Up");

        Assert.Contains("Module = N'tenders' AND Action = N'submit'", sql);
        Assert.Contains($"StepsJson = N'{TenderSubmitChainTbpThenBgd.PreviousStepsJson}'", sql);
        Assert.Contains($"SET StepsJson = N'{TenderSubmitChainTbpThenBgd.StepsJson}'", sql);
    }

    [Fact]
    public void Down_RestoresTheEarlierStepsOnlyWhileTheyAreStillTheMigrationOnes()
    {
        var sql = Sql("Down");

        Assert.Contains($"SET StepsJson = N'{TenderSubmitChainTbpThenBgd.PreviousStepsJson}'", sql);
        Assert.Contains($"StepsJson = N'{TenderSubmitChainTbpThenBgd.StepsJson}'", sql);
    }

    private static string Sql(string direction)
    {
        var migrationBuilder = new MigrationBuilder("Microsoft.EntityFrameworkCore.SqlServer");
        typeof(TenderSubmitChainTbpThenBgd)
            .GetMethod(direction, BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(new TenderSubmitChainTbpThenBgd(), [migrationBuilder]);
        return migrationBuilder.Operations.OfType<SqlOperation>().Single().Sql;
    }
}
