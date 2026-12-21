using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using NihomeBackend.Data;

namespace nihomebackend.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261221102000_MaterialRequestSiteReview")]
public partial class MaterialRequestSiteReview : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "ApprovalStepsJson", table: "material_requests", type: "nvarchar(max)", nullable: true);
        migrationBuilder.AddColumn<string>(
            name: "ApprovalHistoryJson", table: "material_requests", type: "nvarchar(max)", nullable: true);
        migrationBuilder.AddColumn<decimal>(
            name: "SubmittedAmount", table: "material_requests", type: "decimal(24,4)", nullable: true);
        migrationBuilder.AddColumn<string>(
            name: "ApprovalStepsJson", table: "construction_resource_requests", type: "nvarchar(max)", nullable: true);
        migrationBuilder.AddColumn<string>(
            name: "ApprovalHistoryJson", table: "construction_resource_requests", type: "nvarchar(max)", nullable: true);
        migrationBuilder.AddColumn<decimal>(
            name: "SubmittedAmount", table: "construction_resource_requests", type: "decimal(24,4)", nullable: true);
        migrationBuilder.AddColumn<decimal>(
            name: "ApprovalLimit", table: "construction_resource_requests", type: "decimal(18,2)", nullable: true);
        migrationBuilder.AddColumn<int>(
            name: "SubmittedByUserId", table: "construction_resource_requests", type: "int", nullable: true);
        migrationBuilder.AddColumn<bool>(
            name: "SubmittedWithoutPrice", table: "construction_resource_requests", type: "bit", nullable: false, defaultValue: false);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            IF EXISTS (SELECT 1 FROM material_requests WHERE ApprovalStepsJson IS NOT NULL)
                OR EXISTS (SELECT 1 FROM construction_resource_requests WHERE ApprovalStepsJson IS NOT NULL)
                THROW 50000, 'Resource approval data exists. Restore the pre-deployment backup or roll forward.', 1;
            """);
        migrationBuilder.DropColumn("ApprovalStepsJson", "material_requests");
        migrationBuilder.DropColumn("ApprovalHistoryJson", "material_requests");
        migrationBuilder.DropColumn("SubmittedAmount", "material_requests");
        migrationBuilder.DropColumn("ApprovalStepsJson", "construction_resource_requests");
        migrationBuilder.DropColumn("ApprovalHistoryJson", "construction_resource_requests");
        migrationBuilder.DropColumn("SubmittedAmount", "construction_resource_requests");
        migrationBuilder.DropColumn("ApprovalLimit", "construction_resource_requests");
        migrationBuilder.DropColumn("SubmittedByUserId", "construction_resource_requests");
        migrationBuilder.DropColumn("SubmittedWithoutPrice", "construction_resource_requests");
    }
}
