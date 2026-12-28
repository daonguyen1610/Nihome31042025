using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using NihomeBackend.Data;

#nullable disable

namespace nihomebackend.Migrations;

/// <summary>
/// The missing-unit message now also covers issuing an RFQ (#893). TranslationSeeder only inserts
/// missing keys, so a row changes here only while it still holds the old seed text.
/// </summary>
[DbContext(typeof(AppDbContext))]
[Migration("20261228160000_RfqUnitMissingWording")]
public partial class RfqUnitMissingWording : Migration
{
    private static readonly (string Lang, string Old, string New)[] Changes =
    [
        ("vi",
            "Dòng BOQ “{line}” chưa có đơn vị nên không trình được. Bổ sung đơn vị trong bản BOQ mới, rồi sửa phiếu, chọn lại dòng đó từ bản mới và trình lại.",
            "Dòng BOQ “{line}” chưa có đơn vị. Duyệt phiên bản BOQ mới có đơn vị, rồi sửa bản nháp, chọn lại dòng từ phiên bản mới và trình hoặc phát hành."),
        ("en",
            "The BOQ line “{line}” has no unit, so it cannot be sent. Add the unit in a new BOQ version, then edit the request, pick that line again from the new version and send.",
            "BOQ line “{line}” has no unit. Approve a new BOQ version with the unit. Then edit the draft, select the line again from the new version, and submit or issue the draft."),
        ("zh",
            "BOQ 行“{line}”缺少单位，无法提交。请在新版 BOQ 中补充单位，然后编辑申请单，从新版中重新选择该行后再提交。",
            "BOQ 行“{line}”缺少单位。请先批准已补齐单位的新版 BOQ，再编辑草稿，从新版中重新选择该行，然后提交或发布。"),
        ("ja",
            "BOQ の行「{line}」に単位がないため申請できません。新しい版の BOQ で単位を追加し、申請を編集して新しい版からその行を選び直してから再申請してください。",
            "BOQ の行「{line}」に単位がありません。単位を追加した新しい版の BOQ を承認してください。その後、下書きを編集し、新版から該当行を選び直して提出または発行してください。"),
        // Databases seeded before fa4955120 still hold the first wording.
        ("vi",
            "Dòng BOQ “{line}” chưa có đơn vị nên không trình được. Bổ sung đơn vị trong bản BOQ mới rồi trình lại.",
            "Dòng BOQ “{line}” chưa có đơn vị. Duyệt phiên bản BOQ mới có đơn vị, rồi sửa bản nháp, chọn lại dòng từ phiên bản mới và trình hoặc phát hành."),
        ("en",
            "The BOQ line “{line}” has no unit, so it cannot be sent. Add the unit in a new BOQ version, then send again.",
            "BOQ line “{line}” has no unit. Approve a new BOQ version with the unit. Then edit the draft, select the line again from the new version, and submit or issue the draft."),
        ("zh",
            "BOQ 行“{line}”缺少单位，无法提交。请在新版 BOQ 中补充单位后重新提交。",
            "BOQ 行“{line}”缺少单位。请先批准已补齐单位的新版 BOQ，再编辑草稿，从新版中重新选择该行，然后提交或发布。"),
        ("ja",
            "BOQ の行「{line}」に単位がないため申請できません。新しい版の BOQ で単位を追加してから再申請してください。",
            "BOQ の行「{line}」に単位がありません。単位を追加した新しい版の BOQ を承認してください。その後、下書きを編集し、新版から該当行を選び直して提出または発行してください。"),
    ];

    protected override void Up(MigrationBuilder migrationBuilder) => Rewrite(migrationBuilder, forward: true);

    protected override void Down(MigrationBuilder migrationBuilder) => Rewrite(migrationBuilder, forward: false);

    private static void Rewrite(MigrationBuilder migrationBuilder, bool forward)
    {
        foreach (var (lang, old, fresh) in forward ? Changes : Changes[..4])
        {
            var (from, to) = forward ? (old, fresh) : (fresh, old);
            migrationBuilder.Sql($"""
                UPDATE translations SET Value = {Sql(to)}, UpdatedAt = SYSUTCDATETIME()
                WHERE [Key] = N'boqWorkbook.error.lineUnitMissing' AND LanguageCode = {Sql(lang)}
                    AND Value COLLATE Latin1_General_100_BIN2 = {Sql(from)};
                """);
        }
    }

    private static string Sql(string value) => "N'" + value.Replace("'", "''") + "'";
}
