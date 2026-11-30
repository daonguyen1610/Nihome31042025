using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace nihomebackend.Migrations
{
    /// <inheritdoc />
    public partial class DesignAcceptanceOpensMilestone : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "OpenedAt",
                table: "contract_payment_milestones",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "OpenedByDesignReviewId",
                table: "contract_payment_milestones",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "OpensOnDesignStage",
                table: "contract_payment_milestones",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "OpenedAt",
                table: "contract_payment_milestones");

            migrationBuilder.DropColumn(
                name: "OpenedByDesignReviewId",
                table: "contract_payment_milestones");

            migrationBuilder.DropColumn(
                name: "OpensOnDesignStage",
                table: "contract_payment_milestones");
        }
    }
}
