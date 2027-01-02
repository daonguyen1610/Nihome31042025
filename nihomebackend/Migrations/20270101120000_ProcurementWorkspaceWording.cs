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
