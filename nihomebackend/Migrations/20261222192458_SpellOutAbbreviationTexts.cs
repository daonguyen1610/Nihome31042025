using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace nihomebackend.Migrations;

/// <summary>
/// Writes chủ đầu tư and tư vấn giám sát in full in stored texts. The translation seeder keeps existing
/// values, so it cannot. A value an ADMIN has edited no longer matches and is left alone.
/// </summary>
public partial class SpellOutAbbreviationTexts : Migration
{
    private static readonly (string Key, string Lang, string Old, string New)[] Changes =
    [
        ("construction.qaQc.error.signedScanRequired", "vi",
            "Chọn bản scan biên bản đã ký trước khi ghi CĐT đạt.",
            "Chọn bản scan biên bản đã ký trước khi ghi chủ đầu tư đạt."),
        ("construction.qaQc.owner.commentOptional", "vi",
            "Ý kiến của CĐT (không bắt buộc)",
            "Ý kiến của chủ đầu tư (không bắt buộc)"),
        ("construction.qaQc.owner.commentRequired", "vi",
            "Lý do CĐT không đạt",
            "Lý do chủ đầu tư không đạt"),
        ("construction.qaQc.owner.inviteAction", "vi",
            "Ghi ngày mời CĐT",
            "Ghi ngày mời chủ đầu tư"),
        ("construction.qaQc.owner.invitedOn", "vi",
            "Đã mời CĐT ngày {date}",
            "Đã mời chủ đầu tư ngày {date}"),
        ("construction.qaQc.owner.resultAction", "vi",
            "Ghi kết quả CĐT",
            "Ghi kết quả chủ đầu tư"),
        ("construction.qaQc.owner.resultOutcome", "vi",
            "Kết quả của CĐT",
            "Kết quả của chủ đầu tư"),
        ("construction.qaQc.owner.signedScanHint", "vi",
            "Bắt buộc khi CĐT đạt. Tệp phải nằm trong tài liệu dự án này.",
            "Bắt buộc khi chủ đầu tư đạt. Tệp phải nằm trong tài liệu dự án này."),
        ("construction.qaQc.status.OwnerAccepted", "vi",
            "CĐT đã nghiệm thu",
            "Chủ đầu tư đã nghiệm thu"),
        ("construction.qaQc.status.PendingOwner", "vi",
            "Chờ CĐT",
            "Chờ chủ đầu tư"),
        ("kpi.metricName.OwnerQsOnTimeRate", "vi",
            "Tỷ lệ hồ sơ khối lượng gửi CĐT đúng hạn",
            "Tỷ lệ hồ sơ khối lượng gửi chủ đầu tư đúng hạn"),
        ("materialSamples.description", "vi",
            "Trình mẫu vật tư cho CĐT hoặc TVGS duyệt trước khi mua và thi công, rồi lưu kết quả có tệp xác nhận.",
            "Trình mẫu vật tư cho chủ đầu tư hoặc tư vấn giám sát duyệt trước khi mua và thi công, rồi lưu kết quả có tệp xác nhận."),
        ("materialSamples.dialog.submit", "vi",
            "Trình mẫu cho CĐT hoặc TVGS",
            "Trình mẫu cho chủ đầu tư hoặc tư vấn giám sát"),
        ("materialSamples.error.fileRequired", "vi",
            "Thiếu tệp. Mỗi lần trình cần ít nhất 1 tệp, và khi ghi kết quả cần tệp xác nhận của CĐT hoặc TVGS.",
            "Thiếu tệp. Mỗi lần trình cần ít nhất 1 tệp, và khi ghi kết quả cần tệp xác nhận của chủ đầu tư hoặc tư vấn giám sát."),
        ("materialSamples.error.recipientInvalid", "vi",
            "Chọn nơi nhận là CĐT hoặc TVGS.",
            "Chọn nơi nhận là chủ đầu tư hoặc tư vấn giám sát."),
        ("materialSamples.field.comment", "vi",
            "Ý kiến của CĐT hoặc TVGS",
            "Ý kiến của chủ đầu tư hoặc tư vấn giám sát"),
        ("materialSamples.field.confirmation", "vi",
            "Tệp xác nhận của CĐT hoặc TVGS",
            "Tệp xác nhận của chủ đầu tư hoặc tư vấn giám sát"),
        ("materialSamples.recipient.Consultant", "en",
            "Supervision consultant (TVGS)",
            "Supervision consultant"),
        ("materialSamples.recipient.Consultant", "ja",
            "監理コンサルタント（TVGS）",
            "監理コンサルタント"),
        ("materialSamples.recipient.Consultant", "vi",
            "Tư vấn giám sát (TVGS)",
            "Tư vấn giám sát"),
        ("materialSamples.recipient.Consultant", "zh",
            "监理顾问（TVGS）",
            "监理顾问"),
        ("materialSamples.recipient.Owner", "en",
            "Owner (CĐT)",
            "Owner"),
        ("materialSamples.recipient.Owner", "ja",
            "施主（CĐT）",
            "施主"),
        ("materialSamples.recipient.Owner", "vi",
            "Chủ đầu tư (CĐT)",
            "Chủ đầu tư"),
        ("materialSamples.recipient.Owner", "zh",
            "业主（CĐT）",
            "业主"),
        ("materialSamples.status.Submitted", "vi",
            "Đã trình CĐT",
            "Đã trình chủ đầu tư"),
        ("materialSamples.submitted", "vi",
            "Đã trình mẫu. Nhớ ghi kết quả khi CĐT hoặc TVGS trả lời.",
            "Đã trình mẫu. Nhớ ghi kết quả khi chủ đầu tư hoặc tư vấn giám sát trả lời."),
        ("notification.construction.materialSample.overdue.body", "vi",
            "Dự án {{projectCode}}: {{name}}. Cần có ý kiến của CĐT hoặc TVGS trước ngày {{needByDate}}. Hãy nhắc bên nhận hoặc cập nhật kết quả.",
            "Dự án {{projectCode}}: {{name}}. Cần có ý kiến của chủ đầu tư hoặc tư vấn giám sát trước ngày {{needByDate}}. Hãy nhắc bên nhận hoặc cập nhật kết quả."),
        ("rbac.perm.construction.material-samples.manage.description", "vi",
            "Lập phiếu, trình mẫu cho CĐT hoặc TVGS, ghi kết quả kèm tệp xác nhận và hủy phiếu nháp.",
            "Lập phiếu, trình mẫu cho chủ đầu tư hoặc tư vấn giám sát, ghi kết quả kèm tệp xác nhận và hủy phiếu nháp."),
        ("rbac.perm.construction.qa-qc.site-check.label", "vi",
            "Chỉ huy trưởng kiểm tra hồ sơ chất lượng và làm việc với CĐT",
            "Chỉ huy trưởng kiểm tra hồ sơ chất lượng và làm việc với chủ đầu tư"),
        ("rbac.role.SITE_QS.description", "vi",
            "Khối lượng với CĐT và thầu phụ, phát sinh (VO), RFI và đề xuất nguồn lực tại công trường.",
            "Khối lượng với chủ đầu tư và thầu phụ, phát sinh (VO), RFI và đề xuất nguồn lực tại công trường."),
        ("siteSubmittals.description", "vi",
            "Theo dõi từng bản shop drawing của công trình: kế hoạch trình, ngày trình thật, ý kiến của CĐT hoặc TVGS, ngày duyệt và những người đã nhận bản duyệt.",
            "Theo dõi từng bản shop drawing của công trình: kế hoạch trình, ngày trình thật, ý kiến của chủ đầu tư hoặc tư vấn giám sát, ngày duyệt và những người đã nhận bản duyệt."),
        ("siteSubmittals.dialog.changes", "vi",
            "Ghi ý kiến sửa của CĐT hoặc TVGS",
            "Ghi ý kiến sửa của chủ đầu tư hoặc tư vấn giám sát"),
        ("siteSubmittals.emptyManage", "vi",
            "Dự án chưa có shop drawing nào trong sổ. Chọn \"Thêm dòng kế hoạch\" để lập bản NICON hoặc thầu phụ sẽ trình, hoặc \"Ghi bản phát hành\" cho bản CĐT hay TVGS đã phát.",
            "Dự án chưa có shop drawing nào trong sổ. Chọn \"Thêm dòng kế hoạch\" để lập bản NICON hoặc thầu phụ sẽ trình, hoặc \"Ghi bản phát hành\" cho bản chủ đầu tư hay tư vấn giám sát đã phát."),
        ("siteSubmittals.error.issuedNotResubmittable", "vi",
            "Bản do CĐT hoặc TVGS phát hành không trình lại được. Cần bản mới thì dùng \"Ghi bản phát hành\" để thêm một dòng.",
            "Bản do chủ đầu tư hoặc tư vấn giám sát phát hành không trình lại được. Cần bản mới thì dùng \"Ghi bản phát hành\" để thêm một dòng."),
        ("siteSubmittals.error.sourceInvalid", "vi",
            "Nguồn bản vẽ không dùng được ở bước này. Bản NICON hoặc thầu phụ lập dòng kế hoạch; bản CĐT hoặc TVGS phát hành thì dùng \"Ghi bản phát hành\".",
            "Nguồn bản vẽ không dùng được ở bước này. Bản NICON hoặc thầu phụ lập dòng kế hoạch; bản chủ đầu tư hoặc tư vấn giám sát phát hành thì dùng \"Ghi bản phát hành\"."),
        ("siteSubmittals.field.approvedFile", "vi",
            "Bản có xác nhận của CĐT hoặc TVGS",
            "Bản có xác nhận của chủ đầu tư hoặc tư vấn giám sát"),
        ("siteSubmittals.field.recipient", "vi",
            "Nơi nhận (CĐT hoặc TVGS)",
            "Nơi nhận (chủ đầu tư hoặc tư vấn giám sát)"),
        ("siteSubmittals.field.reviewedAt", "vi",
            "Ngày CĐT hoặc TVGS xét duyệt",
            "Ngày chủ đầu tư hoặc tư vấn giám sát xét duyệt"),
        ("siteSubmittals.flow", "vi",
            "Lập dòng kế hoạch, trình CĐT hoặc TVGS, ghi ý kiến hoặc ghi duyệt kèm bản có xác nhận, rồi phân phối cho người thi công. Bản bị thay thế thì thu hồi.",
            "Lập dòng kế hoạch, trình chủ đầu tư hoặc tư vấn giám sát, ghi ý kiến hoặc ghi duyệt kèm bản có xác nhận, rồi phân phối cho người thi công. Bản bị thay thế thì thu hồi."),
        ("siteSubmittals.source.Consultant", "vi",
            "TVGS",
            "Tư vấn giám sát"),
        ("siteSubmittals.source.Owner", "vi",
            "CĐT",
            "Chủ đầu tư"),
    ];

    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        foreach (var (key, lang, old, updated) in Changes) Replace(migrationBuilder, key, lang, old, updated);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        foreach (var (key, lang, old, updated) in Changes) Replace(migrationBuilder, key, lang, updated, old);
    }

    private static void Replace(MigrationBuilder migrationBuilder, string key, string lang, string from, string to) =>
        migrationBuilder.Sql($"""
            UPDATE translations SET Value = {Sql(to)}, UpdatedAt = SYSUTCDATETIME()
            WHERE [Key] = {Sql(key)} AND LanguageCode = {Sql(lang)} AND Value COLLATE Latin1_General_100_BIN2 = {Sql(from)};
            """);

    private static string Sql(string value) => "N'" + value.Replace("'", "''") + "'";
}
