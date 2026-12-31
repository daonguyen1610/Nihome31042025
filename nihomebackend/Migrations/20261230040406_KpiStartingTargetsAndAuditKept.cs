using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace nihomebackend.Migrations
{
    /// <inheritdoc />
    public partial class KpiStartingTargetsAndAuditKept : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Only rows nobody has touched: version 1 with no target, and the old 30 day default.
            migrationBuilder.Sql("""
                UPDATE kpi_definitions SET TargetValue = CASE Code WHEN 'SITE_PROGRESS' THEN 5 ELSE 100 END
                WHERE TargetValue IS NULL AND Version = 1 AND Code IN (
                    'SITE_PROGRESS', 'PM_COST_VS_BUDGET', 'CHT_WBS_ON_TIME', 'CHT_HSE_COMPLIANCE', 'QAQC_QUALITY_DOSSIER',
                    'SITEQS_OWNER_QS_ON_TIME', 'TENDER_ON_TIME', 'DESIGN_ON_TIME', 'LEGAL_PERMIT_ON_TIME',
                    'LEGAL_ORIGINALS_SCANNED', 'ACCOUNTING_COLLECTION', 'ACCOUNTING_PAYMENT_SPEED', 'HR_RECRUITMENT',
                    'HR_KPI_LOCK_ON_TIME');
                UPDATE site_settings SET AuditLogRetentionMinutes = 0 WHERE AuditLogRetentionMinutes = 43200;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Data only. A value set here cannot be told from the same value an ADMIN typed, so it stays.
        }
    }
}
