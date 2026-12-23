using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace nihomebackend.Migrations
{
    /// <inheritdoc />
    public partial class AddMaterialSampleRegisterDates : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "ContractStartDate",
                table: "material_samples",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "PlannedSubmitDate",
                table: "material_samples",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ContractStartDate",
                table: "material_sample_rounds",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "PlannedSubmitDate",
                table: "material_sample_rounds",
                type: "date",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ContractStartDate",
                table: "material_samples");

            migrationBuilder.DropColumn(
                name: "PlannedSubmitDate",
                table: "material_samples");

            migrationBuilder.DropColumn(
                name: "ContractStartDate",
                table: "material_sample_rounds");

            migrationBuilder.DropColumn(
                name: "PlannedSubmitDate",
                table: "material_sample_rounds");
        }
    }
}
