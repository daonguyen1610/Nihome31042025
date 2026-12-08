using System.Reflection;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using nihomebackend.Migrations;

namespace NihomeBackend.IntegrationTests.Infrastructure;

/// <summary>
/// Q-16 step 3, owner decision 2026-12-08. The in-memory test database never runs migration SQL, so these tests
/// pin which grants the SQL text removes and adds; the SQL Server rehearsal proves the rest.
/// </summary>
public class ScopeCompletionRecordGrantsMigrationTests
{
    [Fact]
    public void Up_RemovesOnlyTheCompletionRecordViewAllAndManageAllOfTheThreeRoles()
    {
        var sql = UpSql();

        sql.Should().Contain("DELETE rp")
            .And.Contain("p.Module IN ('construction.acceptance', 'construction.handover')")
            .And.Contain("p.Action IN ('view.all', 'manage.all')")
            .And.Contain("r.Code IN ('PM', 'DESIGN_MANAGER') OR (r.Code = 'DEPT_HEAD' AND g.Code = 'DESIGN')");
        sql.Should().NotContain("construction.asbuilt").And.NotContain("'CONSTRUCTION' AND p.Action IN");
    }

    [Fact]
    public void Up_GrantsHandoverViewAllToTheHeadOfConstructionOnce_AndAudits()
    {
        var sql = UpSql();

        sql.Should().Contain("r.Code = 'DEPT_HEAD' AND g.Code = 'CONSTRUCTION'")
            .And.Contain("p.Module = 'construction.handover' AND p.Action = 'view.all'")
            .And.Contain("AND NOT EXISTS (SELECT 1 FROM role_permissions x")
            .And.Contain("'rbac.completion-records.scope'");
    }

    [Fact]
    public void Down_ChangesNothing()
    {
        Operations("Down").Should().BeEmpty();
    }

    private static string UpSql() =>
        Operations("Up").Should().ContainSingle().Which.Should().BeOfType<SqlOperation>().Subject.Sql;

    private static List<MigrationOperation> Operations(string direction)
    {
        var migration = new ScopeCompletionRecordGrantsToTeam();
        var migrationBuilder = new MigrationBuilder("Microsoft.EntityFrameworkCore.SqlServer");
        typeof(ScopeCompletionRecordGrantsToTeam)
            .GetMethod(direction, BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(migration, [migrationBuilder]);
        return migrationBuilder.Operations.ToList();
    }
}
