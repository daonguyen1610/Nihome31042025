using System.Reflection;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using nihomebackend.Migrations;

namespace NihomeBackend.IntegrationTests.Infrastructure;

public class MergeLegacyApprovalEmailsMigrationTests
{
    [Fact]
    public void Up_ChecksTheOldRows_CopiesThem_ThenDropsTheOldTables()
    {
        var sql = Script("Up");

        Index(sql, "THROW 50000").Should().BeLessThan(Index(sql, "INSERT INTO approval_emails"));
        Index(sql, "INSERT INTO approval_emails").Should().BeLessThan(Index(sql, "DropTableOperation"));
        Index(sql, "approval_email_templates").Should().BeLessThan(Index(sql, "DropColumnOperation"));
        sql.Should().Contain("FROM quote_approval_emails e JOIN quotes q");
        // An old result row without a pinned recipient falls back to its address, the sender, then the owner.
        sql.Should().Contain("WHERE r.Email = e.ToEmail").And.Contain("q.SubmittedByUserId, q.OwnerUserId)");
        sql.Should().Contain("FROM work_package_approval_emails e LEFT JOIN users u");
        sql.Should().Contain("FROM project_schedule_emails e JOIN project_schedule_revisions r");
        sql.Should().Contain("N'EMAIL_RECIPIENT_CHANGED'").And.Contain("N'EMAIL_OUTCOME_UNKNOWN'").And.Contain("N'EMAIL_SEND_FAILED'");
        sql.Should().Contain("WHEN e.Status = N'Cancelled' THEN N'Cancelled'");
    }

    [Fact]
    public void Up_CopiesOnlyEditedTemplates_WithTheLinkSwapped()
    {
        var sql = Script("Up");

        sql.Should().Contain("REPLACE(@b, N'{{quoteUrl}}', N'{{link}}')");
        sql.Should().Contain("REPLACE(@b, N'{{workPackageUrl}}', N'{{link}}')");
        foreach (var code in new[] { "quote.approval-requested", "quote.approved", "quote.rejected", "input-price-offer.requested",
            "finance-review.requested", "work-package-boq.requested", "project-schedule.approval-requested",
            "project-schedule.published", "cm-schedule.approval-requested" })
            sql.Should().Contain($"VALUES (N'{code}', 1, @s, @b");
        sql.Should().Contain("@s COLLATE Latin1_General_BIN2 <> N'NICON – Duyệt báo giá {{quoteCode}}'");
    }

    [Fact]
    public void Down_RestoresTheOldTables_AndCancelsTheSharedCopiesStillWaiting()
    {
        var sql = Script("Down");

        Index(sql, "CreateTableOperation").Should().BeLessThan(Index(sql, "INSERT INTO quote_approval_emails"));
        sql.Should().Contain("INSERT INTO work_package_approval_emails").And.Contain("INSERT INTO project_schedule_emails");
        sql.Should().Contain("UPDATE approval_emails SET Status = N'Cancelled'");
        sql.Should().NotContain("DELETE FROM approval_emails");
        sql.Should().Contain("QuoteApprovalDecisionEmailBodyTemplate = NULL");
    }

    private static int Index(string sql, string text)
    {
        var index = sql.IndexOf(text, StringComparison.Ordinal);
        index.Should().BeGreaterThanOrEqualTo(0, $"the script should contain {text}");
        return index;
    }

    private static string Script(string method)
    {
        var migrationBuilder = new MigrationBuilder("Microsoft.EntityFrameworkCore.SqlServer");
        typeof(MergeLegacyApprovalEmails).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(new MergeLegacyApprovalEmails(), [migrationBuilder]);
        return string.Join('\n', migrationBuilder.Operations.Select(operation => operation switch
        {
            SqlOperation sql => sql.Sql,
            _ => operation.GetType().Name,
        }));
    }
}
