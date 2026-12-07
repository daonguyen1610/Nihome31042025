using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace nihomebackend.Migrations
{
    /// <inheritdoc />
    public partial class MoveConstructionWorkKeysToProject : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Read-only preflight, before any write: two dossiers of one Project may hold the same task code,
            // diary date or punch code. List each pair and stop; codes are never renamed or merged here.
            migrationBuilder.Sql(@"
                IF EXISTS (
                    SELECT N'task ' + CAST(OperationalProjectId AS nvarchar(20)) + N'/' + TaskCode AS Pair
                    FROM construction_tasks GROUP BY OperationalProjectId, TaskCode HAVING COUNT(*) > 1
                    UNION ALL
                    SELECT N'diary ' + CAST(OperationalProjectId AS nvarchar(20)) + N'/' + CONVERT(nvarchar(10), DiaryDate, 23)
                    FROM site_diaries GROUP BY OperationalProjectId, DiaryDate HAVING COUNT(*) > 1
                    UNION ALL
                    SELECT N'punch ' + CAST(OperationalProjectId AS nvarchar(20)) + N'/' + PunchCode
                    FROM punch_items GROUP BY OperationalProjectId, PunchCode HAVING COUNT(*) > 1
                )
                BEGIN
                    DECLARE @duplicates nvarchar(max) = (SELECT STRING_AGG(CAST(Pair AS nvarchar(max)), N', ') FROM (
                    SELECT N'task ' + CAST(OperationalProjectId AS nvarchar(20)) + N'/' + TaskCode AS Pair
                    FROM construction_tasks GROUP BY OperationalProjectId, TaskCode HAVING COUNT(*) > 1
                    UNION ALL
                    SELECT N'diary ' + CAST(OperationalProjectId AS nvarchar(20)) + N'/' + CONVERT(nvarchar(10), DiaryDate, 23)
                    FROM site_diaries GROUP BY OperationalProjectId, DiaryDate HAVING COUNT(*) > 1
                    UNION ALL
                    SELECT N'punch ' + CAST(OperationalProjectId AS nvarchar(20)) + N'/' + PunchCode
                    FROM punch_items GROUP BY OperationalProjectId, PunchCode HAVING COUNT(*) > 1
                    ) AS duplicate_pairs);
                    DECLARE @duplicateMessage nvarchar(2048) = N'Construction work keys migration blocked: codes used twice in one Project (kind ProjectId/code): '
                        + LEFT(@duplicates, 1800) + N'. Rename one record of each pair by hand, then run the migration again.';
                    THROW 51035, @duplicateMessage, 1;
                END");

            migrationBuilder.DropForeignKey(
                name: "FK_construction_tasks_design_projects_DesignProjectId",
                table: "construction_tasks");

            migrationBuilder.DropForeignKey(
                name: "FK_punch_items_design_projects_DesignProjectId",
                table: "punch_items");

            migrationBuilder.DropForeignKey(
                name: "FK_site_diaries_design_projects_DesignProjectId",
                table: "site_diaries");

            migrationBuilder.DropIndex(
                name: "IX_site_diaries_DesignProjectId_DiaryDate",
                table: "site_diaries");

            migrationBuilder.DropIndex(
                name: "IX_punch_items_DesignProjectId_PunchCode",
                table: "punch_items");

            migrationBuilder.DropIndex(
                name: "IX_construction_tasks_DesignProjectId_TaskCode",
                table: "construction_tasks");

            migrationBuilder.AlterColumn<int>(
                name: "DesignProjectId",
                table: "site_diaries",
                type: "int",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "int");

            migrationBuilder.AlterColumn<int>(
                name: "DesignProjectId",
                table: "punch_items",
                type: "int",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "int");

            migrationBuilder.AlterColumn<int>(
                name: "DesignProjectId",
                table: "construction_tasks",
                type: "int",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "int");

            migrationBuilder.CreateIndex(
                name: "IX_site_diaries_OperationalProjectId_DiaryDate",
                table: "site_diaries",
                columns: new[] { "OperationalProjectId", "DiaryDate" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_punch_items_OperationalProjectId_PunchCode",
                table: "punch_items",
                columns: new[] { "OperationalProjectId", "PunchCode" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_construction_tasks_OperationalProjectId_TaskCode",
                table: "construction_tasks",
                columns: new[] { "OperationalProjectId", "TaskCode" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_construction_tasks_design_projects_DesignProjectId",
                table: "construction_tasks",
                column: "DesignProjectId",
                principalTable: "design_projects",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_punch_items_design_projects_DesignProjectId",
                table: "punch_items",
                column: "DesignProjectId",
                principalTable: "design_projects",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_site_diaries_design_projects_DesignProjectId",
                table: "site_diaries",
                column: "DesignProjectId",
                principalTable: "design_projects",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Going back makes the source dossier required again; a record without one would be lost.
            migrationBuilder.Sql(@"
                IF EXISTS (SELECT 1 FROM construction_tasks WHERE DesignProjectId IS NULL)
                    OR EXISTS (SELECT 1 FROM site_diaries WHERE DesignProjectId IS NULL)
                    OR EXISTS (SELECT 1 FROM punch_items WHERE DesignProjectId IS NULL)
                    OR EXISTS (SELECT 1 FROM cm_schedule_baselines WHERE ItemsJson LIKE N'%""DesignProjectId"":null%')
                    THROW 51036, N'Construction work keys rollback blocked: some tasks, site diaries, punch items or CM schedule baselines have no source design dossier. Attach a dossier to each, or keep this migration.', 1;");

            migrationBuilder.DropForeignKey(
                name: "FK_construction_tasks_design_projects_DesignProjectId",
                table: "construction_tasks");

            migrationBuilder.DropForeignKey(
                name: "FK_punch_items_design_projects_DesignProjectId",
                table: "punch_items");

            migrationBuilder.DropForeignKey(
                name: "FK_site_diaries_design_projects_DesignProjectId",
                table: "site_diaries");

            migrationBuilder.DropIndex(
                name: "IX_site_diaries_OperationalProjectId_DiaryDate",
                table: "site_diaries");

            migrationBuilder.DropIndex(
                name: "IX_punch_items_OperationalProjectId_PunchCode",
                table: "punch_items");

            migrationBuilder.DropIndex(
                name: "IX_construction_tasks_OperationalProjectId_TaskCode",
                table: "construction_tasks");

            migrationBuilder.AlterColumn<int>(
                name: "DesignProjectId",
                table: "site_diaries",
                type: "int",
                nullable: false,
                defaultValue: 0,
                oldClrType: typeof(int),
                oldType: "int",
                oldNullable: true);

            migrationBuilder.AlterColumn<int>(
                name: "DesignProjectId",
                table: "punch_items",
                type: "int",
                nullable: false,
                defaultValue: 0,
                oldClrType: typeof(int),
                oldType: "int",
                oldNullable: true);

            migrationBuilder.AlterColumn<int>(
                name: "DesignProjectId",
                table: "construction_tasks",
                type: "int",
                nullable: false,
                defaultValue: 0,
                oldClrType: typeof(int),
                oldType: "int",
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_site_diaries_DesignProjectId_DiaryDate",
                table: "site_diaries",
                columns: new[] { "DesignProjectId", "DiaryDate" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_punch_items_DesignProjectId_PunchCode",
                table: "punch_items",
                columns: new[] { "DesignProjectId", "PunchCode" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_construction_tasks_DesignProjectId_TaskCode",
                table: "construction_tasks",
                columns: new[] { "DesignProjectId", "TaskCode" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_construction_tasks_design_projects_DesignProjectId",
                table: "construction_tasks",
                column: "DesignProjectId",
                principalTable: "design_projects",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_punch_items_design_projects_DesignProjectId",
                table: "punch_items",
                column: "DesignProjectId",
                principalTable: "design_projects",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_site_diaries_design_projects_DesignProjectId",
                table: "site_diaries",
                column: "DesignProjectId",
                principalTable: "design_projects",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }
    }
}
