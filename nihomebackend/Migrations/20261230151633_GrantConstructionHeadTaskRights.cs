using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace nihomebackend.Migrations
{
    /// <inheritdoc />
    public partial class GrantConstructionHeadTaskRights : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // 005 FR-082: existing databases get the grant once, so a later ADMIN revoke stays.
            // A new database has no rows here yet; the seeder grants them there.
            migrationBuilder.Sql("""
                INSERT INTO role_permissions (RoleId, PermissionId, RoleGroupId, CreatedAt)
                SELECT r.Id, p.Id, g.Id, CURRENT_TIMESTAMP
                FROM roles r CROSS JOIN role_groups g CROSS JOIN permissions p
                WHERE r.Code = 'DEPT_HEAD' AND g.Code = 'CONSTRUCTION'
                    AND p.Module = 'construction.tasks' AND p.Action IN ('manage', 'archive', 'restore')
                    AND NOT EXISTS (SELECT 1 FROM role_permissions x
                        WHERE x.RoleId = r.Id AND x.PermissionId = p.Id AND x.RoleGroupId = g.Id);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Kept: a rollback cannot tell these rows from grants an ADMIN made.
        }
    }
}
