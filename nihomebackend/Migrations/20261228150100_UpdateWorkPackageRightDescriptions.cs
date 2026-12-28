using Microsoft.EntityFrameworkCore.Migrations;

namespace nihomebackend.Migrations;

public partial class UpdateWorkPackageRightDescriptions : Migration
{
    private static readonly (string Action, string Language, string Old, string New)[] Descriptions =
    [
        ("progress", "vi", "Cho phép người phụ trách cập nhật tiến độ đầu việc được giao.", "Cập nhật tiến độ đầu việc khi là người được giao, trưởng nhóm, PM dự án hoặc người quản lý nhóm công việc."),
        ("progress", "en", "Allow assignees to update progress for their assigned tasks.", "Update task progress as the assignee, package lead, project PM or package manager."),
        ("progress", "zh", "允许负责人更新其任务进度。", "作为执行人、工作包负责人、项目经理或工作包管理者更新任务进度。"),
        ("progress", "ja", "担当者が割り当てられたタスクの進捗を更新します。", "担当者、パッケージリーダー、プロジェクトPM、パッケージ管理者として進捗を更新します。"),
        ("verify", "vi", "Xác nhận độc lập đầu việc đã hoàn thành. Đầu việc có tính KPI chỉ được ghi nhận sau bước này.", "Xác nhận độc lập đầu việc đã hoàn thành. Đầu việc tính KPI chỉ được ghi nhận sau bước này. Duyệt giá cần thêm quyền duyệt giá."),
        ("verify", "en", "Independently confirm completed tasks. Tasks scored for KPI count only after this step.", "Independently confirm completed tasks. KPI tasks count only after this step. Approving prices needs the price approval right too."),
        ("verify", "zh", "独立确认已完成任务。计入KPI的任务经此步骤后才计分。", "独立确认已完成任务。计入KPI的任务经此步骤后才计分。审批价格还需价格审批权限。"),
        ("verify", "ja", "完了タスクを独立して確認します。KPI対象のタスクはこの確認後に計上されます。", "完了タスクを独立して確認します。KPI対象はこの確認後に計上されます。価格承認には価格承認権限も必要です。"),
    ];

    protected override void Up(MigrationBuilder migrationBuilder) => Apply(migrationBuilder, forward: true);

    protected override void Down(MigrationBuilder migrationBuilder) => Apply(migrationBuilder, forward: false);

    private static void Apply(MigrationBuilder migrationBuilder, bool forward)
    {
        foreach (var (action, language, oldValue, newValue) in Descriptions)
        {
            var from = forward ? oldValue : newValue;
            var to = forward ? newValue : oldValue;
            migrationBuilder.Sql($"""
                UPDATE translations SET Value = N'{to}', UpdatedAt = SYSUTCDATETIME()
                WHERE [Key] = N'rbac.perm.work.packages.{action}.description'
                    AND LanguageCode = N'{language}'
                    AND Value COLLATE Latin1_General_100_BIN2 = N'{from}'
                    AND DATALENGTH(Value) = DATALENGTH(N'{from}');
                """);
        }
    }
}
