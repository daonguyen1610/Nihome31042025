using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using NihomeBackend.Data;

#nullable disable

namespace nihomebackend.Migrations
{
    /// <summary>
    /// TranslationSeeder only inserts missing keys, so the CRM wording of #955 would not reach
    /// an existing database. A row changes only while it still holds the earlier seed value.
    /// </summary>
    [DbContext(typeof(AppDbContext))]
    [Migration("20261231190000_SyncCrmQuoteTenderLabels")]
    public partial class SyncCrmQuoteTenderLabels : Migration
    {
        private sealed record Rename(string Key, string Language, string PreviousValue, string Value);

        private static readonly Rename[] Renames =
        [
            new("quoteLink.fromContract.description", "en", "Only quotes of the same customer (and opportunity, if set) that are Approved, Sent to customer, or Customer approved are listed.", "Only quotes of the same customer (and opportunity, if set) that are Approved, Sent to customer, or Closed are listed. A file quote only needs to be Approved."),
            new("quoteLink.fromContract.description", "ja", "同じ顧客（設定済みなら同じ商談）で、承認済み・顧客送付済み・顧客承認済みの見積のみ表示されます。", "同じ顧客（設定済みなら同じ商談）で、承認済み・顧客送付済み・成約の見積のみ表示されます。ファイル見積は承認済みのみで利用できます。"),
            new("quoteLink.fromContract.description", "vi", "Chỉ hiện báo giá của cùng khách hàng (và cùng cơ hội nếu hợp đồng đã có) ở trạng thái Đã duyệt, Đã gửi khách hoặc Khách đã đồng ý.", "Chỉ hiện báo giá của cùng khách hàng (và cùng cơ hội nếu hợp đồng đã có) ở trạng thái Đã duyệt, Đã gửi khách hoặc Đã chốt. Báo giá tệp chỉ cần Đã duyệt."),
            new("quoteLink.fromContract.description", "zh", "仅列出同一客户（及同一商机，如已设置）且状态为已批准、已发送客户或客户已同意的报价。", "仅列出同一客户（及同一商机，如已设置）且状态为已批准、已发送客户或已成交的报价。文件报价只需已批准。"),
            new("quotes.progress.done", "en", "The customer approved this quote. You can create a contract from it.", "The quote is closed."),
            new("quotes.progress.done", "ja", "顧客がこの見積を承認しました。この見積から契約を作成できます。", "見積は確定済みです。"),
            new("quotes.progress.done", "vi", "Khách đã duyệt báo giá. Có thể tạo hợp đồng từ báo giá này.", "Báo giá đã chốt."),
            new("quotes.progress.done", "zh", "客户已批准此报价，可据此创建合同。", "报价已结案。"),
            new("quotes.progress.doneWithContract", "en", "The customer approved this quote. Contract {number} was created from it.", "The quote closed with contract {number}."),
            new("quotes.progress.doneWithContract", "ja", "顧客がこの見積を承認しました。この見積から契約 {number} を作成済みです。", "見積は契約 {number} で確定しました。"),
            new("quotes.progress.doneWithContract", "vi", "Khách đã duyệt báo giá. Hợp đồng {number} đã được tạo từ báo giá này.", "Báo giá đã chốt với hợp đồng {number}."),
            new("quotes.progress.doneWithContract", "zh", "客户已批准此报价，已据此创建合同 {number}。", "报价已通过合同 {number} 结案。"),
            new("quotes.progress.next.customer", "en", "Next: when the customer replies, press Customer approved or Customer rejected.", "Link the quote to a contract if you proceed to signing. If the deal ends, mark it unsuccessful and enter the reason."),
            new("quotes.progress.next.customer", "ja", "次の作業：顧客から回答があれば「顧客承認」または「顧客却下」を押します。", "契約を進める場合は見積を契約に紐付けてください。終了する場合は不成立にして理由を入力してください。"),
            new("quotes.progress.next.customer", "vi", "Việc tiếp theo: khi khách phản hồi, bấm Khách duyệt hoặc Khách từ chối.", "Gắn báo giá vào hợp đồng nếu tiếp tục ký. Nếu dừng, chọn Không thành công và nhập lý do."),
            new("quotes.progress.next.customer", "zh", "下一步：客户回复后，点击“客户已批准”或“客户拒绝”。", "如继续签约，请将报价关联到合同。如停止，请标为未成功并填写原因。"),
            new("quotes.progress.step.customer", "en", "Customer decision", "Quote outcome"),
            new("quotes.progress.step.customer", "ja", "顧客の判断", "見積結果"),
            new("quotes.progress.step.customer", "vi", "Khách quyết định", "Kết quả báo giá"),
            new("quotes.progress.step.customer", "zh", "客户决定", "报价结果"),
            new("rbac.perm.work.packages.lead-department.description", "en", "Can be given their department's automatic bid-planning package.", "Can be assigned to lead their department's work packages."),
            new("rbac.perm.work.packages.lead-department.description", "ja", "自部署の自動作成の入札計画パッケージを担当できます。", "自部署のワークパッケージを担当できます。"),
            new("rbac.perm.work.packages.lead-department.description", "vi", "Được giao phụ trách gói kế hoạch dự thầu tự tạo cho phòng của mình.", "Có thể được giao phụ trách nhóm công việc của phòng."),
            new("rbac.perm.work.packages.lead-department.description", "zh", "可被分配本部门自动创建的投标计划工作包。", "可被指派负责本部门的工作包。"),
            new("tenders.detail.tab.checklist", "en", "Document checklist", "Tender plan"),
            new("tenders.detail.tab.checklist", "ja", "資料チェックリスト", "入札計画"),
            new("tenders.detail.tab.checklist", "vi", "Checklist hồ sơ", "Kế hoạch đấu thầu"),
            new("tenders.detail.tab.checklist", "zh", "资料清单", "投标计划"),
            new("tenders.field.customer", "en", "Customer", "Customer name"),
            new("tenders.field.customer", "ja", "顧客", "顧客名"),
            new("tenders.field.customer", "vi", "Chủ đầu tư", "Tên khách hàng"),
            new("tenders.field.customer", "zh", "客户", "客户名称"),
            new("tenders.field.deadline", "vi", "Deadline nộp", "Hạn nộp"),
            new("tenders.field.operationalProject", "en", "Shared project", "Project"),
            new("tenders.field.operationalProject", "ja", "共有プロジェクト", "プロジェクト"),
            new("tenders.field.operationalProject", "vi", "Dự án dùng chung", "Dự án"),
            new("tenders.field.operationalProject", "zh", "共享项目", "项目"),
            new("tenders.form.customerPlaceholder", "vi", "Chọn chủ đầu tư", "Chọn khách hàng"),
            new("tenders.form.customerRequired", "en", "Please pick a Customer.", "Select a customer."),
            new("tenders.form.customerRequired", "vi", "Vui lòng chọn Chủ đầu tư.", "Hãy chọn khách hàng."),
            new("tenders.plan.assignDepartment", "en", "Assign a department", "Assign work to a department"),
            new("tenders.plan.assignDepartment", "ja", "部門に割り当て", "部門に作業を割り当てる"),
            new("tenders.plan.assignDepartment", "vi", "Giao hồ sơ cho phòng ban", "Giao việc cho phòng ban"),
            new("tenders.plan.assignDepartment", "zh", "分配部门", "向部门分配工作"),
            new("tenders.detail.checklist.header.deadline", "vi", "Deadline nội bộ", "Hạn nội bộ"),
            new("tenders.detail.checklist.setDeadline", "vi", "Đặt deadline nội bộ", "Đặt hạn nội bộ"),
            new("tenders.detail.checklist.clearDeadline", "vi", "Bỏ deadline", "Bỏ hạn"),
            new("tenders.next.dossier.action", "vi", "Mở checklist", "Mở kế hoạch đấu thầu"),
            new("tenders.detail.checklist.deadlinePast", "vi", "Deadline nội bộ không được trước ngày hiện tại.", "Hạn nội bộ không được trước ngày hiện tại."),
            new("tenders.detail.checklist.deadlineAfterSubmission", "vi", "Deadline nội bộ không được sau deadline nộp thầu.", "Hạn nội bộ không được sau hạn nộp thầu."),
            new("tenders.form.deadlineRequired", "vi", "Deadline nộp phải là ngày trong tương lai.", "Hạn nộp phải là ngày trong tương lai."),
            new("tenders.form.invitationReceivedBeforeDeadline", "vi", "Ngày nhận hồ sơ mời thầu phải trước deadline nộp thầu.", "Ngày nhận hồ sơ mời thầu phải trước hạn nộp thầu."),
            new("tenders.detail.alert.deadlineNear", "vi", "Deadline nộp còn {days} ngày và checklist chưa hoàn tất ({percent}%). Ưu tiên hoàn thiện hồ sơ.", "Hạn nộp còn {days} ngày và kế hoạch đấu thầu chưa hoàn tất ({percent}%). Ưu tiên hoàn thiện hồ sơ."),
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
