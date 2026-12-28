using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using NihomeBackend.Data;

namespace nihomebackend.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261228130000_ClarifyPunchPermissions")]
public partial class ClarifyPunchPermissions : Migration
{
    private static readonly (string Action, string Language, string Old, string New)[] Descriptions =
    [
        ("manage", "vi", "Tạo, sửa, xoá lỗi, giao người xử lý, chuyển sang Đang xử lý / Đã sửa / Đã huỷ hoặc mở lại lỗi.", "Tạo, sửa và giao người xử lý lỗi. Bắt đầu xử lý, đánh dấu đã sửa hoặc mở lại lỗi."),
        ("manage", "en", "Create / edit / delete items, assign owners, transition to InProgress / Fixed / Cancelled or reopen.", "Create, edit and assign punch items. Start work, mark items as fixed or reopen them."),
        ("manage", "zh", "创建/编辑/删除缺陷、分配负责人、切换至处理中/已修复/取消，或重新打开。", "创建、编辑和分配缺陷。开始处理、标记为已修复或重新打开缺陷。"),
        ("manage", "ja", "項目の作成・編集・削除、担当者割当、対応中/修正済/取消への遷移および再オープンを行います。", "指摘事項を作成、編集し、担当者を割り当てます。対応の開始、修正済みへの変更、再オープンができます。"),
        ("verify", "vi", "Xác nhận lỗi đã được sửa đúng và chuyển sang Đã xác nhận. Dành cho PM và bên giám sát chất lượng.", "Xác nhận lỗi đã khắc phục hoặc huỷ lỗi còn ở trạng thái Mở, Đang xử lý hay Đã sửa. Huỷ lỗi cần thêm quyền Quản lý danh sách lỗi cần khắc phục."),
        ("verify", "en", "Confirm a fixed item and mark it Verified. For the PM, QA and handover team.", "Verify a fixed punch item or cancel an item that is open, in progress or fixed. Cancelling also needs the Manage punch list permission."),
        ("verify", "zh", "确认缺陷已妥善解决并转入已验证状态 — 权限保留给项目经理/QA/交付方。", "验证已修复的缺陷，或取消待处理、处理中或已修复的缺陷。取消还需要“管理缺陷清单”权限。"),
        ("verify", "ja", "修正結果を確認して検証済に遷移させます — PM/QA/引渡担当向けの権限です。", "修正済みの指摘事項を確認完了にするか、未対応、対応中、修正済みの指摘事項を取り消します。取り消しには「パンチリストを管理」の権限も必要です。"),
        ("archive", "vi", "Chuyển lỗi cần khắc phục vào lưu trữ kèm lý do. Hồ sơ được giữ lại và khôi phục được.", "Chuyển lỗi cần khắc phục vào lưu trữ kèm lý do. Hồ sơ được giữ lại và khôi phục được. Cần thêm quyền Xác nhận lỗi đã khắc phục."),
        ("archive", "en", "Moves a punch item to the archive with a reason. It is kept and can be restored.", "Moves a punch item to the archive with a reason. It is kept and can be restored. Also needs the Verify punch close-out permission."),
        ("archive", "zh", "填写原因后将整改项归档。记录会保留并可恢复。", "填写原因后将整改项归档。记录会保留并可恢复。还需要“确认缺陷关闭”权限。"),
        ("archive", "ja", "理由を記入して是正項目をアーカイブします。データは保持され、復元できます。", "理由を記入して是正項目をアーカイブします。データは保持され、復元できます。「パンチ完了を検証」の権限も必要です。"),
        ("restore", "vi", "Đưa lỗi cần khắc phục đã lưu trữ trở lại, khi còn trong thời hạn khôi phục.", "Đưa lỗi cần khắc phục đã lưu trữ trở lại, khi còn trong thời hạn khôi phục. Cần thêm quyền Xác nhận lỗi đã khắc phục."),
        ("restore", "en", "Brings an archived punch item back while its restore period lasts.", "Brings an archived punch item back while its restore period lasts. Also needs the Verify punch close-out permission."),
        ("restore", "zh", "在恢复期限内将已归档的整改项恢复。", "在恢复期限内将已归档的整改项恢复。还需要“确认缺陷关闭”权限。"),
        ("restore", "ja", "復元期限内にアーカイブ済みの是正項目を元に戻します。", "復元期限内にアーカイブ済みの是正項目を元に戻します。「パンチ完了を検証」の権限も必要です。"),
    ];

    protected override void Up(MigrationBuilder migrationBuilder) => Apply(migrationBuilder, forward: true);

    protected override void Down(MigrationBuilder migrationBuilder) => Apply(migrationBuilder, forward: false);

    private static void Apply(MigrationBuilder migrationBuilder, bool forward)
    {
        foreach (var (action, language, oldValue, newValue) in Descriptions)
        {
            var from = forward ? oldValue : newValue;
            var to = forward ? newValue : oldValue;
            migrationBuilder.Sql($"""
                UPDATE translations SET Value = N'{to}', UpdatedAt = SYSUTCDATETIME()
                WHERE [Key] = N'rbac.perm.construction.punch.{action}.description'
                    AND LanguageCode = N'{language}'
                    AND Value COLLATE Latin1_General_100_BIN2 = N'{from}'
                    AND DATALENGTH(Value) = DATALENGTH(N'{from}');
                """);
        }
    }
}
