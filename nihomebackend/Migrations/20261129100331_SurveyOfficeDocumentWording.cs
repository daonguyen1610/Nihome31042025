using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace nihomebackend.Migrations
{
    /// <summary>
    /// Survey files now include Word and Excel documents (NICON feedback row 28). TranslationSeeder
    /// only inserts missing keys, so the two hints that list the accepted formats are updated here.
    /// </summary>
    public partial class SurveyOfficeDocumentWording : Migration
    {
        internal static readonly (string Key, string Lang, string Old, string New)[] Changes =
        [
            ("surveys.media.uploadHint", "vi",
                "Hỗ trợ JPG, JPEG, PNG, HEIC, MP4, MOV, PDF, DWG và RVT; tối đa 100 MiB mỗi tệp.",
                "Hỗ trợ ảnh JPG, JPEG, PNG, HEIC; video MP4, MOV; tài liệu PDF, Word (DOC, DOCX), Excel (XLS, XLSX); bản vẽ DWG và RVT; tối đa 100 MiB mỗi tệp."),
            ("surveys.media.uploadHint", "en",
                "Supports JPG, JPEG, PNG, HEIC, MP4, MOV, PDF, DWG and RVT; up to 100 MiB per file.",
                "Supports JPG, JPEG, PNG and HEIC photos; MP4 and MOV videos; PDF, Word (DOC, DOCX) and Excel (XLS, XLSX) documents; DWG and RVT drawings; up to 100 MiB per file."),
            ("surveys.media.uploadHint", "zh",
                "支持 JPG、JPEG、PNG、HEIC、MP4、MOV、PDF、DWG 和 RVT；每个文件最大 100 MiB。",
                "支持 JPG、JPEG、PNG、HEIC 照片；MP4、MOV 视频；PDF、Word（DOC、DOCX）、Excel（XLS、XLSX）文档；DWG 和 RVT 图纸；每个文件最大 100 MiB。"),
            ("surveys.media.uploadHint", "ja",
                "JPG、JPEG、PNG、HEIC、MP4、MOV、PDF、DWG、RVT に対応。1 ファイル最大 100 MiB。",
                "写真 JPG、JPEG、PNG、HEIC、動画 MP4、MOV、文書 PDF、Word（DOC、DOCX）、Excel（XLS、XLSX）、図面 DWG、RVT に対応。1 ファイル最大 100 MiB。"),
            ("surveys.media.validation.format", "vi",
                "Định dạng không được hỗ trợ. Chỉ chấp nhận JPG, JPEG, PNG, HEIC, MP4, MOV, PDF, DWG hoặc RVT.",
                "Định dạng không được hỗ trợ. Chỉ chấp nhận JPG, JPEG, PNG, HEIC, MP4, MOV, PDF, Word (DOC, DOCX), Excel (XLS, XLSX), DWG hoặc RVT."),
            ("surveys.media.validation.format", "en",
                "Unsupported format. Use JPG, JPEG, PNG, HEIC, MP4, MOV, PDF, DWG or RVT.",
                "Unsupported format. Use JPG, JPEG, PNG, HEIC, MP4, MOV, PDF, Word (DOC, DOCX), Excel (XLS, XLSX), DWG or RVT."),
            ("surveys.media.validation.format", "zh",
                "不支持此格式。仅接受 JPG、JPEG、PNG、HEIC、MP4、MOV、PDF、DWG 或 RVT。",
                "不支持此格式。仅接受 JPG、JPEG、PNG、HEIC、MP4、MOV、PDF、Word（DOC、DOCX）、Excel（XLS、XLSX）、DWG 或 RVT。"),
            ("surveys.media.validation.format", "ja",
                "未対応の形式です。JPG、JPEG、PNG、HEIC、MP4、MOV、PDF、DWG、RVT を使用してください。",
                "未対応の形式です。JPG、JPEG、PNG、HEIC、MP4、MOV、PDF、Word（DOC、DOCX）、Excel（XLS、XLSX）、DWG、RVT を使用してください。"),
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
