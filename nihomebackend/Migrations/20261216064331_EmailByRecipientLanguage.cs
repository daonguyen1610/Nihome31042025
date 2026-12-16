using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace nihomebackend.Migrations
{
    /// <inheritdoc />
    public partial class EmailByRecipientLanguage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "EmailLanguage",
                table: "users",
                type: "nvarchar(5)",
                maxLength: 5,
                nullable: false,
                defaultValue: "vi");

            migrationBuilder.CreateTable(
                name: "approval_email_template_translations",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TemplateCode = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    LanguageCode = table.Column<string>(type: "nvarchar(5)", maxLength: 5, nullable: false),
                    Subject = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Body = table.Column<string>(type: "nvarchar(max)", maxLength: 8000, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_approval_email_template_translations", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_approval_email_template_translations_TemplateCode_LanguageCode",
                table: "approval_email_template_translations",
                columns: new[] { "TemplateCode", "LanguageCode" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "approval_email_template_translations");

            migrationBuilder.DropColumn(
                name: "EmailLanguage",
                table: "users");
        }
    }
}
