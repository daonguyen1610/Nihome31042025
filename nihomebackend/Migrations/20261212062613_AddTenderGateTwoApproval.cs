using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace nihomebackend.Migrations
{
    /// <inheritdoc />
    public partial class AddTenderGateTwoApproval : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "GateTwoApprovedAt",
                table: "tenders",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "GateTwoApprovedByUserId",
                table: "tenders",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "GateTwoCheckedAt",
                table: "tenders",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "GateTwoCheckedByUserId",
                table: "tenders",
                type: "int",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "GateTwoApprovedAt",
                table: "tenders");

            migrationBuilder.DropColumn(
                name: "GateTwoApprovedByUserId",
                table: "tenders");

            migrationBuilder.DropColumn(
                name: "GateTwoCheckedAt",
                table: "tenders");

            migrationBuilder.DropColumn(
                name: "GateTwoCheckedByUserId",
                table: "tenders");
        }
    }
}
