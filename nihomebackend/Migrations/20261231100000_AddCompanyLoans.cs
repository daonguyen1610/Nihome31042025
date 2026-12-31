using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace nihomebackend.Migrations
{
    /// <inheritdoc />
    public partial class AddCompanyLoans : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "loan_contracts",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Number = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    NormalizedNumber = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Lender = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    NormalizedLender = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    SignedOn = table.Column<DateOnly>(type: "date", nullable: false),
                    Method = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Currency = table.Column<string>(type: "nvarchar(3)", maxLength: 3, nullable: false),
                    Purpose = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    ExpiresOn = table.Column<DateOnly>(type: "date", nullable: false),
                    InterestTerms = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    Collateral = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    Note = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    FollowerUserId = table.Column<int>(type: "int", nullable: true),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    SettledOn = table.Column<DateOnly>(type: "date", nullable: true),
                    CancelReason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedByUserId = table.Column<int>(type: "int", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedByUserId = table.Column<int>(type: "int", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_loan_contracts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_loan_contracts_users_CreatedByUserId",
                        column: x => x.CreatedByUserId,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_loan_contracts_users_FollowerUserId",
                        column: x => x.FollowerUserId,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_loan_contracts_users_UpdatedByUserId",
                        column: x => x.UpdatedByUserId,
                        principalTable: "users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "loan_drawdowns",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    LoanContractId = table.Column<int>(type: "int", nullable: false),
                    Number = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    NormalizedNumber = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    ReceivedOn = table.Column<DateOnly>(type: "date", nullable: false),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    MaturesOn = table.Column<DateOnly>(type: "date", nullable: false),
                    RateText = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    OpeningPrincipalPaid = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    OpeningNote = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    CancelledAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CancelReason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedByUserId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_loan_drawdowns", x => x.Id);
                    table.ForeignKey(
                        name: "FK_loan_drawdowns_loan_contracts_LoanContractId",
                        column: x => x.LoanContractId,
                        principalTable: "loan_contracts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_loan_drawdowns_users_CreatedByUserId",
                        column: x => x.CreatedByUserId,
                        principalTable: "users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "loan_histories",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    LoanContractId = table.Column<int>(type: "int", nullable: false),
                    Action = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    BeforeJson = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    AfterJson = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    ActorUserId = table.Column<int>(type: "int", nullable: false),
                    At = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_loan_histories", x => x.Id);
                    table.ForeignKey(
                        name: "FK_loan_histories_loan_contracts_LoanContractId",
                        column: x => x.LoanContractId,
                        principalTable: "loan_contracts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_loan_histories_users_ActorUserId",
                        column: x => x.ActorUserId,
                        principalTable: "users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "loan_files",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    LoanContractId = table.Column<int>(type: "int", nullable: false),
                    LoanDrawdownId = table.Column<int>(type: "int", nullable: true),
                    FileName = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: false),
                    Path = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    ContentType = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Size = table.Column<long>(type: "bigint", nullable: false),
                    RemovedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    RemovedByUserId = table.Column<int>(type: "int", nullable: true),
                    RemoveReason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedByUserId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_loan_files", x => x.Id);
                    table.ForeignKey(
                        name: "FK_loan_files_loan_contracts_LoanContractId",
                        column: x => x.LoanContractId,
                        principalTable: "loan_contracts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_loan_files_loan_drawdowns_LoanDrawdownId",
                        column: x => x.LoanDrawdownId,
                        principalTable: "loan_drawdowns",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_loan_files_users_CreatedByUserId",
                        column: x => x.CreatedByUserId,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_loan_files_users_RemovedByUserId",
                        column: x => x.RemovedByUserId,
                        principalTable: "users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "loan_repayments",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    LoanDrawdownId = table.Column<int>(type: "int", nullable: false),
                    PaidOn = table.Column<DateOnly>(type: "date", nullable: false),
                    Principal = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Interest = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    BankReference = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    ReversedOn = table.Column<DateOnly>(type: "date", nullable: true),
                    ReversalReason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    ReversedByUserId = table.Column<int>(type: "int", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedByUserId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_loan_repayments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_loan_repayments_loan_drawdowns_LoanDrawdownId",
                        column: x => x.LoanDrawdownId,
                        principalTable: "loan_drawdowns",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_loan_repayments_users_CreatedByUserId",
                        column: x => x.CreatedByUserId,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_loan_repayments_users_ReversedByUserId",
                        column: x => x.ReversedByUserId,
                        principalTable: "users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "loan_schedule_lines",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    LoanDrawdownId = table.Column<int>(type: "int", nullable: false),
                    DueOn = table.Column<DateOnly>(type: "date", nullable: false),
                    Principal = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Interest = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedByUserId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_loan_schedule_lines", x => x.Id);
                    table.ForeignKey(
                        name: "FK_loan_schedule_lines_loan_drawdowns_LoanDrawdownId",
                        column: x => x.LoanDrawdownId,
                        principalTable: "loan_drawdowns",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_loan_schedule_lines_users_CreatedByUserId",
                        column: x => x.CreatedByUserId,
                        principalTable: "users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateIndex(
                name: "UX_department_work_packages_tax",
                table: "department_work_packages",
                column: "Purpose",
                unique: true,
                filter: "[Purpose] = 'Tax'");

            migrationBuilder.CreateIndex(
                name: "IX_loan_contracts_CreatedByUserId",
                table: "loan_contracts",
                column: "CreatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_loan_contracts_FollowerUserId",
                table: "loan_contracts",
                column: "FollowerUserId");

            migrationBuilder.CreateIndex(
                name: "IX_loan_contracts_NormalizedLender_NormalizedNumber",
                table: "loan_contracts",
                columns: new[] { "NormalizedLender", "NormalizedNumber" },
                unique: true,
                filter: "[Status] <> 'Cancelled'");

            migrationBuilder.CreateIndex(
                name: "IX_loan_contracts_UpdatedByUserId",
                table: "loan_contracts",
                column: "UpdatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_loan_drawdowns_CreatedByUserId",
                table: "loan_drawdowns",
                column: "CreatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_loan_drawdowns_LoanContractId_NormalizedNumber",
                table: "loan_drawdowns",
                columns: new[] { "LoanContractId", "NormalizedNumber" },
                unique: true,
                filter: "[CancelledAt] IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_loan_files_CreatedByUserId",
                table: "loan_files",
                column: "CreatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_loan_files_LoanContractId",
                table: "loan_files",
                column: "LoanContractId");

            migrationBuilder.CreateIndex(
                name: "IX_loan_files_LoanDrawdownId",
                table: "loan_files",
                column: "LoanDrawdownId");

            migrationBuilder.CreateIndex(
                name: "IX_loan_files_RemovedByUserId",
                table: "loan_files",
                column: "RemovedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_loan_histories_ActorUserId",
                table: "loan_histories",
                column: "ActorUserId");

            migrationBuilder.CreateIndex(
                name: "IX_loan_histories_LoanContractId_At",
                table: "loan_histories",
                columns: new[] { "LoanContractId", "At" });

            migrationBuilder.CreateIndex(
                name: "IX_loan_repayments_CreatedByUserId",
                table: "loan_repayments",
                column: "CreatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_loan_repayments_LoanDrawdownId",
                table: "loan_repayments",
                column: "LoanDrawdownId");

            migrationBuilder.CreateIndex(
                name: "IX_loan_repayments_ReversedByUserId",
                table: "loan_repayments",
                column: "ReversedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_loan_schedule_lines_CreatedByUserId",
                table: "loan_schedule_lines",
                column: "CreatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_loan_schedule_lines_LoanDrawdownId_DueOn",
                table: "loan_schedule_lines",
                columns: new[] { "LoanDrawdownId", "DueOn" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "loan_files");

            migrationBuilder.DropTable(
                name: "loan_histories");

            migrationBuilder.DropTable(
                name: "loan_repayments");

            migrationBuilder.DropTable(
                name: "loan_schedule_lines");

            migrationBuilder.DropTable(
                name: "loan_drawdowns");

            migrationBuilder.DropTable(
                name: "loan_contracts");

            migrationBuilder.DropIndex(
                name: "UX_department_work_packages_tax",
                table: "department_work_packages");
        }
    }
}
