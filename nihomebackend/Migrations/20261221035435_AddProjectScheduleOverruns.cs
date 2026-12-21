using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace nihomebackend.Migrations
{
    /// <inheritdoc />
    public partial class AddProjectScheduleOverruns : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "PublishedFrameWarningsJson",
                table: "project_schedule_revisions",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "project_schedule_overruns",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    OperationalProjectId = table.Column<int>(type: "int", nullable: false),
                    Source = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    TaskId = table.Column<int>(type: "int", nullable: false),
                    NodeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RevisionVersion = table.Column<int>(type: "int", nullable: false),
                    WbsCode = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    ItemEnd = table.Column<DateOnly>(type: "date", nullable: false),
                    PreviousTaskEnd = table.Column<DateOnly>(type: "date", nullable: true),
                    TaskEnd = table.Column<DateOnly>(type: "date", nullable: false),
                    DaysOver = table.Column<int>(type: "int", nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    RecordedByUserId = table.Column<int>(type: "int", nullable: false),
                    RecordedByName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    RecordedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_project_schedule_overruns", x => x.Id);
                    table.ForeignKey(
                        name: "FK_project_schedule_overruns_operational_projects_OperationalProjectId",
                        column: x => x.OperationalProjectId,
                        principalTable: "operational_projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_project_schedule_overruns_OperationalProjectId_NodeId",
                table: "project_schedule_overruns",
                columns: new[] { "OperationalProjectId", "NodeId" });

            migrationBuilder.CreateIndex(
                name: "IX_project_schedule_overruns_Source_TaskId",
                table: "project_schedule_overruns",
                columns: new[] { "Source", "TaskId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "project_schedule_overruns");

            migrationBuilder.DropColumn(
                name: "PublishedFrameWarningsJson",
                table: "project_schedule_revisions");
        }
    }
}
