using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace nihomebackend.Migrations
{
    /// <inheritdoc />
    public partial class BoqLineBmaColumns : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Brand",
                table: "project_boq_lines",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CustomerCode",
                table: "project_boq_lines",
                type: "nvarchar(80)",
                maxLength: 80,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsMaterial",
                table: "project_boq_lines",
                type: "bit",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "LabourAmount",
                table: "project_boq_lines",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "LabourUnitPrice",
                table: "project_boq_lines",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "MaterialAmount",
                table: "project_boq_lines",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "MaterialUnitPrice",
                table: "project_boq_lines",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Note",
                table: "project_boq_lines",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "PlannedLabour",
                table: "project_boq_lines",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "PlannedMachine",
                table: "project_boq_lines",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "PlannedMaterial",
                table: "project_boq_lines",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "WorkCode",
                table: "project_boq_lines",
                type: "nvarchar(80)",
                maxLength: 80,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Brand",
                table: "project_boq_lines");

            migrationBuilder.DropColumn(
                name: "CustomerCode",
                table: "project_boq_lines");

            migrationBuilder.DropColumn(
                name: "IsMaterial",
                table: "project_boq_lines");

            migrationBuilder.DropColumn(
                name: "LabourAmount",
                table: "project_boq_lines");

            migrationBuilder.DropColumn(
                name: "LabourUnitPrice",
                table: "project_boq_lines");

            migrationBuilder.DropColumn(
                name: "MaterialAmount",
                table: "project_boq_lines");

            migrationBuilder.DropColumn(
                name: "MaterialUnitPrice",
                table: "project_boq_lines");

            migrationBuilder.DropColumn(
                name: "Note",
                table: "project_boq_lines");

            migrationBuilder.DropColumn(
                name: "PlannedLabour",
                table: "project_boq_lines");

            migrationBuilder.DropColumn(
                name: "PlannedMachine",
                table: "project_boq_lines");

            migrationBuilder.DropColumn(
                name: "PlannedMaterial",
                table: "project_boq_lines");

            migrationBuilder.DropColumn(
                name: "WorkCode",
                table: "project_boq_lines");
        }
    }
}
