using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using NihomeBackend.Data;

#nullable disable

namespace nihomebackend.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20270101123000_ConstructionResourceRequestLines")]
public partial class ConstructionResourceRequestLines : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            IF EXISTS (
                SELECT 1 FROM construction_resource_requests r
                LEFT JOIN project_boq_lines l ON l.Id = r.ProjectBoqLineId
                LEFT JOIN project_boq_revisions v ON v.Id = l.ProjectBoqRevisionId
                WHERE r.ProjectBoqLineId IS NOT NULL
                    AND (v.Id IS NULL OR v.OperationalProjectId <> r.OperationalProjectId)
            )
                THROW 51000, 'Resource requests have missing or foreign BOQ lines. Verify the original BOQ links before upgrading.', 1;
            """);

        migrationBuilder.CreateTable(
            name: "construction_resource_request_lines",
            columns: table => new
            {
                Id = table.Column<int>(nullable: false).Annotation("SqlServer:Identity", "1, 1"),
                ConstructionResourceRequestId = table.Column<int>(nullable: false),
                ProjectBoqLineId = table.Column<int>(nullable: true),
                Quantity = table.Column<decimal>(type: "decimal(18,6)", nullable: false),
                Unit = table.Column<string>(maxLength: 50, nullable: false),
                Location = table.Column<string>(maxLength: 300, nullable: true),
                Note = table.Column<string>(maxLength: 2000, nullable: true),
                SortOrder = table.Column<int>(nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_construction_resource_request_lines", x => x.Id);
                table.ForeignKey("FK_construction_resource_request_lines_construction_resource_requests_ConstructionResourceRequestId",
                    x => x.ConstructionResourceRequestId, "construction_resource_requests", "Id", onDelete: ReferentialAction.Restrict);
                table.ForeignKey("FK_construction_resource_request_lines_project_boq_lines_ProjectBoqLineId",
                    x => x.ProjectBoqLineId, "project_boq_lines", "Id", onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.Sql("""
            INSERT INTO construction_resource_request_lines (ConstructionResourceRequestId, ProjectBoqLineId, Quantity, Unit, SortOrder)
            SELECT Id, ProjectBoqLineId, Quantity, Unit, 0 FROM construction_resource_requests;
            """);
        migrationBuilder.CreateIndex("IX_construction_resource_request_lines_ConstructionResourceRequestId",
            "construction_resource_request_lines", "ConstructionResourceRequestId");
        migrationBuilder.CreateIndex("IX_construction_resource_request_lines_ProjectBoqLineId",
            "construction_resource_request_lines", "ProjectBoqLineId");
        migrationBuilder.DropColumn("ProjectBoqLineId", "construction_resource_requests");
        migrationBuilder.DropColumn("Quantity", "construction_resource_requests");
        migrationBuilder.DropColumn("Unit", "construction_resource_requests");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            IF EXISTS (
                SELECT 1 FROM construction_resource_requests r
                LEFT JOIN construction_resource_request_lines l ON l.ConstructionResourceRequestId = r.Id
                GROUP BY r.Id
                HAVING COUNT(l.Id) <> 1 OR MAX(l.SortOrder) <> 0
                    OR MAX(CASE WHEN l.Location IS NOT NULL OR l.Note IS NOT NULL THEN 1 ELSE 0 END) = 1
            )
                THROW 51000, 'Rollback would lose resource request line data.', 1;
            """);
        migrationBuilder.AddColumn<int>("ProjectBoqLineId", "construction_resource_requests", nullable: true);
        migrationBuilder.AddColumn<decimal>("Quantity", "construction_resource_requests", type: "decimal(18,6)",
            nullable: false, defaultValue: 0m);
        migrationBuilder.AddColumn<string>("Unit", "construction_resource_requests", maxLength: 50,
            nullable: false, defaultValue: "");
        migrationBuilder.Sql("""
            UPDATE r SET ProjectBoqLineId = l.ProjectBoqLineId, Quantity = l.Quantity, Unit = l.Unit
            FROM construction_resource_requests r
            JOIN construction_resource_request_lines l ON l.ConstructionResourceRequestId = r.Id;
            """);
        migrationBuilder.DropTable("construction_resource_request_lines");
    }
}
