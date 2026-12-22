using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace nihomebackend.Migrations
{
    /// <inheritdoc />
    public partial class AddBoqForecasts : Migration
    {
        // The seeders never overwrite a stored text. A value an ADMIN has edited no longer matches and stays.
        private static readonly (string Key, string Lang, string Old, string New)[] Bodies =
        [
        ("notification.procurement.boq-limit.orange.body", "vi",
            "Dự án {{projectCode}}: {{itemCode}} đã dùng {{used}}/{{approved}} {{unit}}, tính cả phần đang chờ. QS rà khối lượng còn cần đến khi xong hạng mục; nếu vượt, lập phát sinh (VO) ngay.",
            "Dự án {{projectCode}}: {{itemCode}} đã dùng {{used}}/{{approved}} {{unit}}, tính cả phần đang chờ. QS rà khối lượng còn cần đến khi xong hạng mục; nếu vượt, lập phát sinh (VO) ngay. QS công trường ghi dự báo ở trang BOQ nếu chưa có."),
        ("notification.procurement.boq-limit.orange.body", "en",
            "Project {{projectCode}}: {{itemCode}} has used {{used}}/{{approved}} {{unit}}, including pending requests. QS: check the quantity still needed to finish the item; if it exceeds the BOQ, raise a variation order (VO) now.",
            "Project {{projectCode}}: {{itemCode}} has used {{used}}/{{approved}} {{unit}}, including pending requests. QS: check the quantity still needed to finish the item; if it exceeds the BOQ, raise a variation order (VO) now. Site QS: record the forecast on the BOQ page if there is none."),
        ("notification.procurement.boq-limit.orange.body", "zh",
            "项目 {{projectCode}}：{{itemCode}} 已使用 {{used}}/{{approved}} {{unit}}（含待审批部分）。请 QS 核对完成该分项还需的数量；如超出，请立即编制变更单 (VO)。",
            "项目 {{projectCode}}：{{itemCode}} 已使用 {{used}}/{{approved}} {{unit}}（含待审批部分）。请 QS 核对完成该分项还需的数量；如超出，请立即编制变更单 (VO)。如尚无预测，请现场 QS 在 BOQ 页面登记。"),
        ("notification.procurement.boq-limit.orange.body", "ja",
            "プロジェクト {{projectCode}}：{{itemCode}} は承認待ちを含め {{used}}/{{approved}} {{unit}} を使用しました。QS は完了までの必要数量を確認し、超える場合はすぐに変更指示 (VO) を作成してください。",
            "プロジェクト {{projectCode}}：{{itemCode}} は承認待ちを含め {{used}}/{{approved}} {{unit}} を使用しました。QS は完了までの必要数量を確認し、超える場合はすぐに変更指示 (VO) を作成してください。予測がない場合は、現場 QS が BOQ ページで登録してください。"),
        ("notification.procurement.boq-limit.red.body", "vi",
            "Dự án {{projectCode}}: phiếu {{requestCode}} còn khối lượng vượt BOQ ở mã {{itemCodes}} nên chưa được trình. Lập phát sinh (VO) cho phần còn thiếu.",
            "Dự án {{projectCode}}: phiếu {{requestCode}} còn khối lượng vượt BOQ ở mã {{itemCodes}} nên chưa được trình. Lập phát sinh (VO) cho phần còn thiếu. QS công trường ghi dự báo ở trang BOQ nếu chưa có."),
        ("notification.procurement.boq-limit.red.body", "en",
            "Project {{projectCode}}: {{requestCode}} has quantity over the BOQ for {{itemCodes}} that has not been submitted. Raise a variation order (VO) for the shortfall.",
            "Project {{projectCode}}: {{requestCode}} has quantity over the BOQ for {{itemCodes}} that has not been submitted. Raise a variation order (VO) for the shortfall. Site QS: record the forecast on the BOQ page if there is none."),
        ("notification.procurement.boq-limit.red.body", "zh",
            "项目 {{projectCode}}：{{requestCode}} 中 {{itemCodes}} 超出 BOQ 的数量尚未提交。请为缺口编制变更单 (VO)。",
            "项目 {{projectCode}}：{{requestCode}} 中 {{itemCodes}} 超出 BOQ 的数量尚未提交。请为缺口编制变更单 (VO)。如尚无预测，请现场 QS 在 BOQ 页面登记。"),
        ("notification.procurement.boq-limit.red.body", "ja",
            "プロジェクト {{projectCode}}：{{requestCode}} の {{itemCodes}} は BOQ を超える数量が未提出です。不足分の変更指示 (VO) を作成してください。",
            "プロジェクト {{projectCode}}：{{requestCode}} の {{itemCodes}} は BOQ を超える数量が未提出です。不足分の変更指示 (VO) を作成してください。予測がない場合は、現場 QS が BOQ ページで登録してください。"),
        ];

        private static readonly (string Code, string Old, string New)[] Descriptions =
        [
        ("procurement.boq-limit.orange",
            "Chỉ huy trưởng, QS, PM và người mua hàng được báo khi một dòng BOQ dùng từ 95%.",
            "Chỉ huy trưởng, QS, PM, người mua hàng và người có quyền ghi dự báo được báo khi một dòng BOQ dùng từ 95%."),
        ("procurement.boq-limit.red",
            "Chỉ huy trưởng, QS, PM, người mua hàng và Phòng CM được báo khi một phần yêu cầu vật tư vượt BOQ và phải chờ phát sinh.",
            "Chỉ huy trưởng, QS, PM, người mua hàng, Phòng CM và người có quyền ghi dự báo được báo khi một phần yêu cầu vật tư vượt BOQ và phải chờ phát sinh."),
        ];

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "project_boq_forecasts",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    OperationalProjectId = table.Column<int>(type: "int", nullable: false),
                    ItemCode = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    Unit = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Quantity = table.Column<decimal>(type: "decimal(18,6)", precision: 18, scale: 6, nullable: false),
                    UsedQuantity = table.Column<decimal>(type: "decimal(18,6)", precision: 18, scale: 6, nullable: false),
                    ApprovedQuantity = table.Column<decimal>(type: "decimal(18,6)", precision: 18, scale: 6, nullable: false),
                    RecordedByUserId = table.Column<int>(type: "int", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_project_boq_forecasts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_project_boq_forecasts_operational_projects_OperationalProjectId",
                        column: x => x.OperationalProjectId,
                        principalTable: "operational_projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_project_boq_forecasts_users_RecordedByUserId",
                        column: x => x.RecordedByUserId,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_project_boq_forecasts_OperationalProjectId_ItemCode_Id",
                table: "project_boq_forecasts",
                columns: new[] { "OperationalProjectId", "ItemCode", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_project_boq_forecasts_RecordedByUserId",
                table: "project_boq_forecasts",
                column: "RecordedByUserId");

            foreach (var (key, lang, old, updated) in Bodies) ReplaceBody(migrationBuilder, key, lang, old, updated);
            foreach (var (code, old, updated) in Descriptions) ReplaceDescription(migrationBuilder, code, old, updated);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "project_boq_forecasts");

            foreach (var (key, lang, old, updated) in Bodies) ReplaceBody(migrationBuilder, key, lang, updated, old);
            foreach (var (code, old, updated) in Descriptions) ReplaceDescription(migrationBuilder, code, updated, old);
        }

        private static void ReplaceBody(MigrationBuilder migrationBuilder, string key, string lang, string from, string to) =>
            migrationBuilder.Sql($"""
                UPDATE translations SET Value = {Sql(to)}, UpdatedAt = SYSUTCDATETIME()
                WHERE [Key] = {Sql(key)} AND LanguageCode = {Sql(lang)} AND Value COLLATE Latin1_General_100_BIN2 = {Sql(from)};
                """);

        private static void ReplaceDescription(MigrationBuilder migrationBuilder, string code, string from, string to) =>
            migrationBuilder.Sql($"""
                UPDATE notification_templates SET AdminDescription = {Sql(to)}
                WHERE Code = {Sql(code)} AND AdminDescription COLLATE Latin1_General_100_BIN2 = {Sql(from)};
                """);

        private static string Sql(string value) => "N\x27" + value.Replace("\x27", "\x27\x27") + "\x27";
    }
}
