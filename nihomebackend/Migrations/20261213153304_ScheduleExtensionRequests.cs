using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace nihomebackend.Migrations
{
    /// <inheritdoc />
    public partial class ScheduleExtensionRequests : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "ScheduleExtensionRequestId",
                table: "cm_schedule_baselines",
                type: "int",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "schedule_extension_requests",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    OperationalProjectId = table.Column<int>(type: "int", nullable: false),
                    Number = table.Column<int>(type: "int", nullable: false),
                    ConstructionTaskId = table.Column<int>(type: "int", nullable: false),
                    ExtraDays = table.Column<int>(type: "int", nullable: false),
                    Cause = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Explanation = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: false),
                    EvidenceDocumentIdsJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    RequestedByUserId = table.Column<int>(type: "int", nullable: false),
                    ApproverUserId = table.Column<int>(type: "int", nullable: true),
                    TaskPlannedEndAtSubmit = table.Column<DateOnly>(type: "date", nullable: true),
                    SubmittedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    DecidedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    DecisionNote = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_schedule_extension_requests", x => x.Id);
                    table.ForeignKey(
                        name: "FK_schedule_extension_requests_construction_tasks_ConstructionTaskId",
                        column: x => x.ConstructionTaskId,
                        principalTable: "construction_tasks",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_schedule_extension_requests_operational_projects_OperationalProjectId",
                        column: x => x.OperationalProjectId,
                        principalTable: "operational_projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_schedule_extension_requests_users_ApproverUserId",
                        column: x => x.ApproverUserId,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_schedule_extension_requests_users_RequestedByUserId",
                        column: x => x.RequestedByUserId,
                        principalTable: "users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateIndex(
                name: "IX_cm_schedule_baselines_ScheduleExtensionRequestId",
                table: "cm_schedule_baselines",
                column: "ScheduleExtensionRequestId");

            migrationBuilder.CreateIndex(
                name: "IX_schedule_extension_requests_ApproverUserId",
                table: "schedule_extension_requests",
                column: "ApproverUserId");

            migrationBuilder.CreateIndex(
                name: "IX_schedule_extension_requests_ConstructionTaskId",
                table: "schedule_extension_requests",
                column: "ConstructionTaskId");

            migrationBuilder.CreateIndex(
                name: "IX_schedule_extension_requests_OperationalProjectId_Number",
                table: "schedule_extension_requests",
                columns: new[] { "OperationalProjectId", "Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_schedule_extension_requests_OperationalProjectId_Status",
                table: "schedule_extension_requests",
                columns: new[] { "OperationalProjectId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_schedule_extension_requests_RequestedByUserId",
                table: "schedule_extension_requests",
                column: "RequestedByUserId");

            migrationBuilder.AddForeignKey(
                name: "FK_cm_schedule_baselines_schedule_extension_requests_ScheduleExtensionRequestId",
                table: "cm_schedule_baselines",
                column: "ScheduleExtensionRequestId",
                principalTable: "schedule_extension_requests",
                principalColumn: "Id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_cm_schedule_baselines_schedule_extension_requests_ScheduleExtensionRequestId",
                table: "cm_schedule_baselines");

            migrationBuilder.DropTable(
                name: "schedule_extension_requests");

            migrationBuilder.DropIndex(
                name: "IX_cm_schedule_baselines_ScheduleExtensionRequestId",
                table: "cm_schedule_baselines");

            migrationBuilder.DropColumn(
                name: "ScheduleExtensionRequestId",
                table: "cm_schedule_baselines");
        }
    }
}
