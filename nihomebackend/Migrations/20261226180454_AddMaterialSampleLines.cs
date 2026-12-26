using System;
using Microsoft.EntityFrameworkCore.Migrations;
using NihomeBackend.Data;

#nullable disable

namespace NihomeBackend.Migrations
{
    /// <inheritdoc />
    public partial class AddMaterialSampleLines : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "material_sample_line_id",
                table: "material_sample_boq_lines",
                type: "int",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "material_sample_lines",
                columns: table => new
                {
                    id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    material_sample_id = table.Column<int>(type: "int", nullable: false),
                    line_number = table.Column<int>(type: "int", nullable: false),
                    material_code = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    specification = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    brand = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    origin = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    supplier = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    usage_location = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    contract_start_date = table.Column<DateTime>(type: "date", nullable: true),
                    planned_submit_date = table.Column<DateTime>(type: "date", nullable: true),
                    note = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_material_sample_lines", x => x.id);
                    table.CheckConstraint("CK_material_sample_lines_line_number", "[line_number] BETWEEN 1 AND 50");
                    table.ForeignKey(
                        name: "FK_material_sample_lines_material_samples_material_sample_id",
                        column: x => x.material_sample_id,
                        principalTable: "material_samples",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "material_sample_round_lines",
                columns: table => new
                {
                    id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    round_id = table.Column<int>(type: "int", nullable: false),
                    boq_item_codes = table.Column<string>(type: "nvarchar(max)", maxLength: 4500, nullable: false),
                    result = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    result_comment = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    line_number = table.Column<int>(type: "int", nullable: false),
                    material_code = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    specification = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    brand = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    origin = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    supplier = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    usage_location = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    contract_start_date = table.Column<DateTime>(type: "date", nullable: true),
                    planned_submit_date = table.Column<DateTime>(type: "date", nullable: true),
                    note = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_material_sample_round_lines", x => x.id);
                    table.CheckConstraint("CK_material_sample_round_lines_line_number", "[line_number] BETWEEN 1 AND 50");
                    table.ForeignKey(
                        name: "FK_material_sample_round_lines_material_sample_rounds_round_id",
                        column: x => x.round_id,
                        principalTable: "material_sample_rounds",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_material_sample_lines_material_sample_id_line_number",
                table: "material_sample_lines",
                columns: new[] { "material_sample_id", "line_number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_material_sample_round_lines_round_id_line_number",
                table: "material_sample_round_lines",
                columns: new[] { "round_id", "line_number" },
                unique: true);

            migrationBuilder.Sql(MaterialSampleLinesBackfill.Up);

            migrationBuilder.AlterColumn<int>(
                name: "material_sample_line_id",
                table: "material_sample_boq_lines",
                type: "int",
                nullable: false,
                oldClrType: typeof(int),
                oldType: "int",
                oldNullable: true);

            migrationBuilder.DropForeignKey(
                name: "FK_material_sample_boq_lines_material_samples_MaterialSampleId",
                table: "material_sample_boq_lines");

            migrationBuilder.DropForeignKey(
                name: "FK_material_sample_boq_lines_project_boq_lines_ProjectBoqLineId",
                table: "material_sample_boq_lines");

            migrationBuilder.DropIndex(
                name: "IX_material_sample_boq_lines_MaterialSampleId_ProjectBoqLineId",
                table: "material_sample_boq_lines");

            migrationBuilder.DropColumn(
                name: "MaterialSampleId",
                table: "material_sample_boq_lines");

            migrationBuilder.RenameColumn(
                name: "ProjectBoqLineId",
                table: "material_sample_boq_lines",
                newName: "project_boq_line_id");

            migrationBuilder.RenameIndex(
                name: "IX_material_sample_boq_lines_ProjectBoqLineId",
                table: "material_sample_boq_lines",
                newName: "IX_material_sample_boq_lines_project_boq_line_id");

            migrationBuilder.CreateIndex(
                name: "IX_material_sample_boq_lines_material_sample_line_id_project_boq_line_id",
                table: "material_sample_boq_lines",
                columns: new[] { "material_sample_line_id", "project_boq_line_id" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_material_sample_boq_lines_material_sample_lines_material_sample_line_id",
                table: "material_sample_boq_lines",
                column: "material_sample_line_id",
                principalTable: "material_sample_lines",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_material_sample_boq_lines_project_boq_lines_project_boq_line_id",
                table: "material_sample_boq_lines",
                column: "project_boq_line_id",
                principalTable: "project_boq_lines",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.DropColumn(
                name: "Brand",
                table: "material_samples");

            migrationBuilder.DropColumn(
                name: "ContractStartDate",
                table: "material_samples");

            migrationBuilder.DropColumn(
                name: "Name",
                table: "material_samples");

            migrationBuilder.DropColumn(
                name: "Origin",
                table: "material_samples");

            migrationBuilder.DropColumn(
                name: "PlannedSubmitDate",
                table: "material_samples");

            migrationBuilder.DropColumn(
                name: "Specification",
                table: "material_samples");

            migrationBuilder.DropColumn(
                name: "Supplier",
                table: "material_samples");

            migrationBuilder.DropColumn(
                name: "UsageLocation",
                table: "material_samples");

            migrationBuilder.DropColumn(
                name: "BoqItemCodes",
                table: "material_sample_rounds");

            migrationBuilder.DropColumn(
                name: "Brand",
                table: "material_sample_rounds");

            migrationBuilder.DropColumn(
                name: "ContractStartDate",
                table: "material_sample_rounds");

            migrationBuilder.DropColumn(
                name: "Name",
                table: "material_sample_rounds");

            migrationBuilder.DropColumn(
                name: "Origin",
                table: "material_sample_rounds");

            migrationBuilder.DropColumn(
                name: "PlannedSubmitDate",
                table: "material_sample_rounds");

            migrationBuilder.DropColumn(
                name: "ResultComment",
                table: "material_sample_rounds");

            migrationBuilder.DropColumn(
                name: "Specification",
                table: "material_sample_rounds");

            migrationBuilder.DropColumn(
                name: "Supplier",
                table: "material_sample_rounds");

            migrationBuilder.DropColumn(
                name: "UsageLocation",
                table: "material_sample_rounds");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(MaterialSampleLinesBackfill.DownGuard);

            migrationBuilder.AddColumn<int>(
                name: "MaterialSampleId",
                table: "material_sample_boq_lines",
                type: "int",
                nullable: true);

            migrationBuilder.RenameColumn(
                name: "project_boq_line_id",
                table: "material_sample_boq_lines",
                newName: "ProjectBoqLineId");

            migrationBuilder.RenameIndex(
                name: "IX_material_sample_boq_lines_project_boq_line_id",
                table: "material_sample_boq_lines",
                newName: "IX_material_sample_boq_lines_ProjectBoqLineId");

            migrationBuilder.AddColumn<string>(
                name: "Brand",
                table: "material_samples",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTime>(
                name: "ContractStartDate",
                table: "material_samples",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Name",
                table: "material_samples",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Origin",
                table: "material_samples",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTime>(
                name: "PlannedSubmitDate",
                table: "material_samples",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Specification",
                table: "material_samples",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Supplier",
                table: "material_samples",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "UsageLocation",
                table: "material_samples",
                type: "nvarchar(300)",
                maxLength: 300,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "BoqItemCodes",
                table: "material_sample_rounds",
                type: "nvarchar(max)",
                maxLength: 4500,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Brand",
                table: "material_sample_rounds",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTime>(
                name: "ContractStartDate",
                table: "material_sample_rounds",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Name",
                table: "material_sample_rounds",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Origin",
                table: "material_sample_rounds",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTime>(
                name: "PlannedSubmitDate",
                table: "material_sample_rounds",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ResultComment",
                table: "material_sample_rounds",
                type: "nvarchar(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Specification",
                table: "material_sample_rounds",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Supplier",
                table: "material_sample_rounds",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "UsageLocation",
                table: "material_sample_rounds",
                type: "nvarchar(300)",
                maxLength: 300,
                nullable: false,
                defaultValue: "");

            migrationBuilder.Sql(MaterialSampleLinesBackfill.Down);

            migrationBuilder.AlterColumn<int>(
                name: "MaterialSampleId",
                table: "material_sample_boq_lines",
                type: "int",
                nullable: false,
                oldClrType: typeof(int),
                oldType: "int",
                oldNullable: true);

            migrationBuilder.DropForeignKey(
                name: "FK_material_sample_boq_lines_material_sample_lines_material_sample_line_id",
                table: "material_sample_boq_lines");

            migrationBuilder.DropForeignKey(
                name: "FK_material_sample_boq_lines_project_boq_lines_project_boq_line_id",
                table: "material_sample_boq_lines");

            migrationBuilder.DropIndex(
                name: "IX_material_sample_boq_lines_material_sample_line_id_project_boq_line_id",
                table: "material_sample_boq_lines");

            migrationBuilder.DropColumn(
                name: "material_sample_line_id",
                table: "material_sample_boq_lines");

            migrationBuilder.DropTable(
                name: "material_sample_lines");

            migrationBuilder.DropTable(
                name: "material_sample_round_lines");

            migrationBuilder.CreateIndex(
                name: "IX_material_sample_boq_lines_MaterialSampleId_ProjectBoqLineId",
                table: "material_sample_boq_lines",
                columns: new[] { "MaterialSampleId", "ProjectBoqLineId" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_material_sample_boq_lines_material_samples_MaterialSampleId",
                table: "material_sample_boq_lines",
                column: "MaterialSampleId",
                principalTable: "material_samples",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_material_sample_boq_lines_project_boq_lines_ProjectBoqLineId",
                table: "material_sample_boq_lines",
                column: "ProjectBoqLineId",
                principalTable: "project_boq_lines",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }
    }
}
