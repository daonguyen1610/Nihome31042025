using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using NihomeBackend.Data;

#nullable disable

namespace nihomebackend.Migrations;

/// <summary>
/// Owner decision 2026-12-13: Legal officers translate content (Dịch nội dung). RbacSeeder seeds a
/// business role only once, so databases seeded earlier need the two grants added here.
/// </summary>
[DbContext(typeof(AppDbContext))]
[Migration("20261213090000_GrantLegalContentTranslation")]
public partial class GrantLegalContentTranslation : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        INSERT INTO role_permissions (RoleId, PermissionId, CreatedAt)
        SELECT r.Id, p.Id, SYSUTCDATETIME()
        FROM roles r
        CROSS JOIN permissions p
        WHERE r.Code = N'LEGAL_OFFICER'
          AND p.Module = N'content.translations' AND p.Action IN (N'view', N'manage')
          AND NOT EXISTS (
              SELECT 1 FROM role_permissions existing
              WHERE existing.RoleId = r.Id AND existing.PermissionId = p.Id);
        """);

    // The grant cannot be told apart from one an administrator made, so it stays.
    protected override void Down(MigrationBuilder migrationBuilder) { }
}
