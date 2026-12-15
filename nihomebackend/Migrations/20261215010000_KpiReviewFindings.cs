using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using NihomeBackend.Data;

#nullable disable

namespace nihomebackend.Migrations;

/// <summary>
/// KPI review findings: keep the first approval date of a drawing, and replace stored texts that
/// promised KPI scoring for tasks that score none. Seeds only insert missing keys.
/// </summary>
[DbContext(typeof(AppDbContext))]
[Migration("20261215010000_KpiReviewFindings")]
public partial class KpiReviewFindings : Migration
{
    private sealed record Rename(string Key, string Language, string PreviousValue, string Value);
    private static readonly Rename[] Renames =
    [
        new("deletionImpact.item.workPackages.tasks", "vi", "Đầu việc (bao gồm xác nhận KPI)", "Đầu việc (bao gồm xác nhận hoàn thành)"),
        new("deletionImpact.item.workPackages.tasks", "en", "Tasks (including KPI verification)", "Tasks (including confirmations)"),
        new("deletionImpact.item.workPackages.tasks", "zh", "任务（含KPI确认）", "任务（含完成确认）"),
        new("deletionImpact.item.workPackages.tasks", "ja", "タスク（KPI確認を含む）", "タスク（完了確認を含む）"),
        new("notification.work-task.verified.title", "vi", "Đầu việc KPI đã được xác nhận", "Đầu việc đã được xác nhận"),
        new("notification.work-task.verified.title", "en", "KPI task verified", "Task confirmed"),
        new("notification.work-task.verified.title", "zh", "KPI任务已确认", "任务已确认"),
        new("notification.work-task.verified.title", "ja", "KPIタスクが確認されました", "タスクが確認されました"),
        new("notification.work-task.verified.body", "vi", "“{{taskTitle}}” trong nhóm “{{packageName}}” đã đủ điều kiện ghi nhận KPI.", "“{{taskTitle}}” trong nhóm “{{packageName}}” đã được xác nhận hoàn thành."),
        new("notification.work-task.verified.body", "en", "“{{taskTitle}}” in “{{packageName}}” is now eligible for KPI scoring.", "“{{taskTitle}}” in “{{packageName}}” has been confirmed as done."),
        new("notification.work-task.verified.body", "zh", "“{{packageName}}”中的“{{taskTitle}}”现可计入KPI。", "“{{packageName}}”中的“{{taskTitle}}”已确认完成。"),
        new("notification.work-task.verified.body", "ja", "「{{packageName}}」の「{{taskTitle}}」がKPI評価対象になりました。", "「{{packageName}}」の「{{taskTitle}}」の完了が確認されました。"),
        new("rbac.perm.work.packages.verify.label", "vi", "Xác nhận đầu việc KPI", "Xác nhận đầu việc hoàn thành"),
        new("rbac.perm.work.packages.verify.label", "en", "Verify KPI work tasks", "Confirm completed tasks"),
        new("rbac.perm.work.packages.verify.label", "zh", "确认KPI任务", "确认已完成任务"),
        new("rbac.perm.work.packages.verify.label", "ja", "KPI作業タスクを確認", "完了タスクを確認"),
        new("rbac.perm.work.packages.verify.description", "vi", "Xác nhận độc lập đầu việc hoàn thành trước khi ghi nhận vào KPI.", "Xác nhận độc lập đầu việc đã hoàn thành. Đầu việc có tính KPI chỉ được ghi nhận sau bước này."),
        new("rbac.perm.work.packages.verify.description", "en", "Independently verify completed tasks before they count toward KPIs.", "Independently confirm completed tasks. Tasks scored for KPI count only after this step."),
        new("rbac.perm.work.packages.verify.description", "zh", "在计入KPI前独立确认已完成任务。", "独立确认已完成任务。计入KPI的任务经此步骤后才计分。"),
        new("rbac.perm.work.packages.verify.description", "ja", "KPIに計上する前に完了タスクを独立して確認します。", "完了タスクを独立して確認します。KPI対象のタスクはこの確認後に計上されます。"),
    ];

    private static readonly (string Code, string PreviousValue, string Value)[] Descriptions =
    [
        ("work-task.awaiting-verification", "Người xác nhận nhận thông báo khi đầu việc KPI hoàn thành.", "Người xác nhận nhận thông báo khi đầu việc hoàn thành và chờ xác nhận."),
        ("work-task.verified", "Người phụ trách được thông báo khi đầu việc đã được xác nhận KPI.", "Người phụ trách được thông báo khi đầu việc nội bộ đã được xác nhận."),
    ];

    protected override void Up(MigrationBuilder migrationBuilder)
    {
        foreach (var table in new[] { "basic_design_docs", "shop_drawings" })
            migrationBuilder.AddColumn<DateTime>(name: "ApprovedAt", table: table, type: "datetime2", nullable: true);
        // The last change is the closest record of when an approved drawing was approved.
        migrationBuilder.Sql("""
            UPDATE basic_design_docs SET ApprovedAt = UpdatedAt
            WHERE Status IN (N'InternallyApproved', N'SubmittedForPermit', N'PermitApproved');
            """);
        migrationBuilder.Sql("""
            UPDATE shop_drawings SET ApprovedAt = UpdatedAt
            WHERE Status IN (N'Approved', N'PendingIfc', N'Released');
            """);
        foreach (var rename in Renames)
            ReplaceText(migrationBuilder, rename, rename.PreviousValue, rename.Value);
        foreach (var (code, previous, value) in Descriptions)
            ReplaceDescription(migrationBuilder, code, previous, value);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        foreach (var rename in Renames)
            ReplaceText(migrationBuilder, rename, rename.Value, rename.PreviousValue);
        foreach (var (code, previous, value) in Descriptions)
            ReplaceDescription(migrationBuilder, code, value, previous);
        foreach (var table in new[] { "basic_design_docs", "shop_drawings" })
            migrationBuilder.DropColumn(name: "ApprovedAt", table: table);
    }

    // Only the old default is replaced, so a text ADMIN edited stays.
    private static void ReplaceText(MigrationBuilder migrationBuilder, Rename rename, string from, string to) =>
        migrationBuilder.Sql($"""
            UPDATE translations
            SET Value = {Literal(to)}, UpdatedAt = SYSUTCDATETIME()
            WHERE [Key] = {Literal(rename.Key)}
              AND LanguageCode = {Literal(rename.Language)}
              AND Value COLLATE Latin1_General_100_BIN2 = {Literal(from)};
            """);

    private static void ReplaceDescription(MigrationBuilder migrationBuilder, string code, string from, string to) =>
        migrationBuilder.Sql($"""
            UPDATE notification_templates
            SET AdminDescription = {Literal(to)}
            WHERE Code = {Literal(code)}
              AND AdminDescription COLLATE Latin1_General_100_BIN2 = {Literal(from)};
            """);

    private static string Literal(string value) => "N'" + value.Replace("'", "''") + "'";
}
