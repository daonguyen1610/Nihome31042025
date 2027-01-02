using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using NihomeBackend.Data;

#nullable disable

namespace nihomebackend.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20270101122000_SiteWorkPlan")]
public partial class SiteWorkPlan : Migration
{
    // Keep the grant's migration timestamp so Down preserves pre-existing and later ADMIN grants.
    private const string GrantTimestamp = "2027-01-01T12:20:00.0000000";

    private static readonly (string Language, string Old, string New)[] Labels =
    [
        ("vi", "Kế hoạch 2 tuần", "Kế hoạch công việc"),
        ("en", "Two-week plan", "Work plan"),
        ("zh", "两周滚动计划", "工作计划"),
        ("ja", "2週間ローリング計画", "作業計画"),
    ];

    protected override void Up(MigrationBuilder migrationBuilder)
    {
        RewriteLabels(migrationBuilder, forward: true);
        migrationBuilder.Sql($"""
            INSERT INTO role_permissions (RoleId, PermissionId, RoleGroupId, CreatedAt)
            SELECT r.Id, p.Id, NULL, '{GrantTimestamp}'
            FROM roles r CROSS JOIN permissions p
            WHERE r.Code = 'SITE_QS' AND r.IsSystem = 1
                AND p.Module = 'construction.rolling-plans' AND p.Action = 'view'
                AND NOT EXISTS (SELECT 1 FROM role_permissions x
                    WHERE x.RoleId = r.Id AND x.PermissionId = p.Id AND x.RoleGroupId IS NULL);
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        RewriteLabels(migrationBuilder, forward: false);
        migrationBuilder.Sql($"""
            DELETE x FROM role_permissions x
            JOIN roles r ON r.Id = x.RoleId
            JOIN permissions p ON p.Id = x.PermissionId
            WHERE r.Code = 'SITE_QS' AND r.IsSystem = 1
                AND p.Module = 'construction.rolling-plans' AND p.Action = 'view'
                AND x.RoleGroupId IS NULL AND x.CreatedAt = '{GrantTimestamp}';
            """);
    }

    private static void RewriteLabels(MigrationBuilder migrationBuilder, bool forward)
    {
        foreach (var (language, old, fresh) in Labels)
        {
            var (from, to) = forward ? (old, fresh) : (fresh, old);
            migrationBuilder.Sql($"""
                UPDATE translations SET Value = N'{to}', UpdatedAt = SYSUTCDATETIME()
                WHERE [Key] = N'nav.rollingPlans' AND LanguageCode = '{language}'
                    AND Value COLLATE Latin1_General_100_BIN2 = N'{from}';
                """);
        }
    }
}
