using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using NihomeBackend.Data;

#nullable disable

namespace nihomebackend.Migrations
{
    /// <summary>
    /// Every task given to someone else now waits for its assigner's confirmation (Góp ý v2 item 4,
    /// DepartmentWorkPackageService.RequiresConfirmation). Before, an internal task without a KPI,
    /// outside tender planning and legal permits, ended at Completed. Those tasks were finished under
    /// the old rule, so they are recorded as confirmed when they were completed, and do not come back
    /// to anyone's "Chờ xác nhận". VerifiedByUserId stays empty because no person confirmed them.
    /// A task the assigner gave to themselves still ends at Completed and is not touched.
    /// Down does nothing: after Up these rows cannot be told apart from tasks confirmed by hand.
    /// </summary>
    [DbContext(typeof(AppDbContext))]
    [Migration("20261202120000_ConfirmEarlierInternalTaskCompletions")]
    public partial class ConfirmEarlierInternalTaskCompletions : Migration
    {
        internal const string UpSql = """
            UPDATE task
            SET task.[Status] = N'Verified', task.[VerifiedAt] = task.[CompletedAt]
            FROM department_work_tasks AS task
            INNER JOIN department_work_packages AS package ON package.[Id] = task.[WorkPackageId]
            WHERE task.[Status] = N'Completed'
              AND package.[Kind] = N'Internal'
              AND task.[KpiDefinitionId] IS NULL
              AND package.[Purpose] <> N'LegalPermitting'
              AND NOT (package.[SourceTenderId] IS NOT NULL AND package.[Purpose] IN (N'TenderPlanning', N'General'))
              AND COALESCE(task.[ApproverUserId], package.[LeadUserId]) <> task.[AssigneeUserId];
            """;

        protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql(UpSql);

        protected override void Down(MigrationBuilder migrationBuilder)
        {
        }
    }
}
