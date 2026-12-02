using System.Text.Json;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using NihomeBackend.Data;

#nullable disable

namespace nihomebackend.Migrations
{
    /// <summary>
    /// WorkflowConfigSeeder never overwrites a row, so the new default chain for "tenders / submit"
    /// (Trưởng phòng Kinh doanh kiểm tra, then Ban Giám đốc phê duyệt, as in the NICON approval
    /// matrix) would not reach existing databases. The row is updated only while its steps still
    /// equal the earlier seed (QS soát chi phí, then Trưởng phòng Kinh doanh duyệt cuối), so a
    /// chain an administrator edited in /admin/workflows is left alone.
    /// </summary>
    [DbContext(typeof(AppDbContext))]
    [Migration("20261202090000_TenderSubmitChainTbpThenBgd")]
    public partial class TenderSubmitChainTbpThenBgd : Migration
    {
        // Frozen copy of the stored step format, so later changes to the step DTO cannot change
        // what this migration compares or writes. It serializes the way WorkflowConfigSeeder did.
        private sealed record Step(
            int Order, string Name, string ApproverRoleCode, int SlaHours, bool RequireAllApprovers,
            string ConditionExpression);

        private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

        internal static readonly string PreviousStepsJson = JsonSerializer.Serialize(new[]
        {
            new Step(1, "QS soát chi phí", "TENDER_QS", 24, false, null),
            new Step(2, "Trưởng phòng Kinh doanh duyệt cuối", "DEPT_HEAD:CRM", 24, false, null),
        }, Json);

        internal static readonly string StepsJson = JsonSerializer.Serialize(new[]
        {
            new Step(1, "Trưởng phòng Kinh doanh kiểm tra", "DEPT_HEAD:CRM", 24, false, null),
            new Step(2, "Ban Giám đốc phê duyệt", "BGD", 48, false, null),
        }, Json);

        protected override void Up(MigrationBuilder migrationBuilder) => Swap(migrationBuilder, PreviousStepsJson, StepsJson);

        protected override void Down(MigrationBuilder migrationBuilder) => Swap(migrationBuilder, StepsJson, PreviousStepsJson);

        private static void Swap(MigrationBuilder migrationBuilder, string from, string to) =>
            migrationBuilder.Sql($"""
                UPDATE workflow_configs
                SET StepsJson = {Literal(to)}, UpdatedAt = SYSUTCDATETIME()
                WHERE Module = N'tenders' AND Action = N'submit' AND StepsJson = {Literal(from)};
                """);

        private static string Literal(string value) => "N'" + value.Replace("'", "''") + "'";
    }
}
