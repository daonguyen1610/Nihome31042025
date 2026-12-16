using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace nihomebackend.Migrations
{
    /// <inheritdoc />
    public partial class AddEquipmentManagement : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "EquipmentReminderDays",
                table: "site_settings",
                type: "int",
                nullable: false,
                defaultValue: 7);

            migrationBuilder.CreateTable(
                name: "equipment_items",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Code = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Kind = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    SerialNumber = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    PurchasedOn = table.Column<DateOnly>(type: "date", nullable: true),
                    Condition = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    CurrentProjectId = table.Column<int>(type: "int", nullable: true),
                    HolderUserId = table.Column<int>(type: "int", nullable: false),
                    ServiceCycleMonths = table.Column<int>(type: "int", nullable: true),
                    NextServiceDueOn = table.Column<DateOnly>(type: "date", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedByUserId = table.Column<int>(type: "int", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_equipment_items", x => x.Id);
                    table.ForeignKey(
                        name: "FK_equipment_items_operational_projects_CurrentProjectId",
                        column: x => x.CurrentProjectId,
                        principalTable: "operational_projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_equipment_items_users_CreatedByUserId",
                        column: x => x.CreatedByUserId,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_equipment_items_users_HolderUserId",
                        column: x => x.HolderUserId,
                        principalTable: "users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "equipment_reminders",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    EquipmentId = table.Column<int>(type: "int", nullable: false),
                    DueOn = table.Column<DateOnly>(type: "date", nullable: false),
                    Kind = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    SentAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_equipment_reminders", x => x.Id);
                    table.ForeignKey(
                        name: "FK_equipment_reminders_equipment_items_EquipmentId",
                        column: x => x.EquipmentId,
                        principalTable: "equipment_items",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "equipment_service_requests",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    EquipmentId = table.Column<int>(type: "int", nullable: false),
                    Kind = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Description = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    RequestedByUserId = table.Column<int>(type: "int", nullable: false),
                    RequestedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    HandlerUserId = table.Column<int>(type: "int", nullable: true),
                    AcceptedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ConditionAfter = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    CompletedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CancelledAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_equipment_service_requests", x => x.Id);
                    table.ForeignKey(
                        name: "FK_equipment_service_requests_equipment_items_EquipmentId",
                        column: x => x.EquipmentId,
                        principalTable: "equipment_items",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_equipment_service_requests_users_HandlerUserId",
                        column: x => x.HandlerUserId,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_equipment_service_requests_users_RequestedByUserId",
                        column: x => x.RequestedByUserId,
                        principalTable: "users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "equipment_transfers",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    EquipmentId = table.Column<int>(type: "int", nullable: false),
                    FromProjectId = table.Column<int>(type: "int", nullable: true),
                    ToProjectId = table.Column<int>(type: "int", nullable: true),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Note = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    CreatedByUserId = table.Column<int>(type: "int", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ConfirmerUserId = table.Column<int>(type: "int", nullable: false),
                    ConditionOnReceipt = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    ConfirmedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CancelledAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_equipment_transfers", x => x.Id);
                    table.ForeignKey(
                        name: "FK_equipment_transfers_equipment_items_EquipmentId",
                        column: x => x.EquipmentId,
                        principalTable: "equipment_items",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_equipment_transfers_operational_projects_FromProjectId",
                        column: x => x.FromProjectId,
                        principalTable: "operational_projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_equipment_transfers_operational_projects_ToProjectId",
                        column: x => x.ToProjectId,
                        principalTable: "operational_projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_equipment_transfers_users_ConfirmerUserId",
                        column: x => x.ConfirmerUserId,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_equipment_transfers_users_CreatedByUserId",
                        column: x => x.CreatedByUserId,
                        principalTable: "users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "equipment_service_logs",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    EquipmentId = table.Column<int>(type: "int", nullable: false),
                    Kind = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    DoneOn = table.Column<DateOnly>(type: "date", nullable: false),
                    Note = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    RecordedByUserId = table.Column<int>(type: "int", nullable: false),
                    RecordedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    RequestId = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_equipment_service_logs", x => x.Id);
                    table.ForeignKey(
                        name: "FK_equipment_service_logs_equipment_items_EquipmentId",
                        column: x => x.EquipmentId,
                        principalTable: "equipment_items",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_equipment_service_logs_equipment_service_requests_RequestId",
                        column: x => x.RequestId,
                        principalTable: "equipment_service_requests",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_equipment_service_logs_users_RecordedByUserId",
                        column: x => x.RecordedByUserId,
                        principalTable: "users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateIndex(
                name: "IX_equipment_items_Code",
                table: "equipment_items",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_equipment_items_CreatedByUserId",
                table: "equipment_items",
                column: "CreatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_equipment_items_CurrentProjectId_Status",
                table: "equipment_items",
                columns: new[] { "CurrentProjectId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_equipment_items_HolderUserId",
                table: "equipment_items",
                column: "HolderUserId");

            migrationBuilder.CreateIndex(
                name: "IX_equipment_items_NextServiceDueOn",
                table: "equipment_items",
                column: "NextServiceDueOn");

            migrationBuilder.CreateIndex(
                name: "IX_equipment_reminders_EquipmentId_DueOn_Kind",
                table: "equipment_reminders",
                columns: new[] { "EquipmentId", "DueOn", "Kind" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_equipment_service_logs_EquipmentId_DoneOn",
                table: "equipment_service_logs",
                columns: new[] { "EquipmentId", "DoneOn" });

            migrationBuilder.CreateIndex(
                name: "IX_equipment_service_logs_RecordedByUserId",
                table: "equipment_service_logs",
                column: "RecordedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_equipment_service_logs_RequestId",
                table: "equipment_service_logs",
                column: "RequestId");

            migrationBuilder.CreateIndex(
                name: "IX_equipment_service_requests_EquipmentId",
                table: "equipment_service_requests",
                column: "EquipmentId",
                unique: true,
                filter: "[Status] IN ('Open', 'InProgress')");

            migrationBuilder.CreateIndex(
                name: "IX_equipment_service_requests_EquipmentId_RequestedAt",
                table: "equipment_service_requests",
                columns: new[] { "EquipmentId", "RequestedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_equipment_service_requests_HandlerUserId",
                table: "equipment_service_requests",
                column: "HandlerUserId");

            migrationBuilder.CreateIndex(
                name: "IX_equipment_service_requests_RequestedByUserId",
                table: "equipment_service_requests",
                column: "RequestedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_equipment_service_requests_Status_Kind",
                table: "equipment_service_requests",
                columns: new[] { "Status", "Kind" });

            migrationBuilder.CreateIndex(
                name: "IX_equipment_transfers_ConfirmerUserId_Status",
                table: "equipment_transfers",
                columns: new[] { "ConfirmerUserId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_equipment_transfers_CreatedByUserId",
                table: "equipment_transfers",
                column: "CreatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_equipment_transfers_EquipmentId",
                table: "equipment_transfers",
                column: "EquipmentId",
                unique: true,
                filter: "[Status] = 'Pending'");

            migrationBuilder.CreateIndex(
                name: "IX_equipment_transfers_EquipmentId_CreatedAt",
                table: "equipment_transfers",
                columns: new[] { "EquipmentId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_equipment_transfers_FromProjectId",
                table: "equipment_transfers",
                column: "FromProjectId");

            migrationBuilder.CreateIndex(
                name: "IX_equipment_transfers_ToProjectId",
                table: "equipment_transfers",
                column: "ToProjectId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "equipment_reminders");

            migrationBuilder.DropTable(
                name: "equipment_service_logs");

            migrationBuilder.DropTable(
                name: "equipment_transfers");

            migrationBuilder.DropTable(
                name: "equipment_service_requests");

            migrationBuilder.DropTable(
                name: "equipment_items");

            migrationBuilder.DropColumn(
                name: "EquipmentReminderDays",
                table: "site_settings");
        }
    }
}
