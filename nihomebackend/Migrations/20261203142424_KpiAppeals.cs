using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace nihomebackend.Migrations
{
    /// <inheritdoc />
    public partial class KpiAppeals : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "ComplaintDays",
                table: "kpi_settings",
                type: "int",
                nullable: false,
                defaultValue: 2);

            migrationBuilder.CreateTable(
                name: "kpi_complaints",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    KpiPeriodId = table.Column<int>(type: "int", nullable: false),
                    Content = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: false),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    CreatedByUserId = table.Column<int>(type: "int", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ResolvedByUserId = table.Column<int>(type: "int", nullable: true),
                    ResolvedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    Resolution = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_kpi_complaints", x => x.Id);
                    table.ForeignKey(
                        name: "FK_kpi_complaints_kpi_periods_KpiPeriodId",
                        column: x => x.KpiPeriodId,
                        principalTable: "kpi_periods",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_kpi_complaints_users_ResolvedByUserId",
                        column: x => x.ResolvedByUserId,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "kpi_exclusions",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    KpiPeriodId = table.Column<int>(type: "int", nullable: false),
                    KpiDefinitionId = table.Column<int>(type: "int", nullable: false),
                    RecordType = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    RecordId = table.Column<int>(type: "int", nullable: false),
                    RecordCode = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    RecordName = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    ReasonCode = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Note = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    RequestedByUserId = table.Column<int>(type: "int", nullable: false),
                    RequestedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    DecidedByUserId = table.Column<int>(type: "int", nullable: true),
                    DecidedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    DecisionNote = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_kpi_exclusions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_kpi_exclusions_kpi_definitions_KpiDefinitionId",
                        column: x => x.KpiDefinitionId,
                        principalTable: "kpi_definitions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_kpi_exclusions_kpi_periods_KpiPeriodId",
                        column: x => x.KpiPeriodId,
                        principalTable: "kpi_periods",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_kpi_exclusions_users_DecidedByUserId",
                        column: x => x.DecidedByUserId,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_kpi_exclusions_users_RequestedByUserId",
                        column: x => x.RequestedByUserId,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_kpi_complaints_KpiPeriodId",
                table: "kpi_complaints",
                column: "KpiPeriodId");

            migrationBuilder.CreateIndex(
                name: "IX_kpi_complaints_ResolvedByUserId",
                table: "kpi_complaints",
                column: "ResolvedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_kpi_exclusions_DecidedByUserId",
                table: "kpi_exclusions",
                column: "DecidedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_kpi_exclusions_KpiDefinitionId",
                table: "kpi_exclusions",
                column: "KpiDefinitionId");

            migrationBuilder.CreateIndex(
                name: "IX_kpi_exclusions_KpiPeriodId_KpiDefinitionId_Status",
                table: "kpi_exclusions",
                columns: new[] { "KpiPeriodId", "KpiDefinitionId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_kpi_exclusions_RequestedByUserId",
                table: "kpi_exclusions",
                column: "RequestedByUserId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "kpi_complaints");

            migrationBuilder.DropTable(
                name: "kpi_exclusions");

            migrationBuilder.DropColumn(
                name: "ComplaintDays",
                table: "kpi_settings");
        }
    }
}
