using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using NihomeBackend.Data;

#nullable disable

namespace nihomebackend.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20270101120000_ProcurementWorkspaceWording")]
public partial class ProcurementWorkspaceWording : Migration
{
    private static readonly (string Key, string Lang, string Old, string New)[] Changes =
    [
        ("nav.procurementControl", "vi", "Kiểm soát cung ứng", "Quản lý cung ứng"),
        ("nav.procurementControl", "en", "Procurement control", "Procurement management"),
        ("nav.procurementControl", "zh", "采购管控", "供应管理"),
        ("nav.procurementControl", "ja", "調達管理", "供給管理"),
        ("procurement.title", "vi", "Kiểm soát cung ứng", "Quản lý cung ứng"),
        ("procurement.title", "en", "Procurement control", "Procurement management"),
        ("procurement.title", "zh", "采购管控", "供应管理"),
        ("procurement.title", "ja", "調達管理", "供給管理"),
        ("procurement.execution.title", "vi", "Thực hiện mua hàng", "Mua hàng"),
        ("procurement.execution.title", "en", "Purchase execution", "Purchasing"),
        ("procurement.execution.title", "zh", "采购执行", "采购"),
        ("procurement.execution.title", "ja", "調達実行", "購買"),
        ("procurement.project.emptySelection", "vi", "Chọn một dự án để mở không gian kiểm soát cung ứng.", "Chọn một dự án để mở không gian quản lý cung ứng."),
        ("procurement.control.subtitle", "vi", "Theo dõi hồ sơ IFC, nguồn lực, cảnh báo vật tư, BOQ và yêu cầu vật tư theo dự án.", "Theo dõi tổng quan, nguồn lực, Dự chi và yêu cầu vật tư theo dự án."),
        ("procurement.control.subtitle", "en", "Track IFC records, resources, material alerts, BOQs and material requests by project.", "Track the overview, resources, cost plan and material requests by project."),
        ("procurement.control.subtitle", "zh", "按项目跟踪IFC文件、资源、材料预警、工程量清单和材料申请。", "按项目跟踪总览、资源、支出计划和材料申请。"),
        ("procurement.control.subtitle", "ja", "プロジェクト別にIFC資料、資源、資材アラート、BOQ、資材依頼を追跡します。", "プロジェクト別に概要、リソース、支出計画、資材依頼を追跡します。"),
        ("procurement.execution.subtitle", "vi", "Theo dõi hợp đồng, nhập xuất kho và đánh giá nhà cung cấp theo dự án.", "Theo dõi báo giá, hợp đồng, nhập xuất kho và đánh giá nhà cung cấp theo dự án."),
        ("procurement.execution.subtitle", "en", "Track contracts, warehouse movements and vendor ratings by project.", "Track quotations, contracts, warehouse movements and vendor ratings by project."),
        ("procurement.execution.subtitle", "zh", "按项目跟踪合同、仓库收发和供应商评价。", "按项目跟踪报价、合同、仓库收发和供应商评价。"),
        ("procurement.execution.subtitle", "ja", "プロジェクト別に契約、倉庫の入出庫、サプライヤー評価を追跡します。", "プロジェクト別に見積、契約、倉庫の入出庫、サプライヤー評価を追跡します。"),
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
