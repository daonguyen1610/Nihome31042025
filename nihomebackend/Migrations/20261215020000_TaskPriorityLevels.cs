using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using NihomeBackend.Data;

#nullable disable

namespace nihomebackend.Migrations;

/// <summary>
/// Four priority levels for department, design and construction tasks. A department task that was
/// marked as priority becomes High; every other task is Medium. Each later change is kept with its reason.
/// </summary>
[DbContext(typeof(AppDbContext))]
[Migration("20261215020000_TaskPriorityLevels")]
public partial class TaskPriorityLevels : Migration
{
    private static readonly string[] Tables = ["department_work_tasks", "design_schedule_tasks", "construction_tasks"];

    protected override void Up(MigrationBuilder migrationBuilder)
    {
        foreach (var table in Tables)
            migrationBuilder.AddColumn<string>(name: "Priority", table: table, type: "nvarchar(16)", maxLength: 16,
                nullable: false, defaultValue: "Medium");
        // EXEC: an idempotent script rerun must still compile after IsPriority is gone.
        migrationBuilder.Sql("EXEC(N'UPDATE department_work_tasks SET Priority = N''High'' WHERE IsPriority = 1;');");
        // The seeds no longer use these keys; seeding only inserts.
        migrationBuilder.Sql("""
            DELETE FROM translations WHERE [Key] IN (N'workPackages.priority.label', N'workPackages.priority.badge',
                N'myWork.priorityBadge', N'myWork.group.priorityHelp');
            """);
        migrationBuilder.DropColumn(name: "IsPriority", table: "department_work_tasks");
        migrationBuilder.CreateTable(
            name: "task_priority_changes",
            columns: table => new
            {
                Id = table.Column<long>(type: "bigint", nullable: false).Annotation("SqlServer:Identity", "1, 1"),
                Source = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                TaskId = table.Column<int>(type: "int", nullable: false),
                FromPriority = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                ToPriority = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                ChangedByUserId = table.Column<int>(type: "int", nullable: false),
                ChangedByName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                ChangedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
            },
            constraints: table => table.PrimaryKey("PK_task_priority_changes", change => change.Id));
        migrationBuilder.CreateIndex(
            name: "IX_task_priority_changes_Source_TaskId",
            table: "task_priority_changes",
            columns: ["Source", "TaskId"]);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(name: "IsPriority", table: "department_work_tasks", type: "bit",
            nullable: false, defaultValue: false);
        // The new column is only visible to a later batch.
        migrationBuilder.Sql(
            "EXEC(N'UPDATE department_work_tasks SET IsPriority = 1 WHERE Priority IN (N''High'', N''Urgent'');');");
        foreach (var table in Tables)
            migrationBuilder.DropColumn(name: "Priority", table: table);
        migrationBuilder.DropTable(name: "task_priority_changes");
    }
}
