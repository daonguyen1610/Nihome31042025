using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace nihomebackend.Migrations
{
    /// <inheritdoc />
    public partial class HseFineReceiptFields : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateOnly>(
                name: "BookedOn",
                table: "hse_fine_events",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ExchangeRateToVnd",
                table: "hse_fine_events",
                type: "decimal(18,6)",
                precision: 18,
                scale: 6,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Reference",
                table: "hse_fine_events",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "BookedOn",
                table: "hse_fine_events");

            migrationBuilder.DropColumn(
                name: "ExchangeRateToVnd",
                table: "hse_fine_events");

            migrationBuilder.DropColumn(
                name: "Reference",
                table: "hse_fine_events");
        }
    }
}
