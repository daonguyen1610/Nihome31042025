using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace nihomebackend.Migrations
{
    /// <summary>
    /// A project's customer can no longer change while a tender hangs off it (NICON feedback row 35),
    /// so the refusal message now counts tenders. TranslationSeeder only inserts missing keys.
    /// </summary>
    public partial class ProjectCustomerTenderWording : Migration
    {
        internal static readonly (string Key, string Lang, string Old, string New)[] Changes =
        [
            ("operationalProjects.error.customerInUse", "vi",
                "Chưa đổi được khách hàng vì dự án đã có {opportunities} cơ hội, {quotes} báo giá, {contracts} hợp đồng, {designs} hồ sơ thiết kế của khách hàng hiện tại. Nếu chỉ nhập sai tên khách hàng, hãy sửa tên tại Quản lý Khách hàng. Nếu đúng là khách hàng khác, hãy xử lý các bản ghi trên (mở từ trang chi tiết dự án) rồi đổi lại.",
                "Chưa đổi được khách hàng vì dự án đã có {opportunities} cơ hội, {quotes} báo giá, {tenders} gói thầu, {contracts} hợp đồng, {designs} hồ sơ thiết kế của khách hàng hiện tại. Nếu chỉ nhập sai tên khách hàng, hãy sửa tên tại Quản lý Khách hàng. Nếu đúng là khách hàng khác, hãy xử lý các bản ghi trên (mở từ trang chi tiết dự án) rồi đổi lại."),
            ("operationalProjects.error.customerInUse", "en",
                "The customer cannot be changed: the project already has {opportunities} opportunities, {quotes} quotes, {contracts} contracts and {designs} design dossiers of the current customer. If only the customer's name is wrong, fix it in Customers. If it really is another customer, deal with those records first (open them from the project page).",
                "The customer cannot be changed: the project already has {opportunities} opportunities, {quotes} quotes, {tenders} tenders, {contracts} contracts and {designs} design dossiers of the current customer. If only the customer's name is wrong, fix it in Customers. If it really is another customer, deal with those records first (open them from the project page)."),
            ("operationalProjects.error.customerInUse", "zh",
                "暂不能更换客户：该项目已有当前客户的 {opportunities} 个商机、{quotes} 份报价、{contracts} 份合同和 {designs} 个设计档案。若只是客户名称填错，请在“客户管理”中修改名称；若确实是其他客户，请先处理上述记录（可在项目详情页打开）。",
                "暂不能更换客户：该项目已有当前客户的 {opportunities} 个商机、{quotes} 份报价、{tenders} 个投标、{contracts} 份合同和 {designs} 个设计档案。若只是客户名称填错，请在“客户管理”中修改名称；若确实是其他客户，请先处理上述记录（可在项目详情页打开）。"),
            ("operationalProjects.error.customerInUse", "ja",
                "顧客を変更できません。このプロジェクトには現在の顧客の商談 {opportunities} 件、見積 {quotes} 件、契約 {contracts} 件、設計書類 {designs} 件があります。顧客名の入力ミスだけなら「顧客管理」で名前を修正してください。本当に別の顧客の場合は、先にこれらの記録を処理してください（プロジェクト詳細から開けます）。",
                "顧客を変更できません。このプロジェクトには現在の顧客の商談 {opportunities} 件、見積 {quotes} 件、入札 {tenders} 件、契約 {contracts} 件、設計書類 {designs} 件があります。顧客名の入力ミスだけなら「顧客管理」で名前を修正してください。本当に別の顧客の場合は、先にこれらの記録を処理してください（プロジェクト詳細から開けます）。"),
        ];

        protected override void Up(MigrationBuilder migrationBuilder) => Apply(migrationBuilder, forward: true);

        protected override void Down(MigrationBuilder migrationBuilder) => Apply(migrationBuilder, forward: false);

        // Only untouched default text changes; wording an administrator edited stays.
        private static void Apply(MigrationBuilder migrationBuilder, bool forward)
        {
            foreach (var (key, lang, oldValue, newValue) in Changes)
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
}
