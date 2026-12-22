using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using NihomeBackend.Data;

#nullable disable

namespace nihomebackend.Migrations;

/// <summary>
/// Adds the operation manual and legal completion as-built groups, rewrites the gate 6 and 7 explanations and
/// renames the handover note field to trial run wording (#742).
/// A group that already exists is left as ADMIN set it; a text changes only while it still holds the old seed.
/// </summary>
[DbContext(typeof(AppDbContext))]
[Migration("20261222100000_CompletionDossierGroupsAndGateTexts")]
public partial class CompletionDossierGroupsAndGateTexts : Migration
{
    private static readonly (string Code, string Vi, string En, string Zh, string Ja, int Order)[] Groups =
    [
        ("OperationManual", "Tài liệu vận hành và bảo trì", "Operation and maintenance manuals", "运行维护手册", "運用保守マニュアル", 6),
        ("LegalCompletion", "Hồ sơ pháp lý hoàn công", "Completion legal documents", "竣工法律文件", "竣工法定書類", 7),
    ];

    public static readonly (string Key, string Lang, string Old, string New)[] Texts =
    [
        ("projectClosure.intro", "vi",
            "Cổng 6 là bước kiểm tra cuối của công trình (QT-06, bước 6). Quản lý dự án trình khi công trình đã bàn giao, mọi hợp đồng bán ra có thi công đã quyết toán hoặc thanh lý và mọi hợp đồng mua vào chưa hủy đã quyết toán hoặc thanh lý. Người trình chọn một người duyệt. Khi người đó duyệt, hạn bảo hành bắt đầu tính từ ngày duyệt.",
            "Cổng 6 là bước kiểm tra cuối của công trình (QT-06, bước 6). Quản lý dự án trình khi công trình đã bàn giao, đủ các nhóm hồ sơ hoàn công bắt buộc đã duyệt, không còn lỗi tồn đọng chưa xác minh, và mọi hợp đồng bán ra có thi công cùng mọi hợp đồng mua vào chưa hủy đã quyết toán hoặc thanh lý. Người trình chọn một người duyệt. Khi người đó duyệt, hạn bảo hành bắt đầu tính từ ngày duyệt. Dự án chỉ bán thiết kế, xin phép, tư vấn hoặc cung cấp thì không áp dụng cổng này."),
        ("projectClosure.intro", "en",
            "Gate 6 is the final check of the works (QT-06, step 6). The project manager submits it once the works are handed over, every sale contract with construction is settled or liquidated, and every purchase contract that is not cancelled is settled or liquidated. The submitter picks one approver. When that person approves, the warranty starts counting from the approval day.",
            "Gate 6 is the final check of the works (QT-06, step 6). The project manager submits it once the works are handed over, every required as-built group is approved, no punch item is left unverified, and every sale contract with construction and every purchase contract that is not cancelled is settled or liquidated. The submitter picks one approver. When that person approves, the warranty starts counting from the approval day. A project that sells only design, permit, consulting or supply work has no gate 6."),
        ("projectClosure.intro", "zh",
            "第 6 关是工程的最终检查（QT-06，第 6 步）。工程交接完毕、所有含施工的销售合同已结算或清算、所有未取消的采购合同已结算或清算后，由项目经理提交，并选择一位审批人。审批人批准后，保修期自批准日起算。",
            "第 6 关是工程的最终检查（QT-06，第 6 步）。工程已交接、必需的竣工资料组全部获批、没有未经核实的遗留缺陷，且所有含施工的销售合同和所有未取消的采购合同都已结算或清算后，由项目经理提交，并选择一位审批人。审批人批准后，保修期自批准日起算。仅销售设计、报批、咨询或供货的项目不适用本关。"),
        ("projectClosure.intro", "ja",
            "ゲート6は工事の最終確認です（QT-06、ステップ6）。引渡しが済み、施工を含むすべての販売契約と、取消されていないすべての購入契約が精算または清算されたら、プロジェクトマネージャーが申請し、承認者を1人選びます。承認された日から保証期間が始まります。",
            "ゲート6は工事の最終確認です（QT-06、ステップ6）。引渡しが済み、必須の竣工書類グループがすべて承認され、未確認の残工事指摘がなく、施工を含むすべての販売契約と取消されていないすべての購入契約が精算または清算されたら、プロジェクトマネージャーが申請し、承認者を1人選びます。承認された日から保証期間が始まります。設計、許認可、コンサルティング、供給のみを販売するプロジェクトには適用されません。"),
        ("projectClosure.close.intro", "vi",
            "Cổng 7 đóng dự án (QT-07, bước 6). Quản lý dự án trình khi đã hết hạn bảo hành, mọi khoản thu và chi đã xong, không còn khiếu nại mở và đã ghi bài học kinh nghiệm. Người được chọn duyệt thì dự án chuyển sang Hoàn thành và chỉ xem được. Người giữ quyền duyệt cổng có thể mở lại dự án kèm lý do.",
            "Cổng 7 đóng dự án (QT-07, bước 6). Quản lý dự án trình khi đã hết hạn bảo hành, mọi đợt thu và đợt trả của hợp đồng đã thanh toán, không còn đề nghị thanh toán mở, mọi hợp đồng chưa hủy đã thanh lý, không còn khiếu nại mở và đã ghi bài học kinh nghiệm. Người được chọn duyệt thì dự án chuyển sang Hoàn thành và chỉ xem được. Người giữ quyền duyệt cổng có thể mở lại dự án kèm lý do."),
        ("projectClosure.close.intro", "en",
            "Gate 7 closes the project (QT-07, step 6). The project manager sends it when the warranty has ended, all money is collected and paid, no complaint is open and the lessons learned are written. When the chosen person approves, the project becomes Completed and read-only. A holder of the approve right can reopen it with a reason.",
            "Gate 7 closes the project (QT-07, step 6). The project manager sends it when the warranty has ended, every collection and payment instalment is paid, no payment request is open, every contract that is not cancelled is liquidated, no complaint is open and the lessons learned are written. When the chosen person approves, the project becomes Completed and read-only. A holder of the approve right can reopen it with a reason."),
        ("projectClosure.close.intro", "zh",
            "第 7 关用于关闭项目（QT-07，第 6 步）。项目经理在保修期结束、所有收款和付款已完成、没有未结投诉并已记录经验教训后提交。被选中的审批人通过后，项目变为“已完成”且只读。拥有审批权限的人可以填写原因重新开启项目。",
            "第 7 关用于关闭项目（QT-07，第 6 步）。项目经理在保修期结束、合同的所有收款和付款节点均已结清、没有未结付款申请、所有未取消的合同均已清算、没有未结投诉并已记录经验教训后提交。被选中的审批人通过后，项目变为“已完成”且只读。拥有审批权限的人可以填写原因重新开启项目。"),
        ("projectClosure.close.intro", "ja",
            "ゲート7はプロジェクトを完了する関門です（QT-07、ステップ6）。保証期間が終わり、すべての入金と支払いが済み、未解決のクレームがなく、教訓が記録された時点でプロジェクトマネージャーが申請します。選ばれた承認者が承認すると、プロジェクトは「完了」になり閲覧のみとなります。承認権限を持つ人は理由を添えて再開できます。",
            "ゲート7はプロジェクトを完了する関門です（QT-07、ステップ6）。保証期間が終わり、契約のすべての入金予定と支払予定が支払い済みで、未完了の支払申請がなく、取消されていないすべての契約が清算され、未解決のクレームがなく、教訓が記録された時点でプロジェクトマネージャーが申請します。選ばれた承認者が承認すると、プロジェクトは「完了」になり閲覧のみとなります。承認権限を持つ人は理由を添えて再開できます。"),
        ("handover.field.commissioningNotes", "vi", "Ghi chú commissioning", "Ghi chú chạy thử"),
        ("handover.field.commissioningNotes", "en", "Commissioning notes", "Trial run notes"),
        ("handover.field.commissioningNotes", "zh", "调试备注", "试运行备注"),
    ];

    protected override void Up(MigrationBuilder migrationBuilder)
    {
        foreach (var group in Groups)
        {
            migrationBuilder.Sql($"""
                INSERT INTO as_built_document_categories
                    (Code, Name, NameVi, NameEn, NameZh, NameJa, IsRequired, IsActive, SortOrder, CreatedAt, UpdatedAt)
                SELECT {Sql(group.Code)}, {Sql(group.Vi)}, {Sql(group.Vi)}, {Sql(group.En)}, {Sql(group.Zh)}, {Sql(group.Ja)},
                    1, 1, {group.Order}, SYSUTCDATETIME(), SYSUTCDATETIME()
                WHERE NOT EXISTS (SELECT 1 FROM as_built_document_categories WHERE Code = {Sql(group.Code)});
                """);
        }
        ApplyTexts(migrationBuilder, forward: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        foreach (var group in Groups)
        {
            migrationBuilder.Sql($"""
                DELETE FROM as_built_document_categories
                WHERE Code = {Sql(group.Code)}
                  AND NOT EXISTS (SELECT 1 FROM as_built_documents d WHERE d.CategoryId = as_built_document_categories.Id);
                """);
        }
        ApplyTexts(migrationBuilder, forward: false);
    }

    private static void ApplyTexts(MigrationBuilder migrationBuilder, bool forward)
    {
        foreach (var (key, lang, oldValue, newValue) in Texts)
        {
            var (from, to) = forward ? (oldValue, newValue) : (newValue, oldValue);
            migrationBuilder.Sql($"""
                UPDATE translations SET Value = {Sql(to)}, UpdatedAt = SYSUTCDATETIME()
                WHERE [Key] = {Sql(key)} AND LanguageCode = {Sql(lang)} AND Value COLLATE Latin1_General_100_BIN2 = {Sql(from)};
                """);
        }
    }

    private static string Sql(string value) => "N'" + value.Replace("'", "''") + "'";
}
