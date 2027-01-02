using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using NihomeBackend.Data;

#nullable disable

namespace nihomebackend.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20270101121000_ProcurementContractCreateHint")]
public partial class ProcurementContractCreateHint : Migration
{
    private static readonly (string Lang, string Old, string New)[] Changes =
    [
        ("vi", "Để lập hợp đồng ngoài RFQ: mở Sổ hợp đồng rồi chọn Tạo hợp đồng. Dự án và chiều Downstream được chọn sẵn.", "Để lập hợp đồng ngoài RFQ, bấm Tạo hợp đồng nhà cung cấp trên màn hình này. Dự án và chiều mua vào đã được chọn sẵn."),
        ("en", "To create a contract outside an RFQ, open Contract registry and choose New contract. The project and Downstream direction are preselected.", "To create a contract outside an RFQ, click Create supplier contract on this screen. The project and purchase direction are preselected."),
        ("zh", "如需在RFQ外创建合同，请打开合同台账并选择新建合同。项目与下游方向将自动预选。", "如需在 RFQ 之外创建合同，请点击此页面上的“创建供应商合同”。项目和采购方向已预选。"),
        ("ja", "RFQ外で契約を作成する場合は契約台帳を開き、新規契約を選択します。案件と下流方向は選択済みです。", "RFQを使わずに契約を作成するには、この画面の「仕入先契約を作成」を押してください。案件と発注方向は選択済みです。"),
    ];

    protected override void Up(MigrationBuilder migrationBuilder) => Rewrite(migrationBuilder, forward: true);

    protected override void Down(MigrationBuilder migrationBuilder) => Rewrite(migrationBuilder, forward: false);

    private static void Rewrite(MigrationBuilder migrationBuilder, bool forward)
    {
        foreach (var (lang, old, fresh) in Changes)
        {
            var (from, to) = forward ? (old, fresh) : (fresh, old);
            migrationBuilder.Sql($"""
                UPDATE translations SET Value = {Sql(to)}, UpdatedAt = SYSUTCDATETIME()
                WHERE [Key] = N'procurement.contractRegistry.createHint' AND LanguageCode = {Sql(lang)}
                    AND Value COLLATE Latin1_General_100_BIN2 = {Sql(from)}
                    AND DATALENGTH(Value) = DATALENGTH({Sql(from)});
                """);
        }
    }

    private static string Sql(string value) => "N'" + value.Replace("'", "''") + "'";
}
