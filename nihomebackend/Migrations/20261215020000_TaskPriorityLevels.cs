using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using NihomeBackend.Data;

#nullable disable

namespace nihomebackend.Migrations;

/// <summary>
/// Four priority levels for department, design and construction tasks. A department task that was
/// marked as priority becomes High; every other task is Medium.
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
    }
}
