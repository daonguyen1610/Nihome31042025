using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using NihomeBackend.Data;

#nullable disable

namespace nihomebackend.Migrations
{
    /// <summary>
    /// TranslationSeeder only inserts missing keys, so these wording fixes would not reach existing
    /// databases. RFI notification titles said "RFI RFI-02" because the code already carries the
    /// prefix, and the VO page still said every approval adds a contract appendix, which stopped
    /// being true when internal VOs skip it. Each row updates only while it still holds the earlier
    /// seed value, so labels an administrator edited in /admin/translations are left alone.
    /// </summary>
    [DbContext(typeof(AppDbContext))]
    [Migration("20261201090000_SyncRfiAndVariationOrderLabels")]
    public partial class SyncRfiAndVariationOrderLabels : Migration
    {
        private sealed record Rename(string Key, string Language, string PreviousValue, string Value);

        private static readonly Rename[] Renames =
        [
            new("notification.construction.rfi.assigned.title", "vi", "RFI {{rfiCode}} cần bạn trả lời", "{{rfiCode}} cần bạn trả lời"),
            new("notification.construction.rfi.assigned.title", "en", "RFI {{rfiCode}} needs your answer", "{{rfiCode}} needs your answer"),
            new("notification.construction.rfi.assigned.title", "zh", "RFI {{rfiCode}} 需要您答复", "{{rfiCode}} 需要您答复"),
            new("notification.construction.rfi.assigned.title", "ja", "RFI {{rfiCode}} への回答をお願いします", "{{rfiCode}} への回答をお願いします"),
            new("notification.construction.rfi.answered.title", "vi", "RFI {{rfiCode}} đã có trả lời", "{{rfiCode}} đã có trả lời"),
            new("notification.construction.rfi.answered.title", "en", "RFI {{rfiCode}} was answered", "{{rfiCode}} was answered"),
            new("notification.construction.rfi.answered.title", "zh", "RFI {{rfiCode}} 已答复", "{{rfiCode}} 已答复"),
            new("notification.construction.rfi.answered.title", "ja", "RFI {{rfiCode}} に回答がありました", "{{rfiCode}} に回答がありました"),
            new("notification.construction.rfi.queued.title", "vi", "RFI {{rfiCode}} chờ bạn phân người", "{{rfiCode}} chờ bạn phân người"),
            new("notification.construction.rfi.queued.title", "en", "RFI {{rfiCode}} needs an assignee", "{{rfiCode}} needs an assignee"),
            new("notification.construction.rfi.queued.title", "zh", "RFI {{rfiCode}} 待您分配", "{{rfiCode}} 待您分配"),
            new("notification.construction.rfi.queued.title", "ja", "RFI {{rfiCode}} の担当者割当をお願いします", "{{rfiCode}} の担当者割当をお願いします"),
            new("variationOrders.description", "vi", "Phát sinh, thay đổi so với hợp đồng hoặc thiết kế (PH-05). Duyệt xong tự cập nhật BOQ và phụ lục hợp đồng.", "Phát sinh, thay đổi so với hợp đồng hoặc thiết kế (PH-05). Duyệt xong tự cập nhật BOQ; phát sinh đổi giá với CĐT có thêm phụ lục hợp đồng."),
            new("variationOrders.description", "en", "Changes against the contract or design (PH-05). Approval updates the BOQ and the contract appendix.", "Changes against the contract or design (PH-05). Approval updates the BOQ; a change in the price with the client also adds a contract appendix."),
            new("variationOrders.description", "zh", "相对合同或设计的变更 (PH-05)。批准后自动更新BOQ和合同附录。", "相对合同或设计的变更 (PH-05)。批准后自动更新BOQ；改变对业主价格的变更另生成合同附录。"),
            new("variationOrders.description", "ja", "契約または設計からの変更 (PH-05)。承認するとBOQと契約付属書を更新します。", "契約または設計からの変更 (PH-05)。承認するとBOQを更新します。施主への価格が変わる場合は契約付属書も作成します。"),
            new("variationOrders.approveHint", "vi", "Phê duyệt sẽ tạo phụ lục hợp đồng và phiên bản BOQ mới; không hoàn tác được.", "Phê duyệt sẽ tạo phiên bản BOQ mới và phụ lục hợp đồng gửi duyệt theo luồng hợp đồng; không hoàn tác được."),
            new("variationOrders.approveHint", "en", "Approving creates the contract appendix and a new BOQ revision; it cannot be undone.", "Approving creates a new BOQ revision and a contract appendix sent for contract approval; it cannot be undone."),
            new("variationOrders.approveHint", "zh", "批准将生成合同附录和新的BOQ版本，且不可撤销。", "批准将生成新的BOQ版本和合同附录（按合同流程审批），且不可撤销。"),
            new("variationOrders.approveHint", "ja", "承認すると契約付属書と新しいBOQ版を作成します。取り消せません。", "承認すると新しいBOQ版と契約付属書（契約の承認フローへ）を作成します。取り消せません。"),
        ];

        protected override void Up(MigrationBuilder migrationBuilder)
        {
            foreach (var rename in Renames)
            {
                migrationBuilder.Sql($"""
                    UPDATE translations
                    SET Value = {Literal(rename.Value)}, UpdatedAt = SYSUTCDATETIME()
                    WHERE [Key] = {Literal(rename.Key)}
                      AND LanguageCode = {Literal(rename.Language)}
                      AND Value = {Literal(rename.PreviousValue)};
                    """);
            }
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            foreach (var rename in Renames)
            {
                migrationBuilder.Sql($"""
                    UPDATE translations
                    SET Value = {Literal(rename.PreviousValue)}, UpdatedAt = SYSUTCDATETIME()
                    WHERE [Key] = {Literal(rename.Key)}
                      AND LanguageCode = {Literal(rename.Language)}
                      AND Value = {Literal(rename.Value)};
                    """);
            }
        }

        private static string Literal(string value) => "N'" + value.Replace("'", "''") + "'";
    }
}
