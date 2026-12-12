using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using NihomeBackend.Data;

#nullable disable

namespace nihomebackend.Migrations;

/// <summary>
/// The product owner decided on 2026-12-10 that creating a Revision sends no notification of its own,
/// so the design.revision.created template can never be sent. TranslationSeeder and the template seeder
/// only insert, so existing databases need this delete. Old notifications keep their TemplateCode text.
/// </summary>
[DbContext(typeof(AppDbContext))]
[Migration("20261212120000_RemoveUnusedRevisionCreatedTemplate")]
public partial class RemoveUnusedRevisionCreatedTemplate : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("DELETE FROM notification_templates WHERE Code = N'design.revision.created';");
        migrationBuilder.Sql(
            "DELETE FROM translations WHERE [Key] IN " +
            "(N'notification.design.revision.created.title', N'notification.design.revision.created.body');");
    }

    // A deleted template and any administrator edits cannot be rebuilt; restore the seed entries to bring it back.
    protected override void Down(MigrationBuilder migrationBuilder)
    {
    }
}
