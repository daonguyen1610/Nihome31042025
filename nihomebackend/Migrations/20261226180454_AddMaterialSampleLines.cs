using System;
using Microsoft.EntityFrameworkCore.Migrations;
using NihomeBackend.Data;

#nullable disable

namespace NihomeBackend.Migrations
{
    /// <inheritdoc />
    public partial class AddMaterialSampleLines : Migration
    {
        // The seeder only inserts missing keys, so reworded texts need an update. ADMIN edits are kept.
        private static readonly (string Key, string Lang, string Old, string New)[] Texts =
        [
            ("materialSamples.boqLinesHint", "vi", "Không bắt buộc. Chọn các dòng BOQ dùng vật tư này (tối đa 50) để yêu cầu vật tư hiện cảnh báo khi mẫu chưa được duyệt.", "Chọn hạng mục BOQ dùng vật tư này nếu muốn hiện cảnh báo khi mẫu chưa được duyệt. Mỗi phiếu có tối đa 50 liên kết."),
            ("materialSamples.boqLinesHint", "en", "Optional. Pick the BOQ lines that use this material (up to 50) so material requests warn while the sample is not approved.", "Select BOQ items to show a warning until approval. Each slip allows up to 50 links."),
            ("materialSamples.boqLinesHint", "zh", "可选。选择使用该材料的 BOQ 行（最多 50 行），样品未获批准时，领料申请会显示警告。", "选择使用此材料的清单项，样品获批前将显示提醒。每张单最多关联50项。"),
            ("materialSamples.boqLinesHint", "ja", "任意です。この材料を使う BOQ 行を最大 50 件まで選ぶと、サンプルが未承認の間、資材依頼に警告が表示されます。", "BOQ項目を選ぶと承認まで警告が表示されます。関連付けは1票につき50件までです。"),
            ("materialSamples.error.fieldInvalid", "vi", "Giá trị nhập vào quá dài hoặc không hợp lệ. Rút gọn rồi lưu lại.", "Kiểm tra giá trị và độ dài của trường này."),
            ("materialSamples.error.fieldInvalid", "en", "A value is too long or not valid. Shorten it and save again.", "Check the value and length of this field."),
            ("materialSamples.error.fieldInvalid", "zh", "输入值过长或无效。请缩短后重新保存。", "请检查此字段的值和长度。"),
            ("materialSamples.error.fieldInvalid", "ja", "入力値が長すぎるか無効です。短くして保存し直してください。", "この項目の値と長さを確認してください。"),
            ("materialSamples.error.resultInvalid", "vi", "Chọn kết quả Đạt, Đạt có ý kiến hoặc Không đạt.", "Chọn đúng một kết quả cho mỗi dòng của lần trình hiện tại."),
            ("materialSamples.error.resultInvalid", "en", "Choose Passed, Passed with comments or Failed.", "Choose one result for each line in the current submission."),
            ("materialSamples.error.resultInvalid", "zh", "请选择合格、有条件合格或不合格。", "请为本次提交的每一行选择一个结果。"),
            ("materialSamples.error.resultInvalid", "ja", "合格、条件付き合格、不合格のいずれかを選択してください。", "今回の提出分の各行に結果を1つずつ選択してください。"),
            ("materialSamples.error.boqLineInvalid", "vi", "Dòng BOQ không thuộc BOQ thi công đã duyệt hiện tại của dự án, bị trùng hoặc quá 50 dòng. Chọn lại.", "Mỗi phiếu gắn tối đa 50 liên kết BOQ. Không chọn trùng trong một dòng. Chỉ thêm hạng mục từ BOQ đã duyệt hiện hành."),
            ("materialSamples.error.boqLineInvalid", "en", "A BOQ line is not in the project's current approved construction BOQ, is repeated, or exceeds 50 lines. Choose again.", "Use up to 50 BOQ links per slip. Select each item once per line. Add items from the current approved BOQ."),
            ("materialSamples.error.boqLineInvalid", "zh", "BOQ 行不属于项目当前已批准的施工 BOQ、重复或超过 50 行。请重新选择。", "每张单最多关联50项清单。同一行不可重复选择。新增项须来自当前已批准的清单。"),
            ("materialSamples.error.boqLineInvalid", "ja", "BOQ 行がプロジェクトの現行の承認済み施工 BOQ に含まれていない、重複している、または 50 行を超えています。選び直してください。", "1票につきBOQの関連付けは50件までです。同じ行に重複はできません。追加分は現行の承認済みBOQから選んでください。"),
            ("materialSamples.searchPlaceholder", "vi", "Số phiếu hoặc tên vật tư", "Số phiếu, mã hoặc tên vật tư"),
            ("materialSamples.searchPlaceholder", "en", "Slip number or material name", "Slip number, material code or name"),
            ("materialSamples.searchPlaceholder", "zh", "单号或材料名称", "单号、材料编码或名称"),
            ("materialSamples.searchPlaceholder", "ja", "票番号または材料名", "票番号、材料コードまたは材料名"),
        ];

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "material_sample_line_id",
                table: "material_sample_boq_lines",
                type: "int",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "material_sample_lines",
                columns: table => new
                {
                    id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    material_sample_id = table.Column<int>(type: "int", nullable: false),
                    line_number = table.Column<int>(type: "int", nullable: false),
                    material_code = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    specification = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    brand = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    origin = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    supplier = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    usage_location = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    contract_start_date = table.Column<DateTime>(type: "date", nullable: true),
                    planned_submit_date = table.Column<DateTime>(type: "date", nullable: true),
                    note = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_material_sample_lines", x => x.id);
                    table.CheckConstraint("CK_material_sample_lines_line_number", "[line_number] BETWEEN 1 AND 50");
                    table.ForeignKey(
                        name: "FK_material_sample_lines_material_samples_material_sample_id",
                        column: x => x.material_sample_id,
                        principalTable: "material_samples",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "material_sample_round_lines",
                columns: table => new
                {
                    id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    round_id = table.Column<int>(type: "int", nullable: false),
                    boq_item_codes = table.Column<string>(type: "nvarchar(max)", maxLength: 4500, nullable: false),
                    result = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    result_comment = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    line_number = table.Column<int>(type: "int", nullable: false),
                    material_code = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    specification = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    brand = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    origin = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    supplier = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    usage_location = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    contract_start_date = table.Column<DateTime>(type: "date", nullable: true),
                    planned_submit_date = table.Column<DateTime>(type: "date", nullable: true),
                    note = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_material_sample_round_lines", x => x.id);
                    table.CheckConstraint("CK_material_sample_round_lines_line_number", "[line_number] BETWEEN 1 AND 50");
                    table.ForeignKey(
                        name: "FK_material_sample_round_lines_material_sample_rounds_round_id",
                        column: x => x.round_id,
                        principalTable: "material_sample_rounds",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_material_sample_lines_material_sample_id_line_number",
                table: "material_sample_lines",
                columns: new[] { "material_sample_id", "line_number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_material_sample_round_lines_round_id_line_number",
                table: "material_sample_round_lines",
                columns: new[] { "round_id", "line_number" },
                unique: true);

            migrationBuilder.Sql(MaterialSampleLinesBackfill.Up);

            migrationBuilder.AlterColumn<int>(
                name: "material_sample_line_id",
                table: "material_sample_boq_lines",
                type: "int",
                nullable: false,
                oldClrType: typeof(int),
                oldType: "int",
                oldNullable: true);

            migrationBuilder.DropForeignKey(
                name: "FK_material_sample_boq_lines_material_samples_MaterialSampleId",
                table: "material_sample_boq_lines");

            migrationBuilder.DropForeignKey(
                name: "FK_material_sample_boq_lines_project_boq_lines_ProjectBoqLineId",
                table: "material_sample_boq_lines");

            migrationBuilder.DropIndex(
                name: "IX_material_sample_boq_lines_MaterialSampleId_ProjectBoqLineId",
                table: "material_sample_boq_lines");

            migrationBuilder.DropColumn(
                name: "MaterialSampleId",
                table: "material_sample_boq_lines");

            migrationBuilder.RenameColumn(
                name: "ProjectBoqLineId",
                table: "material_sample_boq_lines",
                newName: "project_boq_line_id");

            migrationBuilder.RenameIndex(
                name: "IX_material_sample_boq_lines_ProjectBoqLineId",
                table: "material_sample_boq_lines",
                newName: "IX_material_sample_boq_lines_project_boq_line_id");

            migrationBuilder.CreateIndex(
                name: "IX_material_sample_boq_lines_material_sample_line_id_project_boq_line_id",
                table: "material_sample_boq_lines",
                columns: new[] { "material_sample_line_id", "project_boq_line_id" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_material_sample_boq_lines_material_sample_lines_material_sample_line_id",
                table: "material_sample_boq_lines",
                column: "material_sample_line_id",
                principalTable: "material_sample_lines",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_material_sample_boq_lines_project_boq_lines_project_boq_line_id",
                table: "material_sample_boq_lines",
                column: "project_boq_line_id",
                principalTable: "project_boq_lines",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.DropColumn(
                name: "Brand",
                table: "material_samples");

            migrationBuilder.DropColumn(
                name: "ContractStartDate",
                table: "material_samples");

            migrationBuilder.DropColumn(
                name: "Name",
                table: "material_samples");

            migrationBuilder.DropColumn(
                name: "Origin",
                table: "material_samples");

            migrationBuilder.DropColumn(
                name: "PlannedSubmitDate",
                table: "material_samples");

            migrationBuilder.DropColumn(
                name: "Specification",
                table: "material_samples");

            migrationBuilder.DropColumn(
                name: "Supplier",
                table: "material_samples");

            migrationBuilder.DropColumn(
                name: "UsageLocation",
                table: "material_samples");

            migrationBuilder.DropColumn(
                name: "BoqItemCodes",
                table: "material_sample_rounds");

            migrationBuilder.DropColumn(
                name: "Brand",
                table: "material_sample_rounds");

            migrationBuilder.DropColumn(
                name: "ContractStartDate",
                table: "material_sample_rounds");

            migrationBuilder.DropColumn(
                name: "Name",
                table: "material_sample_rounds");

            migrationBuilder.DropColumn(
                name: "Origin",
                table: "material_sample_rounds");

            migrationBuilder.DropColumn(
                name: "PlannedSubmitDate",
                table: "material_sample_rounds");

            migrationBuilder.DropColumn(
                name: "ResultComment",
                table: "material_sample_rounds");

            migrationBuilder.DropColumn(
                name: "Specification",
                table: "material_sample_rounds");

            migrationBuilder.DropColumn(
                name: "Supplier",
                table: "material_sample_rounds");

            migrationBuilder.DropColumn(
                name: "UsageLocation",
                table: "material_sample_rounds");

            ReplaceTexts(migrationBuilder, down: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(MaterialSampleLinesBackfill.DownGuard);

            migrationBuilder.AddColumn<int>(
                name: "MaterialSampleId",
                table: "material_sample_boq_lines",
                type: "int",
                nullable: true);

            migrationBuilder.RenameColumn(
                name: "project_boq_line_id",
                table: "material_sample_boq_lines",
                newName: "ProjectBoqLineId");

            migrationBuilder.RenameIndex(
                name: "IX_material_sample_boq_lines_project_boq_line_id",
                table: "material_sample_boq_lines",
                newName: "IX_material_sample_boq_lines_ProjectBoqLineId");

            migrationBuilder.AddColumn<string>(
                name: "Brand",
                table: "material_samples",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTime>(
                name: "ContractStartDate",
                table: "material_samples",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Name",
                table: "material_samples",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Origin",
                table: "material_samples",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTime>(
                name: "PlannedSubmitDate",
                table: "material_samples",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Specification",
                table: "material_samples",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Supplier",
                table: "material_samples",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "UsageLocation",
                table: "material_samples",
                type: "nvarchar(300)",
                maxLength: 300,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "BoqItemCodes",
                table: "material_sample_rounds",
                type: "nvarchar(max)",
                maxLength: 4500,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Brand",
                table: "material_sample_rounds",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTime>(
                name: "ContractStartDate",
                table: "material_sample_rounds",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Name",
                table: "material_sample_rounds",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Origin",
                table: "material_sample_rounds",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTime>(
                name: "PlannedSubmitDate",
                table: "material_sample_rounds",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ResultComment",
                table: "material_sample_rounds",
                type: "nvarchar(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Specification",
                table: "material_sample_rounds",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Supplier",
                table: "material_sample_rounds",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "UsageLocation",
                table: "material_sample_rounds",
                type: "nvarchar(300)",
                maxLength: 300,
                nullable: false,
                defaultValue: "");

            migrationBuilder.Sql(MaterialSampleLinesBackfill.Down);

            migrationBuilder.AlterColumn<int>(
                name: "MaterialSampleId",
                table: "material_sample_boq_lines",
                type: "int",
                nullable: false,
                oldClrType: typeof(int),
                oldType: "int",
                oldNullable: true);

            migrationBuilder.DropForeignKey(
                name: "FK_material_sample_boq_lines_material_sample_lines_material_sample_line_id",
                table: "material_sample_boq_lines");

            migrationBuilder.DropForeignKey(
                name: "FK_material_sample_boq_lines_project_boq_lines_project_boq_line_id",
                table: "material_sample_boq_lines");

            migrationBuilder.DropIndex(
                name: "IX_material_sample_boq_lines_material_sample_line_id_project_boq_line_id",
                table: "material_sample_boq_lines");

            migrationBuilder.DropColumn(
                name: "material_sample_line_id",
                table: "material_sample_boq_lines");

            migrationBuilder.DropTable(
                name: "material_sample_lines");

            migrationBuilder.DropTable(
                name: "material_sample_round_lines");

            migrationBuilder.CreateIndex(
                name: "IX_material_sample_boq_lines_MaterialSampleId_ProjectBoqLineId",
                table: "material_sample_boq_lines",
                columns: new[] { "MaterialSampleId", "ProjectBoqLineId" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_material_sample_boq_lines_material_samples_MaterialSampleId",
                table: "material_sample_boq_lines",
                column: "MaterialSampleId",
                principalTable: "material_samples",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_material_sample_boq_lines_project_boq_lines_ProjectBoqLineId",
                table: "material_sample_boq_lines",
                column: "ProjectBoqLineId",
                principalTable: "project_boq_lines",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            ReplaceTexts(migrationBuilder, down: true);
        }

        private static void ReplaceTexts(MigrationBuilder migrationBuilder, bool down)
        {
            foreach (var (key, lang, old, updated) in Texts)
                migrationBuilder.Sql($"""
                    UPDATE translations SET Value = {Sql(down ? old : updated)}, UpdatedAt = SYSUTCDATETIME()
                    WHERE [Key] = {Sql(key)} AND LanguageCode = {Sql(lang)}
                        AND Value COLLATE Latin1_General_100_BIN2 = {Sql(down ? updated : old)};
                    """);
        }

        private static string Sql(string value) => "N'" + value.Replace("'", "''") + "'";
    }
}
