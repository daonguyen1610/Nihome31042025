using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace nihomebackend.Migrations
{
    /// <summary>
    /// Q-16 step 3, owner decision 2026-12-08: acceptance, as-built and handover records follow the
    /// Project team. The old seed patterns construction.acceptance.** and construction.handover.**
    /// also gave PM, DESIGN_MANAGER and DEPT_HEAD of DESIGN the view-all and manage-all grants, so
    /// they saw and edited every Project. Remove those grants once, and give DEPT_HEAD of
    /// CONSTRUCTION (Phòng CM) construction.handover.view.all. Migration history keeps it from
    /// running again, so a grant an administrator gives later stays. Writes an audit row.
    /// </summary>
    public partial class ScopeCompletionRecordGrantsToTeam : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DECLARE @removed int, @added int;
                DELETE rp
                FROM role_permissions rp
                JOIN roles r ON r.Id = rp.RoleId
                JOIN permissions p ON p.Id = rp.PermissionId
                LEFT JOIN role_groups g ON g.Id = rp.RoleGroupId
                WHERE p.Module IN ('construction.acceptance', 'construction.handover')
                  AND p.Action IN ('view.all', 'manage.all')
                  AND (r.Code IN ('PM', 'DESIGN_MANAGER') OR (r.Code = 'DEPT_HEAD' AND g.Code = 'DESIGN'));
                SET @removed = @@ROWCOUNT;
                INSERT INTO role_permissions (RoleId, PermissionId, RoleGroupId, CreatedAt)
                SELECT r.Id, p.Id, g.Id, SYSUTCDATETIME()
                FROM roles r
                CROSS JOIN permissions p
                CROSS JOIN role_groups g
                WHERE r.Code = 'DEPT_HEAD' AND g.Code = 'CONSTRUCTION'
                  AND p.Module = 'construction.handover' AND p.Action = 'view.all'
                  AND NOT EXISTS (SELECT 1 FROM role_permissions x
                      WHERE x.RoleId = r.Id AND x.PermissionId = p.Id AND x.RoleGroupId = g.Id);
                SET @added = @@ROWCOUNT;
                IF @removed + @added > 0
                    INSERT INTO audit_logs (AuditId, CreatedAt, ActorType, Action, ResourceType, Message,
                        SourceSystem, Channel, Status)
                    VALUES (CONVERT(nvarchar(36), NEWID()), SYSUTCDATETIME(), 'system',
                        'rbac.completion-records.scope', 'RolePermission',
                        CONCAT('Removed acceptance and handover view-all/manage-all from PM, DESIGN_MANAGER and ',
                            'DEPT_HEAD of DESIGN (', @removed, ' grants); granted construction.handover.view.all ',
                            'to DEPT_HEAD of CONSTRUCTION (', @added, ' grants)'),
                        'nihomebackend', 'job', 'success');
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Nothing to restore: which roles held the grants before is not recorded, and an
            // administrator can grant them again in the permission matrix.
        }
    }
}
