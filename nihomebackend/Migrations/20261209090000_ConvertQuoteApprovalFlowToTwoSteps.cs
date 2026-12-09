using System.Text.Json;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using NihomeBackend.Data;

#nullable disable

namespace nihomebackend.Migrations
{
    /// <summary>
    /// WorkflowConfigSeeder never overwrites a row, so the two-step default for "quotes / approve"
    /// (a member of Kinh doanh checks, then Ban Giám đốc approves) would not reach existing
    /// databases. The row moves only while it is still the earlier default that nobody edited: one
    /// step by the head of Cung ứng, 24 hours, not everyone, and the earlier description. Name,
    /// active flag and display order are not compared. A flow an administrator edited stays as it is.
    /// </summary>
    [DbContext(typeof(AppDbContext))]
    [Migration("20261209090000_ConvertQuoteApprovalFlowToTwoSteps")]
    public partial class ConvertQuoteApprovalFlowToTwoSteps : Migration
    {
        // Frozen copy of the stored step format, so later changes to the step DTO cannot change
        // what this migration writes. It serializes the way WorkflowConfigSeeder does.
        private sealed record Step(
            int Order, string Name, string ApproverRoleCode, int SlaHours, bool RequireAllApprovers,
            string ConditionExpression);

        private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

        internal const string PreviousDescription =
            "Người gửi chọn một Trưởng phòng Cung ứng để duyệt báo giá; người gửi không tự duyệt.";

        internal const string Description =
            "Một thành viên Phòng Kinh doanh kiểm tra, rồi Ban Giám đốc phê duyệt báo giá; người gửi và người phụ trách không tự duyệt.";

        internal static readonly string PreviousStepsJson = JsonSerializer.Serialize(new[]
        {
            new Step(1, "Trưởng phòng Cung ứng được chọn duyệt", "DEPT_HEAD:PROCUREMENT", 24, false, null),
        }, Json);

        internal static readonly string StepsJson = JsonSerializer.Serialize(new[]
        {
            new Step(1, "Phòng Kinh doanh kiểm tra", "*:CRM", 24, false, null),
            new Step(2, "Ban Giám đốc phê duyệt", "BGD", 48, false, null),
        }, Json);

        protected override void Up(MigrationBuilder migrationBuilder) =>
            migrationBuilder.Sql($"""
                UPDATE workflow_configs
                SET StepsJson = {Literal(StepsJson)}, Description = {Literal(Description)}, UpdatedAt = SYSUTCDATETIME()
                WHERE Module = N'quotes' AND Action = N'approve'
                  AND Description = {Literal(PreviousDescription)}
                  AND JSON_VALUE(StepsJson, '$[0].approverRoleCode') = N'DEPT_HEAD:PROCUREMENT'
                  AND JSON_VALUE(StepsJson, '$[0].slaHours') = '24'
                  AND JSON_VALUE(StepsJson, '$[0].requireAllApprovers') = 'false'
                  AND JSON_QUERY(StepsJson, '$[1]') IS NULL;
                """);

        protected override void Down(MigrationBuilder migrationBuilder) =>
            migrationBuilder.Sql($"""
                UPDATE workflow_configs
                SET StepsJson = {Literal(PreviousStepsJson)}, Description = {Literal(PreviousDescription)}, UpdatedAt = SYSUTCDATETIME()
                WHERE Module = N'quotes' AND Action = N'approve'
                  AND Description = {Literal(Description)}
                  AND StepsJson = {Literal(StepsJson)};
                """);

        private static string Literal(string value) => "N'" + value.Replace("'", "''") + "'";
    }
}
