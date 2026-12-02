using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace nihomebackend.Migrations
{
    /// <inheritdoc />
    public partial class AddMyWorkDueSoonDays : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "MyWorkDueSoonDays",
                table: "site_settings",
                type: "int",
                nullable: false,
                // The existing settings row starts at the earlier fixed window (ReminderDefaults.DaysBefore).
                defaultValue: 3);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "MyWorkDueSoonDays",
                table: "site_settings");
        }
    }
}
