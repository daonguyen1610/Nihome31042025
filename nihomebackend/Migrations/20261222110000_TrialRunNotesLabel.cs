using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using NihomeBackend.Data;

#nullable disable

namespace nihomebackend.Migrations;

/// <summary>
/// Renames the handover note field to trial run wording (#742). A separate migration, because databases already ran
/// 20261222100000. A text changes only while it still holds the old seed.
/// </summary>
[DbContext(typeof(AppDbContext))]
[Migration("20261222110000_TrialRunNotesLabel")]
public partial class TrialRunNotesLabel : Migration
{
    public static readonly (string Key, string Lang, string Old, string New)[] Texts =
    [
        ("handover.field.commissioningNotes", "vi", "Ghi chú commissioning", "Ghi chú chạy thử"),
        ("handover.field.commissioningNotes", "en", "Commissioning notes", "Trial run notes"),
        ("handover.field.commissioningNotes", "zh", "调试备注", "试运行备注"),
    ];

    protected override void Up(MigrationBuilder migrationBuilder) =>
        CompletionDossierGroupsAndGateTexts.ApplyTexts(migrationBuilder, Texts, forward: true);

    protected override void Down(MigrationBuilder migrationBuilder) =>
        CompletionDossierGroupsAndGateTexts.ApplyTexts(migrationBuilder, Texts, forward: false);
}
