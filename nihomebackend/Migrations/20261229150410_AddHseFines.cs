using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace nihomebackend.Migrations
{
    /// <inheritdoc />
    public partial class AddHseFines : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "FineDeduction",
                table: "payment_requests",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "FineReductionReason",
                table: "payment_requests",
                type: "nvarchar(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "hse_fines",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    HseViolationId = table.Column<int>(type: "int", nullable: false),
                    ContractId = table.Column<int>(type: "int", nullable: false),
                    VendorId = table.Column<int>(type: "int", nullable: false),
                    Currency = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                    PenaltyClause = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: false),
                    DeductionClause = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: false),
                    MaximumAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    EvidenceDocumentId = table.Column<long>(type: "bigint", nullable: false),
                    ProposedByUserId = table.Column<int>(type: "int", nullable: false),
                    Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    ApproverUserId = table.Column<int>(type: "int", nullable: true),
                    ApprovalRule = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    StepName = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    SubmittedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ApprovedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    NotifiedOn = table.Column<DateOnly>(type: "date", nullable: true),
                    ReplyDueOn = table.Column<DateOnly>(type: "date", nullable: true),
                    ConsentDocumentId = table.Column<long>(type: "bigint", nullable: true),
                    ResolvedAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
                    DisputeRound = table.Column<int>(type: "int", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_hse_fines", x => x.Id);
                    table.ForeignKey(
                        name: "FK_hse_fines_contracts_ContractId",
                        column: x => x.ContractId,
                        principalTable: "contracts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_hse_fines_hse_violations_HseViolationId",
                        column: x => x.HseViolationId,
                        principalTable: "hse_violations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_hse_fines_users_ApproverUserId",
                        column: x => x.ApproverUserId,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_hse_fines_users_ProposedByUserId",
                        column: x => x.ProposedByUserId,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "hse_fine_events",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    HseFineId = table.Column<int>(type: "int", nullable: false),
                    Action = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    UserId = table.Column<int>(type: "int", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    DocumentId = table.Column<long>(type: "bigint", nullable: true),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
                    PaymentRequestId = table.Column<int>(type: "int", nullable: true),
                    RevisionNumber = table.Column<int>(type: "int", nullable: true),
                    DisputeRound = table.Column<int>(type: "int", nullable: false),
                    PaymentAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_hse_fine_events", x => x.Id);
                    table.ForeignKey(
                        name: "FK_hse_fine_events_hse_fines_HseFineId",
                        column: x => x.HseFineId,
                        principalTable: "hse_fines",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_hse_fine_events_payment_requests_PaymentRequestId",
                        column: x => x.PaymentRequestId,
                        principalTable: "payment_requests",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_hse_fine_events_project_documents_DocumentId",
                        column: x => x.DocumentId,
                        principalTable: "project_documents",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_hse_fine_events_users_UserId",
                        column: x => x.UserId,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_hse_fine_events_DocumentId",
                table: "hse_fine_events",
                column: "DocumentId");

            migrationBuilder.CreateIndex(
                name: "IX_hse_fine_events_HseFineId",
                table: "hse_fine_events",
                column: "HseFineId");

            migrationBuilder.CreateIndex(
                name: "IX_hse_fine_events_PaymentRequestId_RevisionNumber_HseFineId",
                table: "hse_fine_events",
                columns: new[] { "PaymentRequestId", "RevisionNumber", "HseFineId" },
                unique: true,
                filter: "[PaymentRequestId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_hse_fine_events_UserId",
                table: "hse_fine_events",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_hse_fines_ApproverUserId",
                table: "hse_fines",
                column: "ApproverUserId");

            migrationBuilder.CreateIndex(
                name: "IX_hse_fines_ContractId_Status_ApprovedAt",
                table: "hse_fines",
                columns: new[] { "ContractId", "Status", "ApprovedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_hse_fines_HseViolationId",
                table: "hse_fines",
                column: "HseViolationId");

            migrationBuilder.CreateIndex(
                name: "IX_hse_fines_ProposedByUserId",
                table: "hse_fines",
                column: "ProposedByUserId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "hse_fine_events");

            migrationBuilder.DropTable(
                name: "hse_fines");

            migrationBuilder.DropColumn(
                name: "FineDeduction",
                table: "payment_requests");

            migrationBuilder.DropColumn(
                name: "FineReductionReason",
                table: "payment_requests");
        }
    }
}
