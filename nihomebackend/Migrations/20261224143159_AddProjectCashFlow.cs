using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NihomeBackend.Migrations
{
    /// <inheritdoc />
    public partial class AddProjectCashFlow : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_payment_requests_VendorId_SupplierInvoiceNumber",
                table: "payment_requests");

            migrationBuilder.AddColumn<DateTime>(
                name: "CashReceiptsBackfilledAt",
                table: "site_settings",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ExchangeRateToVnd",
                table: "payment_requests",
                type: "decimal(18,6)",
                precision: 18,
                scale: 6,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ReversalReason",
                table: "payment_requests",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ReversedAt",
                table: "payment_requests",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ReversedByUserId",
                table: "payment_requests",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "ReversedOn",
                table: "payment_requests",
                type: "date",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "contract_receipts",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ContractPaymentMilestoneId = table.Column<int>(type: "int", nullable: false),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Currency = table.Column<string>(type: "nvarchar(3)", maxLength: 3, nullable: false),
                    ExchangeRateToVnd = table.Column<decimal>(type: "decimal(18,6)", precision: 18, scale: 6, nullable: false),
                    ReceivedOn = table.Column<DateOnly>(type: "date", nullable: false),
                    Reference = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Note = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    IsUnverified = table.Column<bool>(type: "bit", nullable: false),
                    RecordedByUserId = table.Column<int>(type: "int", nullable: true),
                    RecordedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    VerifiedByUserId = table.Column<int>(type: "int", nullable: true),
                    VerifiedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ReversedOn = table.Column<DateOnly>(type: "date", nullable: true),
                    ReversedByUserId = table.Column<int>(type: "int", nullable: true),
                    ReversedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ReversalReason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_contract_receipts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_contract_receipts_contract_payment_milestones_ContractPaymentMilestoneId",
                        column: x => x.ContractPaymentMilestoneId,
                        principalTable: "contract_payment_milestones",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_contract_receipts_users_RecordedByUserId",
                        column: x => x.RecordedByUserId,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_contract_receipts_users_ReversedByUserId",
                        column: x => x.ReversedByUserId,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_contract_receipts_users_VerifiedByUserId",
                        column: x => x.VerifiedByUserId,
                        principalTable: "users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "project_cash_openings",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    OperationalProjectId = table.Column<int>(type: "int", nullable: false),
                    BalanceDate = table.Column<DateOnly>(type: "date", nullable: false),
                    AmountVnd = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Note = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    RecordedByUserId = table.Column<int>(type: "int", nullable: false),
                    RecordedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_project_cash_openings", x => x.Id);
                    table.ForeignKey(
                        name: "FK_project_cash_openings_operational_projects_OperationalProjectId",
                        column: x => x.OperationalProjectId,
                        principalTable: "operational_projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_project_cash_openings_users_RecordedByUserId",
                        column: x => x.RecordedByUserId,
                        principalTable: "users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateIndex(
                name: "IX_payment_requests_ReversedByUserId",
                table: "payment_requests",
                column: "ReversedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_payment_requests_VendorId_SupplierInvoiceNumber",
                table: "payment_requests",
                columns: new[] { "VendorId", "SupplierInvoiceNumber" },
                unique: true,
                filter: "[Status] <> 'Reversed'");

            migrationBuilder.CreateIndex(
                name: "IX_contract_receipts_ContractPaymentMilestoneId",
                table: "contract_receipts",
                column: "ContractPaymentMilestoneId");

            migrationBuilder.CreateIndex(
                name: "IX_contract_receipts_RecordedByUserId",
                table: "contract_receipts",
                column: "RecordedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_contract_receipts_ReversedByUserId",
                table: "contract_receipts",
                column: "ReversedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_contract_receipts_VerifiedByUserId",
                table: "contract_receipts",
                column: "VerifiedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_project_cash_openings_OperationalProjectId",
                table: "project_cash_openings",
                column: "OperationalProjectId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_project_cash_openings_RecordedByUserId",
                table: "project_cash_openings",
                column: "RecordedByUserId");

            migrationBuilder.AddForeignKey(
                name: "FK_payment_requests_users_ReversedByUserId",
                table: "payment_requests",
                column: "ReversedByUserId",
                principalTable: "users",
                principalColumn: "Id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_payment_requests_users_ReversedByUserId",
                table: "payment_requests");

            migrationBuilder.DropTable(
                name: "contract_receipts");

            migrationBuilder.DropTable(
                name: "project_cash_openings");

            migrationBuilder.DropIndex(
                name: "IX_payment_requests_ReversedByUserId",
                table: "payment_requests");

            migrationBuilder.DropIndex(
                name: "IX_payment_requests_VendorId_SupplierInvoiceNumber",
                table: "payment_requests");

            migrationBuilder.DropColumn(
                name: "CashReceiptsBackfilledAt",
                table: "site_settings");

            migrationBuilder.DropColumn(
                name: "ExchangeRateToVnd",
                table: "payment_requests");

            migrationBuilder.DropColumn(
                name: "ReversalReason",
                table: "payment_requests");

            migrationBuilder.DropColumn(
                name: "ReversedAt",
                table: "payment_requests");

            migrationBuilder.DropColumn(
                name: "ReversedByUserId",
                table: "payment_requests");

            migrationBuilder.DropColumn(
                name: "ReversedOn",
                table: "payment_requests");

            migrationBuilder.CreateIndex(
                name: "IX_payment_requests_VendorId_SupplierInvoiceNumber",
                table: "payment_requests",
                columns: new[] { "VendorId", "SupplierInvoiceNumber" },
                unique: true);
        }
    }
}
