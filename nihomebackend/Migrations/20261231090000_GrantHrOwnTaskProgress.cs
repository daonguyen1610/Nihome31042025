using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using NihomeBackend.Data;

#nullable disable

namespace nihomebackend.Migrations;

/// <summary>
/// HCNS plans its own work too (009-reports-kpi FR-032). Existing databases get the grant once, so a later
/// ADMIN revoke stays. A new database has no rows here yet; the seeder grants it there.
/// </summary>
[DbContext(typeof(AppDbContext))]
[Migration("20261231090000_GrantHrOwnTaskProgress")]
public partial class GrantHrOwnTaskProgress : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            INSERT INTO role_permissions (RoleId, PermissionId, RoleGroupId, CreatedAt)
            SELECT r.Id, p.Id, NULL, CURRENT_TIMESTAMP
            FROM roles r CROSS JOIN permissions p
            WHERE r.Code = 'HR' AND p.Module = 'work.packages' AND p.Action = 'progress'
                AND NOT EXISTS (SELECT 1 FROM role_permissions x
                    WHERE x.RoleId = r.Id AND x.PermissionId = p.Id);
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Kept: a rollback cannot tell this row from a grant an ADMIN made.
    }
}
