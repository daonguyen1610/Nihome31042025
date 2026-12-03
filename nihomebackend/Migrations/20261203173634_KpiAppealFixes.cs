using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace nihomebackend.Migrations
{
    /// <inheritdoc />
    public partial class KpiAppealFixes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "ScoringUpdatedAt",
                table: "kpi_settings",
                type: "datetime2",
                nullable: false,
                defaultValue: new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified));
            migrationBuilder.Sql("UPDATE kpi_settings SET ScoringUpdatedAt = UpdatedAt;");

            // The web app fills {name}; these texts were seeded with {{name}}. An edited text without braces stays.
            migrationBuilder.Sql("""
                UPDATE translations SET Value = REPLACE(REPLACE(Value, '{{', '{'), '}}', '}')
                WHERE [Key] IN ('kpi.workTasks', 'kpi.exclusion.requestedBy', 'kpi.exclusion.decidedBy',
                    'kpi.complaint.help', 'kpi.complaint.resolvedBy') AND Value LIKE '%{{%';
                """);

            migrationBuilder.AddColumn<string>(
                name: "DefinitionNamesJson",
                table: "kpi_score_snapshots",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "RecordName",
                table: "kpi_exclusions",
                type: "nvarchar(max)",
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(300)",
                oldMaxLength: 300);

            migrationBuilder.AlterColumn<string>(
                name: "RecordCode",
                table: "kpi_exclusions",
                type: "nvarchar(max)",
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(100)",
                oldMaxLength: 100);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ScoringUpdatedAt",
                table: "kpi_settings");

            migrationBuilder.DropColumn(
                name: "DefinitionNamesJson",
                table: "kpi_score_snapshots");

            migrationBuilder.Sql("UPDATE kpi_exclusions SET RecordName = LEFT(RecordName, 300), RecordCode = LEFT(RecordCode, 100);");

            migrationBuilder.AlterColumn<string>(
                name: "RecordName",
                table: "kpi_exclusions",
                type: "nvarchar(300)",
                maxLength: 300,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(max)");

            migrationBuilder.AlterColumn<string>(
                name: "RecordCode",
                table: "kpi_exclusions",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(max)");
        }
    }
}
