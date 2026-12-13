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
/// "quotes / approve" becomes a member of Kinh doanh checks, then Ban Giám đốc approves. The seeder
/// never overwrites a row, so a migration moves existing rows, but only the unedited earlier default.
/// </summary>
public class QuoteApprovalFlowMigrationTests : IDisposable
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);
    private readonly AppDbContext _db = DbContextFactory.Create();

    public void Dispose() => _db.Dispose();

    [Fact]
    public void PreviousSteps_AreExactlyWhatTheEarlierSeedStored()
    {
        var earlierSeed = JsonSerializer.Serialize(new List<WorkflowStepResponse>
        {
            new()
            {
                Order = 1, Name = "Trưởng phòng Cung ứng được chọn duyệt",
                ApproverPermission = "DEPT_HEAD:PROCUREMENT", SlaHours = 24,
            },
        }, Web)
            // Written before the step named a permission.
            .Replace("\"approverPermission\"", "\"approverRoleCode\"");

        Assert.Equal(earlierSeed, ConvertQuoteApprovalFlowToTwoSteps.PreviousStepsJson);
    }

    [Fact]
    public void NewSeed_KeepsTheStepNamesHoursAndDescriptionOfTheMigration()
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

        var approve = _db.WorkflowConfigs.Single(w => w.Module == "quotes" && w.Action == "approve");
        // The migration wrote role references; the seed now names the permission of each step.
        static List<(string Name, int Sla)> Shape(string json) =>
            System.Text.Json.JsonDocument.Parse(json).RootElement.EnumerateArray()
                .Select(step => (step.GetProperty("name").GetString()!, step.GetProperty("slaHours").GetInt32()))
                .ToList();
        Assert.Equal(Shape(ConvertQuoteApprovalFlowToTwoSteps.StepsJson), Shape(approve.StepsJson));
        Assert.Equal(ConvertQuoteApprovalFlowToTwoSteps.Description, approve.Description);
    }

    [Fact]
    public void Up_ChangesOnlyTheUneditedEarlierDefault()
    {
        var sql = Sql("Up");

        Assert.Contains("Module = N'quotes' AND Action = N'approve'", sql);
        Assert.Contains($"Description = N'{ConvertQuoteApprovalFlowToTwoSteps.PreviousDescription}'", sql);
        Assert.Contains("JSON_VALUE(StepsJson, '$[0].approverRoleCode') = N'DEPT_HEAD:PROCUREMENT'", sql);
        Assert.Contains("JSON_QUERY(StepsJson, '$[1]') IS NULL", sql);
        Assert.Contains($"SET StepsJson = N'{ConvertQuoteApprovalFlowToTwoSteps.StepsJson}'", sql);
    }

    [Fact]
    public void Down_RestoresTheEarlierDefaultOnlyWhileItIsStillTheMigrationOne()
    {
        var sql = Sql("Down");

        Assert.Contains($"SET StepsJson = N'{ConvertQuoteApprovalFlowToTwoSteps.PreviousStepsJson}'", sql);
        Assert.Contains($"StepsJson = N'{ConvertQuoteApprovalFlowToTwoSteps.StepsJson}'", sql);
    }

    private static string Sql(string direction)
    {
        var migrationBuilder = new MigrationBuilder("Microsoft.EntityFrameworkCore.SqlServer");
        typeof(ConvertQuoteApprovalFlowToTwoSteps)
            .GetMethod(direction, BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(new ConvertQuoteApprovalFlowToTwoSteps(), [migrationBuilder]);
        return migrationBuilder.Operations.OfType<SqlOperation>().Single().Sql;
    }
}
