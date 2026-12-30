using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace nihomebackend.Migrations
{
    /// <summary>
    /// Stores who sent a CM schedule for review (#938). The refusal text now names the sender and the delegate;
    /// TranslationSeeder only inserts missing keys, so a row changes only while it still holds the old seed text.
    /// </summary>
    public partial class CmBaselineSubmitter : Migration
    {
        private static readonly (string Lang, string Old, string New)[] Wording =
        [
        ("vi",
            "Người duyệt phải là PM được chỉ định và khác người lập; người kiểm tra phục hồi phải khác người giải trình.",
            "Người duyệt phải là PM được chỉ định hoặc người được PM ủy quyền, không phải người lập hay người gửi; người kiểm tra phục hồi phải khác người giải trình."),
        ("en",
            "The assigned PM must be distinct from the baseline author. Recovery reviewers must differ from the recovery author.",
            "Only the assigned PM or the PM's delegate can approve, never the author or the sender. Recovery reviewers must differ from the recovery author."),
        ("zh",
            "指定PM须不同于基准编制者；恢复计划审核者须不同于填报者。",
            "仅指定PM或其受托人可批准，且不能是基准的编制者或提交者；恢复计划审核者须不同于填报者。"),
        ("ja",
            "指定PMは基準作成者と異なる必要があります。回復計画も作成者以外が確認してください。",
            "承認できるのは指定PMまたはPMの代理人で、基準の作成者と送信者はできません。回復計画も作成者以外が確認してください。"),
        ];

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "SubmittedByUserId",
                table: "cm_schedule_baselines",
                type: "int",
                nullable: true);
            Rewrite(migrationBuilder, forward: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "SubmittedByUserId",
                table: "cm_schedule_baselines");
            Rewrite(migrationBuilder, forward: false);
        }

        private static void Rewrite(MigrationBuilder migrationBuilder, bool forward)
        {
            foreach (var (lang, old, fresh) in Wording)
            {
                var (from, to) = forward ? (old, fresh) : (fresh, old);
                migrationBuilder.Sql($"""
                    UPDATE translations SET Value = {Sql(to)}, UpdatedAt = SYSUTCDATETIME()
                    WHERE [Key] = N'cmSchedule.error.independentReview' AND LanguageCode = {Sql(lang)}
                        AND Value COLLATE Latin1_General_100_BIN2 = {Sql(from)};
                    """);
            }
        }

        private static string Sql(string value) => "N'" + value.Replace("'", "''") + "'";
    }
}
