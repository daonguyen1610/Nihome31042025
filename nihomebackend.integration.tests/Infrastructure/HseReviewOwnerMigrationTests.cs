using System.Reflection;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using nihomebackend.Migrations;

namespace NihomeBackend.IntegrationTests.Infrastructure;

/// <summary>
/// FR-024a – HSE (#883). The in-memory test database never runs migration SQL, so this pins which grants the
/// upgrade of an existing database removes and adds.
/// </summary>
public class HseReviewOwnerMigrationTests
{
    [Fact]
    public void Up_MovesHseReviewFromThePmToTheHeadOfConstruction_AndAudits()
    {
        var migration = new HseEvidenceAndReopen();
        var builder = new MigrationBuilder("Microsoft.EntityFrameworkCore.SqlServer");
        typeof(HseEvidenceAndReopen).GetMethod("Up", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(migration, [builder]);

        var sql = builder.Operations.OfType<SqlOperation>().Should().ContainSingle().Subject.Sql;

        sql.Should().Contain("r.Code = 'PM' AND p.Module = 'construction.hse' AND p.Action IN ('confirm', 'close')")
            .And.Contain("ON r.Code = 'DEPT_HEAD' AND g.Code = 'CONSTRUCTION'")
            .And.Contain("p.Action IN ('manage', 'confirm', 'close', 'archive', 'restore')")
            .And.Contain("r.Code = 'SITE_QAQC' AND p.Action IN ('manage', 'archive', 'restore')")
            .And.Contain("AND NOT EXISTS (SELECT 1 FROM role_permissions x")
            .And.Contain("'rbac.hse.review-owner'");
    }
}
