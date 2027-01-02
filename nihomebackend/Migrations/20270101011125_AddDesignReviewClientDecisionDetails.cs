using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace nihomebackend.Migrations
{
    /// <inheritdoc />
    public partial class AddDesignReviewClientDecisionDetails : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ClientDecisionChannel",
                table: "design_reviews",
                type: "nvarchar(80)",
                maxLength: 80,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ClientDecisionEvidenceSource",
                table: "design_reviews",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ClientDecisionSpeaker",
                table: "design_reviews",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "ClientDecisionStatedOn",
                table: "design_reviews",
                type: "date",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ClientDecisionChannel",
                table: "design_reviews");

            migrationBuilder.DropColumn(
                name: "ClientDecisionEvidenceSource",
                table: "design_reviews");

            migrationBuilder.DropColumn(
                name: "ClientDecisionSpeaker",
                table: "design_reviews");

            migrationBuilder.DropColumn(
                name: "ClientDecisionStatedOn",
                table: "design_reviews");
        }
    }
}
