using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NihomeBackend.Migrations
{
    /// <inheritdoc />
    public partial class AddHrRequests : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "hr_requests",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Code = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Type = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    RequesterUserId = table.Column<int>(type: "int", nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: false),
                    StepsJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    CurrentStepIndex = table.Column<int>(type: "int", nullable: false),
                    CurrentApproverUserId = table.Column<int>(type: "int", nullable: true),
                    LeaveFrom = table.Column<DateOnly>(type: "date", nullable: true),
                    LeaveTo = table.Column<DateOnly>(type: "date", nullable: true),
                    LastWorkingDate = table.Column<DateOnly>(type: "date", nullable: true),
                    HandoverUserId = table.Column<int>(type: "int", nullable: true),
                    Position = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    Quantity = table.Column<int>(type: "int", nullable: true),
                    RecruitReason = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    WorkingTime = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    NeededBy = table.Column<DateOnly>(type: "date", nullable: true),
                    Requirements = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: true),
                    DepartmentRoleGroupId = table.Column<int>(type: "int", nullable: true),
                    DecisionNumber = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    DecisionDate = table.Column<DateOnly>(type: "date", nullable: true),
                    DecisionRecordedByUserId = table.Column<int>(type: "int", nullable: true),
                    AccessLockedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    DriveRemovedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    DriveRemovedByUserId = table.Column<int>(type: "int", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    SubmittedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    DecidedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_hr_requests", x => x.Id);
                    table.ForeignKey(
                        name: "FK_hr_requests_role_groups_DepartmentRoleGroupId",
                        column: x => x.DepartmentRoleGroupId,
                        principalTable: "role_groups",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_hr_requests_users_CurrentApproverUserId",
                        column: x => x.CurrentApproverUserId,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_hr_requests_users_DecisionRecordedByUserId",
                        column: x => x.DecisionRecordedByUserId,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_hr_requests_users_DriveRemovedByUserId",
                        column: x => x.DriveRemovedByUserId,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_hr_requests_users_HandoverUserId",
                        column: x => x.HandoverUserId,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_hr_requests_users_RequesterUserId",
                        column: x => x.RequesterUserId,
                        principalTable: "users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "hr_request_events",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    HrRequestId = table.Column<int>(type: "int", nullable: false),
                    Action = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    ActorUserId = table.Column<int>(type: "int", nullable: true),
                    OnBehalfOfUserId = table.Column<int>(type: "int", nullable: true),
                    Note = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    At = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_hr_request_events", x => x.Id);
                    table.ForeignKey(
                        name: "FK_hr_request_events_hr_requests_HrRequestId",
                        column: x => x.HrRequestId,
                        principalTable: "hr_requests",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_hr_request_events_users_ActorUserId",
                        column: x => x.ActorUserId,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_hr_request_events_users_OnBehalfOfUserId",
                        column: x => x.OnBehalfOfUserId,
                        principalTable: "users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateIndex(
                name: "IX_hr_request_events_ActorUserId",
                table: "hr_request_events",
                column: "ActorUserId");

            migrationBuilder.CreateIndex(
                name: "IX_hr_request_events_HrRequestId",
                table: "hr_request_events",
                column: "HrRequestId");

            migrationBuilder.CreateIndex(
                name: "IX_hr_request_events_OnBehalfOfUserId",
                table: "hr_request_events",
                column: "OnBehalfOfUserId");

            migrationBuilder.CreateIndex(
                name: "IX_hr_requests_Code",
                table: "hr_requests",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_hr_requests_CurrentApproverUserId_Status",
                table: "hr_requests",
                columns: new[] { "CurrentApproverUserId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_hr_requests_DecisionRecordedByUserId",
                table: "hr_requests",
                column: "DecisionRecordedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_hr_requests_DepartmentRoleGroupId",
                table: "hr_requests",
                column: "DepartmentRoleGroupId");

            migrationBuilder.CreateIndex(
                name: "IX_hr_requests_DriveRemovedByUserId",
                table: "hr_requests",
                column: "DriveRemovedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_hr_requests_HandoverUserId",
                table: "hr_requests",
                column: "HandoverUserId");

            migrationBuilder.CreateIndex(
                name: "IX_hr_requests_RequesterUserId_Type_Status",
                table: "hr_requests",
                columns: new[] { "RequesterUserId", "Type", "Status" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "hr_request_events");

            migrationBuilder.DropTable(
                name: "hr_requests");
        }
    }
}
