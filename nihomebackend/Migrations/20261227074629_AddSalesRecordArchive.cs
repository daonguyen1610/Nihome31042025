using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NihomeBackend.Migrations
{
    /// <inheritdoc />
    public partial class AddSalesRecordArchive : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ArchiveReason",
                table: "quotes",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ArchivedAt",
                table: "quotes",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ArchivedByUserId",
                table: "quotes",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "RestoreUntil",
                table: "quotes",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ArchiveReason",
                table: "opportunities",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ArchivedAt",
                table: "opportunities",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ArchivedByUserId",
                table: "opportunities",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "RestoreUntil",
                table: "opportunities",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ArchiveReason",
                table: "leads",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ArchivedAt",
                table: "leads",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ArchivedByUserId",
                table: "leads",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "RestoreUntil",
                table: "leads",
                type: "datetime2",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_quotes_ArchivedByUserId",
                table: "quotes",
                column: "ArchivedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_opportunities_ArchivedByUserId",
                table: "opportunities",
                column: "ArchivedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_leads_ArchivedByUserId",
                table: "leads",
                column: "ArchivedByUserId");

            migrationBuilder.AddForeignKey(
                name: "FK_leads_users_ArchivedByUserId",
                table: "leads",
                column: "ArchivedByUserId",
                principalTable: "users",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_opportunities_users_ArchivedByUserId",
                table: "opportunities",
                column: "ArchivedByUserId",
                principalTable: "users",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_quotes_users_ArchivedByUserId",
                table: "quotes",
                column: "ArchivedByUserId",
                principalTable: "users",
                principalColumn: "Id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Dropping the columns would put archived records back on the sales lists with no trace.
            foreach (var table in new[] { "leads", "opportunities", "quotes" })
                migrationBuilder.Sql(
                    $"IF EXISTS (SELECT 1 FROM [{table}] WHERE [ArchivedAt] IS NOT NULL) " +
                    $"THROW 51000, 'Archived rows exist in {table}. Restore or purge them before rolling back.', 1;");

            migrationBuilder.DropForeignKey(
                name: "FK_leads_users_ArchivedByUserId",
                table: "leads");

            migrationBuilder.DropForeignKey(
                name: "FK_opportunities_users_ArchivedByUserId",
                table: "opportunities");

            migrationBuilder.DropForeignKey(
                name: "FK_quotes_users_ArchivedByUserId",
                table: "quotes");

            migrationBuilder.DropIndex(
                name: "IX_quotes_ArchivedByUserId",
                table: "quotes");

            migrationBuilder.DropIndex(
                name: "IX_opportunities_ArchivedByUserId",
                table: "opportunities");

            migrationBuilder.DropIndex(
                name: "IX_leads_ArchivedByUserId",
                table: "leads");

            migrationBuilder.DropColumn(
                name: "ArchiveReason",
                table: "quotes");

            migrationBuilder.DropColumn(
                name: "ArchivedAt",
                table: "quotes");

            migrationBuilder.DropColumn(
                name: "ArchivedByUserId",
                table: "quotes");

            migrationBuilder.DropColumn(
                name: "RestoreUntil",
                table: "quotes");

            migrationBuilder.DropColumn(
                name: "ArchiveReason",
                table: "opportunities");

            migrationBuilder.DropColumn(
                name: "ArchivedAt",
                table: "opportunities");

            migrationBuilder.DropColumn(
                name: "ArchivedByUserId",
                table: "opportunities");

            migrationBuilder.DropColumn(
                name: "RestoreUntil",
                table: "opportunities");

            migrationBuilder.DropColumn(
                name: "ArchiveReason",
                table: "leads");

            migrationBuilder.DropColumn(
                name: "ArchivedAt",
                table: "leads");

            migrationBuilder.DropColumn(
                name: "ArchivedByUserId",
                table: "leads");

            migrationBuilder.DropColumn(
                name: "RestoreUntil",
                table: "leads");
        }
    }
}
