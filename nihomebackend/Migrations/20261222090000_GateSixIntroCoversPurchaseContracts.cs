using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using NihomeBackend.Data;

#nullable disable

namespace nihomebackend.Migrations;

/// <summary>
/// Gate 6 now also needs every purchase contract settled (#742), so its explanation changes.
/// A row changes only while it still holds the old seed text.
/// </summary>
[DbContext(typeof(AppDbContext))]
[Migration("20261222090000_GateSixIntroCoversPurchaseContracts")]
public partial class GateSixIntroCoversPurchaseContracts : Migration
{
    private static readonly (string Lang, string Old, string New)[] Changes =
    [
        ("vi",
            "Cổng 6 là bước kiểm tra cuối của công trình (QT-06, bước 6). Quản lý dự án trình khi công trình đã bàn giao và mọi hợp đồng bán ra có thi công đã quyết toán. Người trình chọn một người duyệt. Khi người đó duyệt, hạn bảo hành bắt đầu tính từ ngày duyệt.",
            "Cổng 6 là bước kiểm tra cuối của công trình (QT-06, bước 6). Quản lý dự án trình khi công trình đã bàn giao, mọi hợp đồng bán ra có thi công đã quyết toán hoặc thanh lý và mọi hợp đồng mua vào chưa hủy đã quyết toán hoặc thanh lý. Người trình chọn một người duyệt. Khi người đó duyệt, hạn bảo hành bắt đầu tính từ ngày duyệt."),
        ("en",
            "Gate 6 is the final check of the works (QT-06, step 6). The project manager submits it once the works are handed over and every sale contract with construction is settled. The submitter picks one approver. When that person approves, the warranty starts counting from the approval day.",
            "Gate 6 is the final check of the works (QT-06, step 6). The project manager submits it once the works are handed over, every sale contract with construction is settled or liquidated, and every purchase contract that is not cancelled is settled or liquidated. The submitter picks one approver. When that person approves, the warranty starts counting from the approval day."),
        ("zh",
            "第 6 关是工程的最终检查（QT-06，第 6 步）。工程交接完毕且所有含施工的销售合同结算后，由项目经理提交，并选择一位审批人。审批人批准后，保修期自批准日起算。",
            "第 6 关是工程的最终检查（QT-06，第 6 步）。工程交接完毕、所有含施工的销售合同已结算或清算、所有未取消的采购合同已结算或清算后，由项目经理提交，并选择一位审批人。审批人批准后，保修期自批准日起算。"),
        ("ja",
            "ゲート6は工事の最終確認です（QT-06、ステップ6）。引渡しが済み、施工を含むすべての販売契約が精算されたらプロジェクトマネージャーが申請し、承認者を1人選びます。承認された日から保証期間が始まります。",
            "ゲート6は工事の最終確認です（QT-06、ステップ6）。引渡しが済み、施工を含むすべての販売契約と、取消されていないすべての購入契約が精算または清算されたら、プロジェクトマネージャーが申請し、承認者を1人選びます。承認された日から保証期間が始まります。"),
    ];

    protected override void Up(MigrationBuilder migrationBuilder) => Apply(migrationBuilder, forward: true);

    protected override void Down(MigrationBuilder migrationBuilder) => Apply(migrationBuilder, forward: false);

    private static void Apply(MigrationBuilder migrationBuilder, bool forward)
    {
        foreach (var (lang, oldValue, newValue) in Changes)
        {
            var (from, to) = forward ? (oldValue, newValue) : (newValue, oldValue);
            migrationBuilder.Sql($"""
                UPDATE translations SET Value = {Sql(to)}, UpdatedAt = SYSUTCDATETIME()
                WHERE [Key] = N'projectClosure.intro' AND LanguageCode = {Sql(lang)} AND Value COLLATE Latin1_General_100_BIN2 = {Sql(from)};
                """);
        }
    }

    private static string Sql(string value) => "N'" + value.Replace("'", "''") + "'";
}
