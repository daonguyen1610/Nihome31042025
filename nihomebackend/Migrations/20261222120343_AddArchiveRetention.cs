using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace nihomebackend.Migrations
{
    /// <inheritdoc />
    public partial class AddArchiveRetention : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_site_diaries_OperationalProjectId_DiaryDate",
                table: "site_diaries");

            migrationBuilder.DropIndex(
                name: "IX_department_work_tasks_Status_DisabledAt_DisabledRootTaskId",
                table: "department_work_tasks");

            migrationBuilder.DropCheckConstraint(
                name: "CK_department_work_tasks_disabled_metadata",
                table: "department_work_tasks");

            migrationBuilder.AddColumn<int>(
                name: "ArchiveRetentionDays",
                table: "site_settings",
                type: "int",
                nullable: false,
                defaultValue: 30);

            migrationBuilder.AddColumn<string>(
                name: "ArchiveReason",
                table: "site_diaries",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ArchivedAt",
                table: "site_diaries",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ArchivedByUserId",
                table: "site_diaries",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "RestoreUntil",
                table: "site_diaries",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "RestoreUntil",
                table: "department_work_tasks",
                type: "datetime2",
                nullable: true);

            // Tasks disabled before the setting existed keep the 30 days they were promised.
            migrationBuilder.Sql(
                "UPDATE [department_work_tasks] SET [RestoreUntil] = DATEADD(day, 30, [DisabledAt]) WHERE [DisabledAt] IS NOT NULL;");
            // The seeder never overwrites a translation: fix only the text nobody edited.
            migrationBuilder.Sql(
                "UPDATE [translations] SET [Value] = N'Tạo/chỉnh sửa nhật ký và gửi duyệt.' " +
                "WHERE [Key] = 'rbac.perm.construction.diary.manage.description' AND [LanguageCode] = 'vi' " +
                "AND [Value] = N'Tạo/chỉnh sửa nhật ký, gửi duyệt và xoá bản ghi ở trạng thái Nháp.';");
            migrationBuilder.Sql(
                "UPDATE [translations] SET [Value] = N'Create / edit diaries and submit them for confirmation.' " +
                "WHERE [Key] = 'rbac.perm.construction.diary.manage.description' AND [LanguageCode] = 'en' " +
                "AND [Value] = N'Create / edit diaries, submit them for confirmation and delete Draft rows.';");
            migrationBuilder.Sql(
                "UPDATE [translations] SET [Value] = N'创建/编辑日志并提交确认。' " +
                "WHERE [Key] = 'rbac.perm.construction.diary.manage.description' AND [LanguageCode] = 'zh' " +
                "AND [Value] = N'创建/编辑日志、提交确认并删除草稿条目。';");
            migrationBuilder.Sql(
                "UPDATE [translations] SET [Value] = N'日誌の作成・編集と確認提出を行います。' " +
                "WHERE [Key] = 'rbac.perm.construction.diary.manage.description' AND [LanguageCode] = 'ja' " +
                "AND [Value] = N'日誌の作成・編集、確認提出、下書きの削除を行います。';");

            migrationBuilder.Sql(
                "UPDATE [translations] SET [Value] = N'Xác nhận nhật ký đã nộp làm căn cứ cho báo cáo tuần / tháng, hoặc mở lại về Nháp khi cần chỉnh sửa. Cũng cần quyền này để lưu trữ hoặc khôi phục nhật ký đã gửi hoặc đã xác nhận.' " +
                "WHERE [Key] = 'rbac.perm.construction.diary.confirm.description' AND [LanguageCode] = 'vi' " +
                "AND [Value] = N'Xác nhận nhật ký đã nộp làm căn cứ cho báo cáo tuần / tháng, hoặc mở lại về Nháp khi cần chỉnh sửa.';");
            migrationBuilder.Sql(
                "UPDATE [translations] SET [Value] = N'Confirm a submitted diary as the source of truth for weekly / monthly reports, or reopen it to Draft for further edits. Also needed to archive or restore a submitted or confirmed diary.' " +
                "WHERE [Key] = 'rbac.perm.construction.diary.confirm.description' AND [LanguageCode] = 'en' " +
                "AND [Value] = N'Confirm a submitted diary as the source of truth for weekly / monthly reports, or reopen it to Draft for further edits.';");
            migrationBuilder.Sql(
                "UPDATE [translations] SET [Value] = N'确认已提交的日志作为周/月报的基础，或将其重新打开为草稿以便编辑。归档或恢复已提交或已确认的日志也需要此权限。' " +
                "WHERE [Key] = 'rbac.perm.construction.diary.confirm.description' AND [LanguageCode] = 'zh' " +
                "AND [Value] = N'确认已提交的日志作为周/月报的基础，或将其重新打开为草稿以便编辑。';");
            migrationBuilder.Sql(
                "UPDATE [translations] SET [Value] = N'提出済み日誌を週次・月次レポートの根拠として確認するか、編集のため下書きに戻します。提出済み・確認済み日誌のアーカイブや復元にもこの権限が必要です。' " +
                "WHERE [Key] = 'rbac.perm.construction.diary.confirm.description' AND [LanguageCode] = 'ja' " +
                "AND [Value] = N'提出済み日誌を週次・月次レポートの根拠として確認するか、編集のため下書きに戻します。';");

            migrationBuilder.CreateIndex(
                name: "IX_site_diaries_ArchivedByUserId",
                table: "site_diaries",
                column: "ArchivedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_site_diaries_OperationalProjectId_DiaryDate",
                table: "site_diaries",
                columns: new[] { "OperationalProjectId", "DiaryDate" },
                unique: true,
                filter: "[ArchivedAt] IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_department_work_tasks_Status_RestoreUntil_DisabledRootTaskId",
                table: "department_work_tasks",
                columns: new[] { "Status", "RestoreUntil", "DisabledRootTaskId" });

            migrationBuilder.AddCheckConstraint(
                name: "CK_department_work_tasks_disabled_metadata",
                table: "department_work_tasks",
                sql: "([Status] = 'Disabled' AND [DisabledAt] IS NOT NULL AND [RestoreUntil] IS NOT NULL AND [DisabledByUserId] IS NOT NULL AND [DisabledRootTaskId] IS NOT NULL AND [StatusBeforeDisabled] IS NOT NULL) OR ([Status] <> 'Disabled' AND [DisabledAt] IS NULL AND [RestoreUntil] IS NULL AND [DisabledByUserId] IS NULL AND [DisabledRootTaskId] IS NULL AND [StatusBeforeDisabled] IS NULL)");

            migrationBuilder.AddForeignKey(
                name: "FK_site_diaries_users_ArchivedByUserId",
                table: "site_diaries",
                column: "ArchivedByUserId",
                principalTable: "users",
                principalColumn: "Id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Rolling back would make archived diaries look active again. Restore or delete them first.
            migrationBuilder.Sql(
                "IF EXISTS (SELECT 1 FROM [site_diaries] WHERE [ArchivedAt] IS NOT NULL) " +
                "THROW 51000, 'Archived site diaries exist. Restore or delete them before rolling back.', 1;");
            // The older code always uses 30 days, which would cut a longer deadline or revive a shorter one.
            migrationBuilder.Sql(
                "IF EXISTS (SELECT 1 FROM [department_work_tasks] WHERE [RestoreUntil] <> DATEADD(day, 30, [DisabledAt])) " +
                "THROW 51000, 'Disabled tasks have a deadline other than 30 days. Restore or purge them before rolling back.', 1;");

            migrationBuilder.DropForeignKey(
                name: "FK_site_diaries_users_ArchivedByUserId",
                table: "site_diaries");

            migrationBuilder.DropIndex(
                name: "IX_site_diaries_ArchivedByUserId",
                table: "site_diaries");

            migrationBuilder.DropIndex(
                name: "IX_site_diaries_OperationalProjectId_DiaryDate",
                table: "site_diaries");

            migrationBuilder.DropIndex(
                name: "IX_department_work_tasks_Status_RestoreUntil_DisabledRootTaskId",
                table: "department_work_tasks");

            migrationBuilder.DropCheckConstraint(
                name: "CK_department_work_tasks_disabled_metadata",
                table: "department_work_tasks");

            migrationBuilder.DropColumn(
                name: "ArchiveRetentionDays",
                table: "site_settings");

            migrationBuilder.DropColumn(
                name: "ArchiveReason",
                table: "site_diaries");

            migrationBuilder.DropColumn(
                name: "ArchivedAt",
                table: "site_diaries");

            migrationBuilder.DropColumn(
                name: "ArchivedByUserId",
                table: "site_diaries");

            migrationBuilder.DropColumn(
                name: "RestoreUntil",
                table: "site_diaries");

            migrationBuilder.DropColumn(
                name: "RestoreUntil",
                table: "department_work_tasks");

            migrationBuilder.CreateIndex(
                name: "IX_site_diaries_OperationalProjectId_DiaryDate",
                table: "site_diaries",
                columns: new[] { "OperationalProjectId", "DiaryDate" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_department_work_tasks_Status_DisabledAt_DisabledRootTaskId",
                table: "department_work_tasks",
                columns: new[] { "Status", "DisabledAt", "DisabledRootTaskId" });

            migrationBuilder.AddCheckConstraint(
                name: "CK_department_work_tasks_disabled_metadata",
                table: "department_work_tasks",
                sql: "([Status] = 'Disabled' AND [DisabledAt] IS NOT NULL AND [DisabledByUserId] IS NOT NULL AND [DisabledRootTaskId] IS NOT NULL AND [StatusBeforeDisabled] IS NOT NULL) OR ([Status] <> 'Disabled' AND [DisabledAt] IS NULL AND [DisabledByUserId] IS NULL AND [DisabledRootTaskId] IS NULL AND [StatusBeforeDisabled] IS NULL)");
        }
    }
}
