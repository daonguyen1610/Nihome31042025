using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NihomeBackend.Migrations
{
    /// <inheritdoc />
    public partial class AddPaymentPostingDate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateOnly>(
                name: "PaidOn",
                table: "payment_requests",
                type: "date",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "PaidOn",
                table: "payment_requests");
        }
    }
}
