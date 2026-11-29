using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace nihomebackend.Migrations
{
    /// <summary>
    /// The whole system calls the shared record "Dự án" (NICON feedback row 3); one Japanese message
    /// still said 運営プロジェクト ("operational project"). TranslationSeeder only inserts missing keys.
    /// </summary>
    public partial class ProjectNameJapaneseWording : Migration
    {
        internal static readonly (string Key, string Lang, string Old, string New)[] Changes =
        [
            ("construction.common.noDesignProject", "ja",
                "この運営プロジェクトには設計プロジェクトが紐付いていないため、表示する作業がありません。運営プロジェクトの記録で設計プロジェクトを紐付けてください。",
                "このプロジェクトには設計プロジェクトが紐付いていないため、表示する作業がありません。プロジェクトの記録で設計プロジェクトを紐付けてください。"),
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
