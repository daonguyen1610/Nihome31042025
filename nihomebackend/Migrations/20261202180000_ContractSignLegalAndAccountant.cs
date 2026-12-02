using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using NihomeBackend.Data;

#nullable disable

namespace nihomebackend.Migrations
{
    /// <summary>
    /// NICON decision D1: Kế toán reviews a contract in the same step as Pháp chế. WorkflowConfigSeeder
    /// never overwrites a row, so the new first step of "contracts / sign" would not reach existing
    /// databases. The row is updated only while its steps still equal the earlier seed, so a chain an
    /// administrator edited in /admin/workflows is left alone.
    /// </summary>
    [DbContext(typeof(AppDbContext))]
    [Migration("20261202180000_ContractSignLegalAndAccountant")]
    public partial class ContractSignLegalAndAccountant : Migration
    {
        // Frozen copies of the stored step format, so later changes to the step DTO cannot change
        // what this migration compares or writes. They serialize the way WorkflowConfigSeeder did.
        private sealed record Step(
            int Order, string Name, string ApproverRoleCode, int SlaHours, bool RequireAllApprovers,
            string ConditionExpression);

        private sealed record CoStep(
            int Order, string Name, string ApproverRoleCode,
            [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string[] AdditionalApproverRoleCodes,
            int SlaHours, bool RequireAllApprovers, string ConditionExpression);

        private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

        internal static readonly string PreviousStepsJson = JsonSerializer.Serialize(new[]
        {
            new Step(1, "Pháp chế soát xét", "LEGAL_OFFICER", 24, false, null),
            new Step(2, "Trưởng phòng Kinh doanh xác nhận", "DEPT_HEAD:CRM", 24, false, null),
            new Step(3, "Ban Giám đốc ký", "BGD", 48, true, null),
        }, Json);

        internal static readonly string StepsJson = JsonSerializer.Serialize(new[]
        {
            new CoStep(1, "Pháp chế và Kế toán soát xét", "LEGAL_OFFICER", ["ACCOUNTANT"], 24, false, null),
            new CoStep(2, "Trưởng phòng Kinh doanh xác nhận", "DEPT_HEAD:CRM", null, 24, false, null),
            new CoStep(3, "Ban Giám đốc ký", "BGD", null, 48, true, null),
        }, Json);

        private const string PreviousDescription = "Chuỗi ký hợp đồng chính thức: Pháp chế, Sales Manager, Giám đốc.";
        private const string Description = "Chuỗi ký hợp đồng chính thức: Pháp chế và Kế toán, Trưởng phòng Kinh doanh, Ban Giám đốc.";

        protected override void Up(MigrationBuilder migrationBuilder) =>
            Swap(migrationBuilder, PreviousStepsJson, StepsJson, PreviousDescription, Description);

        protected override void Down(MigrationBuilder migrationBuilder) =>
            Swap(migrationBuilder, StepsJson, PreviousStepsJson, Description, PreviousDescription);

        private static void Swap(MigrationBuilder migrationBuilder, string from, string to, string fromDescription,
            string toDescription) =>
            migrationBuilder.Sql($"""
                UPDATE workflow_configs
                SET StepsJson = {Literal(to)},
                    Description = CASE WHEN Description = {Literal(fromDescription)} THEN {Literal(toDescription)} ELSE Description END,
                    UpdatedAt = SYSUTCDATETIME()
                WHERE Module = N'contracts' AND Action = N'sign' AND StepsJson = {Literal(from)};
                """);

        private static string Literal(string value) => "N'" + value.Replace("'", "''") + "'";
    }
}
