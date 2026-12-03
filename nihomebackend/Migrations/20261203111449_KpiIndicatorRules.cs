using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace nihomebackend.Migrations
{
    /// <inheritdoc />
    public partial class KpiIndicatorRules : Migration
    {
        private static readonly (string Key, string Language, string OldText, string NewText)[] Names =
        [
            ("kpi.definition.SALES_CONVERSION", "vi", "Tỷ lệ chuyển đổi Lead thành Hợp đồng", "Tỷ lệ cơ hội thành hợp đồng"),
            ("kpi.definition.SALES_CONVERSION", "en", "Lead-to-contract conversion rate", "Opportunity-to-contract rate"),
            ("kpi.definition.SALES_CONVERSION", "zh", "线索转合同率", "商机转合同率"),
            ("kpi.definition.SALES_CONVERSION", "ja", "リードから契約への転換率", "商談から契約への転換率"),
            ("kpi.definition.ACCOUNTING_PAYMENT_SPEED", "vi", "Tốc độ xử lý thanh toán đối tác", "Đề nghị thanh toán xử lý đúng đợt chi"),
            ("kpi.definition.ACCOUNTING_PAYMENT_SPEED", "en", "Partner payment processing speed", "Payment requests paid in their run"),
            ("kpi.definition.ACCOUNTING_PAYMENT_SPEED", "zh", "合作方付款处理速度", "付款申请按付款批次处理率"),
            ("kpi.definition.ACCOUNTING_PAYMENT_SPEED", "ja", "取引先支払処理速度", "支払依頼の支払回内処理率"),
        ];

        /// <summary>Changes the texts that still hold the old default; texts an administrator edited stay.</summary>
        private static void RenameIndicators(
            MigrationBuilder migrationBuilder, Func<(string Key, string Language, string OldText, string NewText), (string From, string To)> direction)
        {
            foreach (var row in Names)
            {
                var (from, to) = direction(row);
                migrationBuilder.Sql(
                    $"UPDATE translations SET Value = N'{to}' WHERE [Key] = '{row.Key}' AND LanguageCode = '{row.Language}' AND Value = N'{from}'");
            }
        }

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "InternalRevisionReasonCodes",
                table: "kpi_settings",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: false,
                defaultValue: "internal-error,technical-fix");

            migrationBuilder.AddColumn<int>(
                name: "PaymentRunCutoffDay",
                table: "kpi_settings",
                type: "int",
                nullable: false,
                defaultValue: 5);

            migrationBuilder.AddColumn<int>(
                name: "PaymentRunPayDay",
                table: "kpi_settings",
                type: "int",
                nullable: false,
                defaultValue: 2);

            // PRD v2 measures payment requests paid in their run, not hours. A target in hours means
            // nothing for a percentage, so it is cleared. Indicators an administrator edited stay as they are.
            migrationBuilder.Sql(@"
UPDATE kpi_definitions
SET MetricCode = 'PaymentInRunRate', TargetDirection = 'HigherIsBetter', TargetValue = NULL, ZeroScoreValue = NULL
WHERE Code = 'ACCOUNTING_PAYMENT_SPEED' AND Version = 1 AND MetricCode = 'PartnerPaymentHours'");

            RenameIndicators(migrationBuilder, row => (row.OldText, row.NewText));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            RenameIndicators(migrationBuilder, row => (row.NewText, row.OldText));

            migrationBuilder.Sql(@"
UPDATE kpi_definitions
SET MetricCode = 'PartnerPaymentHours', TargetDirection = 'LowerIsBetter', TargetValue = NULL, ZeroScoreValue = NULL
WHERE Code = 'ACCOUNTING_PAYMENT_SPEED' AND Version = 1 AND MetricCode = 'PaymentInRunRate'");

            migrationBuilder.DropColumn(
                name: "InternalRevisionReasonCodes",
                table: "kpi_settings");

            migrationBuilder.DropColumn(
                name: "PaymentRunCutoffDay",
                table: "kpi_settings");

            migrationBuilder.DropColumn(
                name: "PaymentRunPayDay",
                table: "kpi_settings");
        }
    }
}
