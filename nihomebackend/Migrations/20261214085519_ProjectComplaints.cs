using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace nihomebackend.Migrations
{
    /// <inheritdoc />
    public partial class ProjectComplaints : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "project_complaints",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    OperationalProjectId = table.Column<int>(type: "int", nullable: false),
                    Number = table.Column<int>(type: "int", nullable: false),
                    Kind = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Content = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: false),
                    ReceivedOn = table.Column<DateOnly>(type: "date", nullable: false),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    CreatedByUserId = table.Column<int>(type: "int", nullable: false),
                    AssigneeUserId = table.Column<int>(type: "int", nullable: true),
                    ResolutionMode = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    ResolutionNote = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: true),
                    CustomerConfirmationNote = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    CustomerConfirmedOn = table.Column<DateOnly>(type: "date", nullable: true),
                    IsJustified = table.Column<bool>(type: "bit", nullable: true),
                    ClosedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_project_complaints", x => x.Id);
                    table.ForeignKey(
                        name: "FK_project_complaints_operational_projects_OperationalProjectId",
                        column: x => x.OperationalProjectId,
                        principalTable: "operational_projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_project_complaints_users_AssigneeUserId",
                        column: x => x.AssigneeUserId,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_project_complaints_users_CreatedByUserId",
                        column: x => x.CreatedByUserId,
                        principalTable: "users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "project_complaint_events",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ComplaintId = table.Column<int>(type: "int", nullable: false),
                    FromStatus = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    ToStatus = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    ActorUserId = table.Column<int>(type: "int", nullable: false),
                    Note = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_project_complaint_events", x => x.Id);
                    table.ForeignKey(
                        name: "FK_project_complaint_events_project_complaints_ComplaintId",
                        column: x => x.ComplaintId,
                        principalTable: "project_complaints",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_project_complaint_events_users_ActorUserId",
                        column: x => x.ActorUserId,
                        principalTable: "users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "project_complaint_files",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ComplaintId = table.Column<int>(type: "int", nullable: false),
                    Kind = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Path = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    OriginalFileName = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: false),
                    ContentType = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    FileSize = table.Column<long>(type: "bigint", nullable: false),
                    UploadedByUserId = table.Column<int>(type: "int", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_project_complaint_files", x => x.Id);
                    table.ForeignKey(
                        name: "FK_project_complaint_files_project_complaints_ComplaintId",
                        column: x => x.ComplaintId,
                        principalTable: "project_complaints",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "project_complaint_improvements",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ComplaintId = table.Column<int>(type: "int", nullable: false),
                    OwnerUserId = table.Column<int>(type: "int", nullable: false),
                    Cause = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    Prevention = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    DoneAt = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_project_complaint_improvements", x => x.Id);
                    table.ForeignKey(
                        name: "FK_project_complaint_improvements_project_complaints_ComplaintId",
                        column: x => x.ComplaintId,
                        principalTable: "project_complaints",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_project_complaint_improvements_users_OwnerUserId",
                        column: x => x.OwnerUserId,
                        principalTable: "users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateIndex(
                name: "IX_project_complaint_events_ActorUserId",
                table: "project_complaint_events",
                column: "ActorUserId");

            migrationBuilder.CreateIndex(
                name: "IX_project_complaint_events_ComplaintId",
                table: "project_complaint_events",
                column: "ComplaintId");

            migrationBuilder.CreateIndex(
                name: "IX_project_complaint_files_ComplaintId",
                table: "project_complaint_files",
                column: "ComplaintId");

            migrationBuilder.CreateIndex(
                name: "IX_project_complaint_improvements_ComplaintId",
                table: "project_complaint_improvements",
                column: "ComplaintId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_project_complaint_improvements_OwnerUserId",
                table: "project_complaint_improvements",
                column: "OwnerUserId");

            migrationBuilder.CreateIndex(
                name: "IX_project_complaints_AssigneeUserId",
                table: "project_complaints",
                column: "AssigneeUserId");

            migrationBuilder.CreateIndex(
                name: "IX_project_complaints_CreatedByUserId",
                table: "project_complaints",
                column: "CreatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_project_complaints_OperationalProjectId_Number",
                table: "project_complaints",
                columns: new[] { "OperationalProjectId", "Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_project_complaints_OperationalProjectId_Status",
                table: "project_complaints",
                columns: new[] { "OperationalProjectId", "Status" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "project_complaint_events");

            migrationBuilder.DropTable(
                name: "project_complaint_files");

            migrationBuilder.DropTable(
                name: "project_complaint_improvements");

            migrationBuilder.DropTable(
                name: "project_complaints");
        }
    }
}
