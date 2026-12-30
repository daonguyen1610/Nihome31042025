using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using NihomeBackend.Data;

#nullable disable

namespace nihomebackend.Migrations;

/// <summary>
/// The BOQ budget is now called the cost plan (#951). TranslationSeeder only inserts missing keys, so a row
/// changes here only while it still holds the old seed text.
/// </summary>
[DbContext(typeof(AppDbContext))]
[Migration("20261230120000_CostPlanWording")]
public partial class CostPlanWording : Migration
{
    private static readonly (string Key, string Lang, string Old, string New)[] Changes =
    [
        ("projectProfit.tab.cost", "vi",
            "Chi phí so với BOQ",
            "Chi phí so với Dự chi"),
        ("projectProfit.tab.cost", "en",
            "Cost against BOQ",
            "Cost against cost plan"),
        ("projectProfit.tab.cost", "zh",
            "成本与工程量清单对比",
            "成本与支出计划对比"),
        ("projectProfit.tab.cost", "ja",
            "BOQとの原価比較",
            "支出計画との原価比較"),
        ("projectProfit.cost.onlyOver", "vi",
            "Chỉ hiện mục vượt ngân sách",
            "Chỉ hiện mục vượt Dự chi"),
        ("projectProfit.cost.onlyOver", "en",
            "Over budget only",
            "Over cost plan only"),
        ("projectProfit.cost.onlyOver", "zh",
            "仅显示超预算项",
            "仅显示超支出计划项"),
        ("projectProfit.cost.onlyOver", "ja",
            "予算超過のみ",
            "支出計画超過のみ"),
        ("projectProfit.column.originalBudget", "vi",
            "Ngân sách BOQ gốc",
            "Dự chi gốc"),
        ("projectProfit.column.originalBudget", "en",
            "Original BOQ budget",
            "Original cost plan"),
        ("projectProfit.column.originalBudget", "zh",
            "原始清单预算",
            "原始支出计划"),
        ("projectProfit.column.originalBudget", "ja",
            "当初BOQ予算",
            "当初支出計画"),
        ("projectProfit.column.currentBudget", "vi",
            "Ngân sách gồm VO",
            "Dự chi hiện hành"),
        ("projectProfit.column.currentBudget", "en",
            "Budget with variations",
            "Current cost plan"),
        ("projectProfit.column.currentBudget", "zh",
            "含变更的预算",
            "现行支出计划"),
        ("projectProfit.column.currentBudget", "ja",
            "変更込み予算",
            "現行支出計画"),
        ("projectProfit.column.projected", "vi",
            "Dự chi",
            "Chi phí dự kiến"),
        ("projectProfit.column.projected", "en",
            "Projected cost",
            "Projected cost"),
        ("projectProfit.column.projected", "zh",
            "预计成本",
            "预计成本"),
        ("projectProfit.column.projected", "ja",
            "見込原価",
            "見込原価"),
        ("projectProfit.cost.noBoq", "vi",
            "Dự án chưa có BOQ được duyệt nên chưa so được ngân sách.",
            "Dự án chưa có BOQ được duyệt nên chưa có Dự chi để so."),
        ("projectProfit.cost.noBoq", "en",
            "The project has no approved BOQ, so there is no budget to compare.",
            "The project has no approved BOQ, so there is no cost plan to compare."),
        ("projectProfit.cost.noBoq", "zh",
            "项目尚无已批准的工程量清单，无法对比预算。",
            "项目尚无已批准的工程量清单，没有可对比的支出计划。"),
        ("projectProfit.cost.noBoq", "ja",
            "承認済みのBOQがないため、予算と比較できません。",
            "承認済みのBOQがないため、比較する支出計画がありません。"),
        ("projectProfit.cost.overBudget", "vi",
            "Dự chi vượt ngân sách {amount}",
            "Chi phí dự kiến vượt Dự chi {amount}"),
        ("projectProfit.cost.overBudget", "en",
            "Projected cost is {amount} over budget",
            "Projected cost is {amount} over the cost plan"),
        ("projectProfit.cost.overBudget", "zh",
            "预计成本超预算 {amount}",
            "预计成本超出支出计划 {amount}"),
        ("projectProfit.cost.overBudget", "ja",
            "見込原価が予算を {amount} 超過",
            "見込原価が支出計画を {amount} 超過"),
        ("projectProfit.cost.partialBudgetPrice", "vi",
            "Một BOQ chưa có đơn giá cho mã này, nên ngân sách đang thiếu",
            "Một BOQ chưa có đơn giá cho mã này, nên Dự chi đang thiếu"),
        ("projectProfit.cost.partialBudgetPrice", "en",
            "One BOQ has no unit price for this item, so the budget is too low",
            "One BOQ has no unit price for this item, so the cost plan is too low"),
        ("projectProfit.cost.partialBudgetPrice", "zh",
            "某一清单缺少此项单价，预算偏低",
            "某一清单缺少此项单价，支出计划偏低"),
        ("projectProfit.cost.partialBudgetPrice", "ja",
            "一部のBOQにこの項目の単価がないため、予算は過少です",
            "一部のBOQにこの項目の単価がないため、支出計画は過少です"),
        ("projectProfit.cost.uncountedVo", "vi",
            "VO chưa tính: {amount}",
            "Trong đó VO chủ đầu tư chưa xác nhận: {amount}"),
        ("projectProfit.cost.uncountedVo", "en",
            "Variations not counted: {amount}",
            "Of which variations the owner has not confirmed: {amount}"),
        ("projectProfit.cost.uncountedVo", "zh",
            "未计入的变更：{amount}",
            "其中业主尚未确认的变更：{amount}"),
        ("projectProfit.cost.uncountedVo", "ja",
            "未計上の変更：{amount}",
            "うち発注者未確認の変更：{amount}"),
        ("rbac.perm.finance.profit.view.description", "vi",
            "Xem lãi lỗ và chi phí so với BOQ của dự án mình quản lý.",
            "Xem lãi lỗ và chi phí so với Dự chi của dự án mình quản lý."),
        ("rbac.perm.finance.profit.view.description", "en",
            "View profit and cost against the BOQ for the projects you manage.",
            "View profit and cost against the cost plan for the projects you manage."),
        ("rbac.perm.finance.profit.view.description", "zh",
            "查看本人管理项目的损益及与工程量清单对比的成本。",
            "查看本人管理项目的损益及与支出计划对比的成本。"),
        ("rbac.perm.finance.profit.view.description", "ja",
            "担当するプロジェクトの損益とBOQ比の原価を表示します。",
            "担当するプロジェクトの損益と支出計画との原価比較を表示します。"),
        ("procurement.tabs.boq", "vi",
            "Phiên bản BOQ",
            "Dự chi"),
        ("procurement.tabs.boq", "en",
            "BOQ revisions",
            "Cost plan"),
        ("procurement.tabs.boq", "zh",
            "BOQ 版本",
            "支出计划"),
        ("procurement.tabs.boq", "ja",
            "BOQ改訂",
            "支出計画"),
    ];

    protected override void Up(MigrationBuilder migrationBuilder) => Rewrite(migrationBuilder, forward: true);

    protected override void Down(MigrationBuilder migrationBuilder) => Rewrite(migrationBuilder, forward: false);

    private static void Rewrite(MigrationBuilder migrationBuilder, bool forward)
    {
        foreach (var (key, lang, old, fresh) in Changes)
        {
            var (from, to) = forward ? (old, fresh) : (fresh, old);
            migrationBuilder.Sql($"""
                UPDATE translations SET Value = {Sql(to)}, UpdatedAt = SYSUTCDATETIME()
                WHERE [Key] = {Sql(key)} AND LanguageCode = {Sql(lang)}
                    AND Value COLLATE Latin1_General_100_BIN2 = {Sql(from)};
                """);
        }
    }

    private static string Sql(string value) => "N'" + value.Replace("'", "''") + "'";
}
