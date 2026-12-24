using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NihomeBackend.Migrations
{
    /// <inheritdoc />
    public partial class AddLegalChecklistMatching : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "ProcessingDays",
                table: "master_data_options",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RequiredDocuments",
                table: "master_data_options",
                type: "nvarchar(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Priority",
                table: "legal_checklist_templates",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "ProjectTypeCode",
                table: "legal_checklist_templates",
                type: "nvarchar(80)",
                maxLength: 80,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ScaleBandCode",
                table: "legal_checklist_templates",
                type: "nvarchar(80)",
                maxLength: 80,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ProcessingDays",
                table: "master_data_options");

            migrationBuilder.DropColumn(
                name: "RequiredDocuments",
                table: "master_data_options");

            migrationBuilder.DropColumn(
                name: "Priority",
                table: "legal_checklist_templates");

            migrationBuilder.DropColumn(
                name: "ProjectTypeCode",
                table: "legal_checklist_templates");

            migrationBuilder.DropColumn(
                name: "ScaleBandCode",
                table: "legal_checklist_templates");
        }
    }
}
