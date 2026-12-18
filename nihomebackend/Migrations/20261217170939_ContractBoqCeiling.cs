using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace nihomebackend.Migrations
{
    /// <inheritdoc />
    public partial class ContractBoqCeiling : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "ContractBoqCeilingMode",
                table: "site_settings",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "BoqCeilingMode",
                table: "contracts",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "BoqCeilingSnapshotJson",
                table: "contracts",
                type: "nvarchar(max)",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ContractBoqCeilingMode",
                table: "site_settings");

            migrationBuilder.DropColumn(
                name: "BoqCeilingMode",
                table: "contracts");

            migrationBuilder.DropColumn(
                name: "BoqCeilingSnapshotJson",
                table: "contracts");
        }
    }
}
