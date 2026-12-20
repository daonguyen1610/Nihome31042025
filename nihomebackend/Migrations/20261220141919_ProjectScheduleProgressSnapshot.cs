using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace nihomebackend.Migrations
{
    /// <inheritdoc />
    public partial class ProjectScheduleProgressSnapshot : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "project_schedule_progress_snapshots",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    OperationalProjectId = table.Column<int>(type: "int", nullable: false),
                    RevisionId = table.Column<int>(type: "int", nullable: false),
                    ProjectManagerUserId = table.Column<int>(type: "int", nullable: true),
                    AsOfDate = table.Column<DateOnly>(type: "date", nullable: false),
                    PlanPercent = table.Column<decimal>(type: "decimal(28,20)", precision: 28, scale: 20, nullable: false),
                    ActualPercent = table.Column<decimal>(type: "decimal(28,20)", precision: 28, scale: 20, nullable: false),
                    DelayPercent = table.Column<decimal>(type: "decimal(28,20)", precision: 28, scale: 20, nullable: false),
                    ThresholdPercent = table.Column<decimal>(type: "decimal(9,4)", precision: 9, scale: 4, nullable: false),
                    IsDelayed = table.Column<bool>(type: "bit", nullable: false),
                    LeafCount = table.Column<int>(type: "int", nullable: false),
                    LinkedLeafCount = table.Column<int>(type: "int", nullable: false),
                    CapturedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_project_schedule_progress_snapshots", x => x.Id);
                    table.ForeignKey(
                        name: "FK_project_schedule_progress_snapshots_operational_projects_OperationalProjectId",
                        column: x => x.OperationalProjectId,
                        principalTable: "operational_projects",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_project_schedule_progress_snapshots_project_schedule_revisions_RevisionId",
                        column: x => x.RevisionId,
                        principalTable: "project_schedule_revisions",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateIndex(
                name: "IX_project_schedule_progress_snapshots_OperationalProjectId_AsOfDate",
                table: "project_schedule_progress_snapshots",
                columns: new[] { "OperationalProjectId", "AsOfDate" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_project_schedule_progress_snapshots_ProjectManagerUserId_AsOfDate",
                table: "project_schedule_progress_snapshots",
                columns: new[] { "ProjectManagerUserId", "AsOfDate" });

            migrationBuilder.CreateIndex(
                name: "IX_project_schedule_progress_snapshots_RevisionId",
                table: "project_schedule_progress_snapshots",
                column: "RevisionId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "project_schedule_progress_snapshots");
        }
    }
}
