using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace nihomebackend.Migrations
{
    /// <inheritdoc />
    public partial class AddWorkTaskOverdueReminders : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "WorkTaskOverdueReminderIntervalDays",
                table: "site_settings",
                type: "int",
                nullable: false,
                // The existing settings row reminds every day, the default of QT-08 step 6.
                defaultValue: 1);

            migrationBuilder.CreateTable(
                name: "work_task_overdue_reminders",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    WorkTaskId = table.Column<int>(type: "int", nullable: false),
                    PlannedEnd = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Sequence = table.Column<int>(type: "int", nullable: false),
                    SentOn = table.Column<DateOnly>(type: "date", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_work_task_overdue_reminders", x => x.Id);
                    table.ForeignKey(
                        name: "FK_work_task_overdue_reminders_department_work_tasks_WorkTaskId",
                        column: x => x.WorkTaskId,
                        principalTable: "department_work_tasks",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_work_task_overdue_reminders_WorkTaskId_PlannedEnd_Sequence",
                table: "work_task_overdue_reminders",
                columns: new[] { "WorkTaskId", "PlannedEnd", "Sequence" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "work_task_overdue_reminders");

            migrationBuilder.DropColumn(
                name: "WorkTaskOverdueReminderIntervalDays",
                table: "site_settings");
        }
    }
}
