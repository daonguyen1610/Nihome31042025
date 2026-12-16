using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace nihomebackend.Migrations
{
    /// <inheritdoc />
    public partial class DefaultEmailLanguageSetting : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "EmailLanguage",
                table: "customer_contacts");

            migrationBuilder.DropColumn(
                name: "Language",
                table: "contact_messages");

            migrationBuilder.AddColumn<string>(
                name: "DefaultEmailLanguage",
                table: "site_settings",
                type: "nvarchar(5)",
                maxLength: 5,
                nullable: false,
                defaultValue: "vi");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "DefaultEmailLanguage",
                table: "site_settings");

            migrationBuilder.AddColumn<string>(
                name: "EmailLanguage",
                table: "customer_contacts",
                type: "nvarchar(5)",
                maxLength: 5,
                nullable: false,
                defaultValue: "vi");

            migrationBuilder.AddColumn<string>(
                name: "Language",
                table: "contact_messages",
                type: "nvarchar(5)",
                maxLength: 5,
                nullable: false,
                defaultValue: "vi");
        }
    }
}
