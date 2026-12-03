using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace nihomebackend.Migrations
{
    /// <summary>
    /// F-11: only Admin and BGĐ configure KPI. Removes analytics.kpi.manage from the accountant and
    /// from the heads of CRM and Finance, once. Migration history keeps it from running again, so a
    /// grant an administrator gives later stays. Writes an audit row when it removes anything.
    /// </summary>
    public partial class KpiManageRevoke : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DECLARE @removed int;
                DELETE rp
                FROM role_permissions rp
                JOIN roles r ON r.Id = rp.RoleId
                JOIN permissions p ON p.Id = rp.PermissionId
                LEFT JOIN role_groups g ON g.Id = rp.RoleGroupId
                WHERE p.Module = 'analytics.kpi' AND p.Action = 'manage'
                  AND (r.Code = 'ACCOUNTANT' OR (r.Code = 'DEPT_HEAD' AND g.Code IN ('CRM', 'FINANCE')));
                SET @removed = @@ROWCOUNT;
                IF @removed > 0
                    INSERT INTO audit_logs (AuditId, CreatedAt, ActorType, Action, ResourceType, Message,
                        SourceSystem, Channel, Status)
                    VALUES (CONVERT(nvarchar(36), NEWID()), SYSUTCDATETIME(), 'system', 'rbac.kpi-manage.revoke',
                        'RolePermission',
                        CONCAT('Revoked analytics.kpi.manage from ACCOUNTANT and DEPT_HEAD of CRM and FINANCE (',
                            @removed, ' grants)'),
                        'nihomebackend', 'job', 'success');
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Nothing to restore: which of the three roles held the grant before is not recorded,
            // and an administrator can grant it again in the permission matrix.
        }
    }
}
