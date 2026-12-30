using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using NihomeBackend.Data;

#nullable disable

namespace nihomebackend.Migrations;

/// <summary>
/// The CM control tab and the design plan tab were renamed (#950). TranslationSeeder only inserts
/// missing keys, so a row changes here only while it still holds the old seed text.
/// </summary>
[DbContext(typeof(AppDbContext))]
[Migration("20261230160000_CmScheduleTabWording")]
public partial class CmScheduleTabWording : Migration
{
    private static readonly (string Key, string Lang, string Old, string New)[] Changes =
    [
        ("nav.constructionTasks", "vi",
            "Tiến độ Gantt",
            "Kiểm soát tiến độ"),
        ("nav.constructionTasks", "en",
            "Gantt schedule",
            "Progress control"),
        ("nav.constructionTasks", "zh",
            "甘特进度",
            "进度控制"),
        ("nav.constructionTasks", "ja",
            "ガント工程表",
            "進捗管理"),
        ("constructionTasks.menu", "vi",
            "Tiến độ Gantt",
            "Kiểm soát tiến độ"),
        ("constructionTasks.menu", "en",
            "Gantt schedule",
            "Progress control"),
        ("constructionTasks.menu", "zh",
            "甘特进度",
            "进度控制"),
        ("constructionTasks.menu", "ja",
            "ガント工程表",
            "進捗管理"),
        ("scheduleUx.state.Published", "vi",
            "Kế hoạch đã được phát hành. Chỉ huy trưởng được phân công cập nhật thực tế ở từng công việc bên dưới.",
            "Kế hoạch đã được phát hành. Chỉ huy trưởng được phân công báo cáo tiến độ thực tế ở tab Kiểm soát tiến độ."),
        ("scheduleUx.state.Published", "en",
            "This plan is published. The assigned site manager can report actual progress on the tasks below.",
            "This plan is published. The assigned site manager reports actual progress on the Progress control tab."),
        ("scheduleUx.state.Published", "zh",
            "计划已发布，指定现场负责人可在下方任务中更新实际进度。",
            "计划已发布。指定的现场负责人可在进度控制选项卡中填报实际进度。"),
        ("scheduleUx.state.Published", "ja",
            "公開済みの計画です。担当現場責任者は下の作業から実績を報告できます。",
            "計画が公開されました。担当の現場責任者は進捗管理タブで実績を報告します。"),
        ("designProjects.detail.switch.design", "vi",
            "Tổng quan và các giai đoạn thiết kế",
            "Tổng quan, kế hoạch và các giai đoạn thiết kế"),
        ("designProjects.detail.switch.design", "en",
            "Overview and design stages",
            "Overview, work plan and design stages"),
        ("designProjects.detail.switch.design", "zh",
            "概览与设计阶段",
            "概览、工作计划与设计阶段"),
        ("designProjects.detail.switch.design", "ja",
            "概要と設計段階",
            "概要、作業計画、設計段階"),
        ("designProjects.detail.switch.coordination", "vi",
            "Đội ngũ, tiến độ, trình duyệt, tài liệu",
            "Đội ngũ, trình duyệt và tài liệu"),
        ("designProjects.detail.switch.coordination", "en",
            "Team, schedule, reviews, documents",
            "Team, reviews and documents"),
        ("designProjects.detail.switch.coordination", "zh",
            "团队、进度、审阅、文档",
            "团队、审阅和文档"),
        ("designProjects.detail.switch.coordination", "ja",
            "チーム、スケジュール、レビュー、資料",
            "チーム、レビュー、資料"),
        ("designProjects.detail.help.design", "vi",
            "Tổng quan, các giai đoạn thiết kế và phát hành IFC. Đội ngũ, tiến độ, trình duyệt và tài liệu nằm ở trang còn lại: bấm nút ở góc phải.",
            "Xem tổng quan, lập kế hoạch công việc và theo dõi các giai đoạn thiết kế đến khi phát hành IFC. Dùng nút ở góc phải để xem đội ngũ, trình duyệt và tài liệu."),
        ("designProjects.detail.help.design", "en",
            "Overview, design stages and IFC release. Team, schedule, reviews and documents are on the other page: use the button at the top right.",
            "View the overview, plan work and track design stages through IFC release. Use the button at the top right for the team, reviews and documents."),
        ("designProjects.detail.help.design", "zh",
            "概览、设计阶段和IFC发布。团队、进度、审阅和文档在另一页：点击右上角按钮。",
            "查看概览、安排工作并跟踪设计阶段直至发布IFC。点击右上角按钮查看团队、审阅和文档。"),
        ("designProjects.detail.help.design", "ja",
            "概要、設計段階、IFC発行。チーム、スケジュール、レビュー、資料は別ページにあります。右上のボタンから移動します。",
            "概要を確認し、作業を計画してIFC発行までの設計段階を追跡します。チーム、レビュー、資料は右上のボタンから開けます。"),
        ("designProjects.detail.help.coordination", "vi",
            "Đội ngũ, tiến độ, trình duyệt và tài liệu của hồ sơ. Tổng quan và các giai đoạn thiết kế nằm ở trang còn lại: bấm nút ở góc phải.",
            "Xem đội ngũ, trình duyệt và tài liệu của hồ sơ. Dùng nút ở góc phải để xem tổng quan, kế hoạch công việc và các giai đoạn thiết kế."),
        ("designProjects.detail.help.coordination", "en",
            "Team, schedule, reviews and documents of this dossier. Overview and design stages are on the other page: use the button at the top right.",
            "View the team, reviews and documents. Use the button at the top right for the overview, work plan and design stages."),
        ("designProjects.detail.help.coordination", "zh",
            "本档案的团队、进度、审阅和文档。概览与设计阶段在另一页：点击右上角按钮。",
            "查看团队、审阅和文档。点击右上角按钮查看概览、工作计划和设计阶段。"),
        ("designProjects.detail.help.coordination", "ja",
            "この案件のチーム、スケジュール、レビュー、資料。概要と設計段階は別ページにあります。右上のボタンから移動します。",
            "チーム、レビュー、資料を確認します。概要、作業計画、設計段階は右上のボタンから開けます。"),
        ("designProjects.detail.tab.schedule", "vi",
            "Tiến độ",
            "Lập kế hoạch công việc"),
        ("designProjects.detail.tab.schedule", "en",
            "Schedule",
            "Plan work"),
        ("designProjects.detail.tab.schedule", "zh",
            "进度",
            "制定工作计划"),
        ("designProjects.detail.tab.schedule", "ja",
            "スケジュール",
            "作業計画の作成"),
        ("notification.design-task.assigned.body", "vi",
            "“{{taskTitle}}”, hạn kế hoạch {{plannedEnd}}. Mở tab Tiến độ, bấm Bắt đầu làm khi bắt tay vào việc.",
            "“{{taskTitle}}”, hạn kế hoạch {{plannedEnd}}. Mở tab Lập kế hoạch công việc, bấm Bắt đầu làm khi bắt tay vào việc."),
        ("notification.design-task.assigned.body", "en",
            "“{{taskTitle}}”, planned finish {{plannedEnd}}. Open the Schedule tab and press Start when you begin.",
            "“{{taskTitle}}”, planned finish {{plannedEnd}}. Open the Plan work tab and press Start when you begin."),
        ("notification.design-task.assigned.body", "zh",
            "“{{taskTitle}}”，计划完成 {{plannedEnd}}。开始工作时请打开进度标签并点击开始。",
            "“{{taskTitle}}”，计划完成 {{plannedEnd}}。开始工作时请打开制定工作计划标签并点击开始。"),
        ("notification.design-task.assigned.body", "ja",
            "「{{taskTitle}}」、予定終了 {{plannedEnd}}。着手時は進捗タブを開いて開始を押してください。",
            "「{{taskTitle}}」、予定終了 {{plannedEnd}}。着手時は作業計画の作成タブを開いて開始を押してください。"),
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
