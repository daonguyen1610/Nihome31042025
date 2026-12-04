using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace nihomebackend.Migrations
{
    /// <inheritdoc />
    public partial class AddQuoteTypeMarginAndOpportunityAssessments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "QuoteMinMarginPercent",
                table: "site_settings",
                type: "decimal(5,1)",
                precision: 5,
                scale: 1,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ExpectedCost",
                table: "quotes",
                type: "decimal(18,2)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Type",
                table: "quotes",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ExpectedCost",
                table: "quote_version_snapshots",
                type: "decimal(18,2)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Type",
                table: "quote_version_snapshots",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "opportunity_assessments",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    OpportunityId = table.Column<int>(type: "int", nullable: false),
                    ExpectedContract = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: true),
                    CustomerRequirements = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: true),
                    LegalRisk = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    LegalRiskNote = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    CustomerFinanceRisk = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    CustomerFinanceRiskNote = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    TechnicalRisk = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    TechnicalRiskNote = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    CompanyCapacityRisk = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    CompanyCapacityRiskNote = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    StepsJson = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    StepIndex = table.Column<int>(type: "int", nullable: true),
                    SubmittedByUserId = table.Column<int>(type: "int", nullable: true),
                    ReturnReason = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedByUserId = table.Column<int>(type: "int", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_opportunity_assessments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_opportunity_assessments_opportunities_OpportunityId",
                        column: x => x.OpportunityId,
                        principalTable: "opportunities",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_opportunity_assessments_OpportunityId",
                table: "opportunity_assessments",
                column: "OpportunityId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "opportunity_assessments");

            migrationBuilder.DropColumn(
                name: "QuoteMinMarginPercent",
                table: "site_settings");

            migrationBuilder.DropColumn(
                name: "ExpectedCost",
                table: "quotes");

            migrationBuilder.DropColumn(
                name: "Type",
                table: "quotes");

            migrationBuilder.DropColumn(
                name: "ExpectedCost",
                table: "quote_version_snapshots");

            migrationBuilder.DropColumn(
                name: "Type",
                table: "quote_version_snapshots");
        }
    }
}
