using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace nihomebackend.Migrations
{
    /// <inheritdoc />
    public partial class AddProjectMeetings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<TimeOnly>(
                name: "WeeklySummaryTime",
                table: "site_settings",
                type: "time",
                nullable: false,
                defaultValue: new TimeOnly(7, 0, 0));

            migrationBuilder.AddColumn<int>(
                name: "SourceMeetingConclusionId",
                table: "department_work_tasks",
                type: "int",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "project_meeting_minutes",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    OperationalProjectId = table.Column<int>(type: "int", nullable: false),
                    MeetingDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Title = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Attendees = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    Content = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedByUserId = table.Column<int>(type: "int", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedByUserId = table.Column<int>(type: "int", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_project_meeting_minutes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_project_meeting_minutes_operational_projects_OperationalProjectId",
                        column: x => x.OperationalProjectId,
                        principalTable: "operational_projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_project_meeting_minutes_users_CreatedByUserId",
                        column: x => x.CreatedByUserId,
                        principalTable: "users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "project_weekly_summary_sends",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    OperationalProjectId = table.Column<int>(type: "int", nullable: false),
                    UserId = table.Column<int>(type: "int", nullable: false),
                    WeekStart = table.Column<DateOnly>(type: "date", nullable: false),
                    SentAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_project_weekly_summary_sends", x => x.Id);
                    table.ForeignKey(
                        name: "FK_project_weekly_summary_sends_operational_projects_OperationalProjectId",
                        column: x => x.OperationalProjectId,
                        principalTable: "operational_projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "project_meeting_conclusions",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    MinuteId = table.Column<int>(type: "int", nullable: false),
                    SortOrder = table.Column<int>(type: "int", nullable: false),
                    Text = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_project_meeting_conclusions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_project_meeting_conclusions_project_meeting_minutes_MinuteId",
                        column: x => x.MinuteId,
                        principalTable: "project_meeting_minutes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "project_meeting_minute_history",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    MinuteId = table.Column<int>(type: "int", nullable: false),
                    SnapshotJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    ChangedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ChangedByUserId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_project_meeting_minute_history", x => x.Id);
                    table.ForeignKey(
                        name: "FK_project_meeting_minute_history_project_meeting_minutes_MinuteId",
                        column: x => x.MinuteId,
                        principalTable: "project_meeting_minutes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_project_meeting_minute_history_users_ChangedByUserId",
                        column: x => x.ChangedByUserId,
                        principalTable: "users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateIndex(
                name: "IX_department_work_tasks_SourceMeetingConclusionId",
                table: "department_work_tasks",
                column: "SourceMeetingConclusionId",
                unique: true,
                filter: "[SourceMeetingConclusionId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_project_meeting_conclusions_MinuteId",
                table: "project_meeting_conclusions",
                column: "MinuteId");

            migrationBuilder.CreateIndex(
                name: "IX_project_meeting_minute_history_ChangedByUserId",
                table: "project_meeting_minute_history",
                column: "ChangedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_project_meeting_minute_history_MinuteId",
                table: "project_meeting_minute_history",
                column: "MinuteId");

            migrationBuilder.CreateIndex(
                name: "IX_project_meeting_minutes_CreatedByUserId",
                table: "project_meeting_minutes",
                column: "CreatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_project_meeting_minutes_OperationalProjectId_MeetingDate",
                table: "project_meeting_minutes",
                columns: new[] { "OperationalProjectId", "MeetingDate" });

            migrationBuilder.CreateIndex(
                name: "IX_project_weekly_summary_sends_OperationalProjectId_UserId_WeekStart",
                table: "project_weekly_summary_sends",
                columns: new[] { "OperationalProjectId", "UserId", "WeekStart" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_department_work_tasks_project_meeting_conclusions_SourceMeetingConclusionId",
                table: "department_work_tasks",
                column: "SourceMeetingConclusionId",
                principalTable: "project_meeting_conclusions",
                principalColumn: "Id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_department_work_tasks_project_meeting_conclusions_SourceMeetingConclusionId",
                table: "department_work_tasks");

            migrationBuilder.DropTable(
                name: "project_meeting_conclusions");

            migrationBuilder.DropTable(
                name: "project_meeting_minute_history");

            migrationBuilder.DropTable(
                name: "project_weekly_summary_sends");

            migrationBuilder.DropTable(
                name: "project_meeting_minutes");

            migrationBuilder.DropIndex(
                name: "IX_department_work_tasks_SourceMeetingConclusionId",
                table: "department_work_tasks");

            migrationBuilder.DropColumn(
                name: "WeeklySummaryTime",
                table: "site_settings");

            migrationBuilder.DropColumn(
                name: "SourceMeetingConclusionId",
                table: "department_work_tasks");
        }
    }
}
