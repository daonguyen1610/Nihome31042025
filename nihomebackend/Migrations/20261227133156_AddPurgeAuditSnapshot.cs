using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NihomeBackend.Migrations
{
    /// <inheritdoc />
    public partial class AddPurgeAuditSnapshot : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "AuditSnapshotJson",
                table: "hard_delete_operations",
                type: "nvarchar(max)",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AuditSnapshotJson",
                table: "hard_delete_operations");
        }
    }
}
