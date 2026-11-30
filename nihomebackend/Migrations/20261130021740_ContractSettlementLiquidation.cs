using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace nihomebackend.Migrations
{
    /// <inheritdoc />
    public partial class ContractSettlementLiquidation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "LiquidatedDate",
                table: "contracts",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "SettledDate",
                table: "contracts",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "SettlementValue",
                table: "contracts",
                type: "decimal(18,2)",
                nullable: true);

            // NICON PRD v2: "Hoàn thành" is replaced by "Đã quyết toán". The closing date and
            // value of those contracts were never captured, so they stay empty rather than
            // being invented.
            migrationBuilder.Sql("UPDATE [contracts] SET [Status] = N'Settled' WHERE [Status] = N'Completed';");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // The previous model had no liquidated state; both closed states become Completed.
            migrationBuilder.Sql(
                "UPDATE [contracts] SET [Status] = N'Completed' WHERE [Status] IN (N'Settled', N'Liquidated');");
            migrationBuilder.Sql(
                "UPDATE [contract_attachments] SET [Kind] = N'Supporting' WHERE [Kind] IN (N'SettlementMinutes', N'LiquidationMinutes');");

            migrationBuilder.DropColumn(
                name: "LiquidatedDate",
                table: "contracts");

            migrationBuilder.DropColumn(
                name: "SettledDate",
                table: "contracts");

            migrationBuilder.DropColumn(
                name: "SettlementValue",
                table: "contracts");
        }
    }
}
