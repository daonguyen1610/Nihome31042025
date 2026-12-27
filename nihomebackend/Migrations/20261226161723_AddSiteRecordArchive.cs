using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NihomeBackend.Migrations
{
    /// <inheritdoc />
    public partial class AddSiteRecordArchive : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ArchiveReason",
                table: "qa_qc_dossiers",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ArchivedAt",
                table: "qa_qc_dossiers",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ArchivedByUserId",
                table: "qa_qc_dossiers",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "RestoreUntil",
                table: "qa_qc_dossiers",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ArchiveReason",
                table: "punch_items",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ArchivedAt",
                table: "punch_items",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ArchivedByUserId",
                table: "punch_items",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "RestoreUntil",
                table: "punch_items",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ArchiveReason",
                table: "hse_violations",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ArchivedAt",
                table: "hse_violations",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ArchivedByUserId",
                table: "hse_violations",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "RestoreUntil",
                table: "hse_violations",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ArchiveReason",
                table: "construction_tasks",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ArchivedAt",
                table: "construction_tasks",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ArchivedByUserId",
                table: "construction_tasks",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "RestoreUntil",
                table: "construction_tasks",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ArchiveReason",
                table: "construction_resource_requests",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ArchivedAt",
                table: "construction_resource_requests",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ArchivedByUserId",
                table: "construction_resource_requests",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "RestoreUntil",
                table: "construction_resource_requests",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ArchiveReason",
                table: "construction_qs_batches",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ArchivedAt",
                table: "construction_qs_batches",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ArchivedByUserId",
                table: "construction_qs_batches",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "RestoreUntil",
                table: "construction_qs_batches",
                type: "datetime2",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_qa_qc_dossiers_ArchivedByUserId",
                table: "qa_qc_dossiers",
                column: "ArchivedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_punch_items_ArchivedByUserId",
                table: "punch_items",
                column: "ArchivedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_hse_violations_ArchivedByUserId",
                table: "hse_violations",
                column: "ArchivedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_construction_tasks_ArchivedByUserId",
                table: "construction_tasks",
                column: "ArchivedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_construction_resource_requests_ArchivedByUserId",
                table: "construction_resource_requests",
                column: "ArchivedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_construction_qs_batches_ArchivedByUserId",
                table: "construction_qs_batches",
                column: "ArchivedByUserId");

            migrationBuilder.AddForeignKey(
                name: "FK_construction_qs_batches_users_ArchivedByUserId",
                table: "construction_qs_batches",
                column: "ArchivedByUserId",
                principalTable: "users",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_construction_resource_requests_users_ArchivedByUserId",
                table: "construction_resource_requests",
                column: "ArchivedByUserId",
                principalTable: "users",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_construction_tasks_users_ArchivedByUserId",
                table: "construction_tasks",
                column: "ArchivedByUserId",
                principalTable: "users",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_hse_violations_users_ArchivedByUserId",
                table: "hse_violations",
                column: "ArchivedByUserId",
                principalTable: "users",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_punch_items_users_ArchivedByUserId",
                table: "punch_items",
                column: "ArchivedByUserId",
                principalTable: "users",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_qa_qc_dossiers_users_ArchivedByUserId",
                table: "qa_qc_dossiers",
                column: "ArchivedByUserId",
                principalTable: "users",
                principalColumn: "Id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Dropping the columns would put archived records back on the site lists with no trace.
            foreach (var table in new[] { "construction_tasks", "punch_items", "hse_violations", "qa_qc_dossiers",
                         "construction_resource_requests", "construction_qs_batches" })
                migrationBuilder.Sql(
                    $"IF EXISTS (SELECT 1 FROM [{table}] WHERE [ArchivedAt] IS NOT NULL) " +
                    $"THROW 51000, 'Archived rows exist in {table}. Restore or purge them before rolling back.', 1;");

            migrationBuilder.DropForeignKey(
                name: "FK_construction_qs_batches_users_ArchivedByUserId",
                table: "construction_qs_batches");

            migrationBuilder.DropForeignKey(
                name: "FK_construction_resource_requests_users_ArchivedByUserId",
                table: "construction_resource_requests");

            migrationBuilder.DropForeignKey(
                name: "FK_construction_tasks_users_ArchivedByUserId",
                table: "construction_tasks");

            migrationBuilder.DropForeignKey(
                name: "FK_hse_violations_users_ArchivedByUserId",
                table: "hse_violations");

            migrationBuilder.DropForeignKey(
                name: "FK_punch_items_users_ArchivedByUserId",
                table: "punch_items");

            migrationBuilder.DropForeignKey(
                name: "FK_qa_qc_dossiers_users_ArchivedByUserId",
                table: "qa_qc_dossiers");

            migrationBuilder.DropIndex(
                name: "IX_qa_qc_dossiers_ArchivedByUserId",
                table: "qa_qc_dossiers");

            migrationBuilder.DropIndex(
                name: "IX_punch_items_ArchivedByUserId",
                table: "punch_items");

            migrationBuilder.DropIndex(
                name: "IX_hse_violations_ArchivedByUserId",
                table: "hse_violations");

            migrationBuilder.DropIndex(
                name: "IX_construction_tasks_ArchivedByUserId",
                table: "construction_tasks");

            migrationBuilder.DropIndex(
                name: "IX_construction_resource_requests_ArchivedByUserId",
                table: "construction_resource_requests");

            migrationBuilder.DropIndex(
                name: "IX_construction_qs_batches_ArchivedByUserId",
                table: "construction_qs_batches");

            migrationBuilder.DropColumn(
                name: "ArchiveReason",
                table: "qa_qc_dossiers");

            migrationBuilder.DropColumn(
                name: "ArchivedAt",
                table: "qa_qc_dossiers");

            migrationBuilder.DropColumn(
                name: "ArchivedByUserId",
                table: "qa_qc_dossiers");

            migrationBuilder.DropColumn(
                name: "RestoreUntil",
                table: "qa_qc_dossiers");

            migrationBuilder.DropColumn(
                name: "ArchiveReason",
                table: "punch_items");

            migrationBuilder.DropColumn(
                name: "ArchivedAt",
                table: "punch_items");

            migrationBuilder.DropColumn(
                name: "ArchivedByUserId",
                table: "punch_items");

            migrationBuilder.DropColumn(
                name: "RestoreUntil",
                table: "punch_items");

            migrationBuilder.DropColumn(
                name: "ArchiveReason",
                table: "hse_violations");

            migrationBuilder.DropColumn(
                name: "ArchivedAt",
                table: "hse_violations");

            migrationBuilder.DropColumn(
                name: "ArchivedByUserId",
                table: "hse_violations");

            migrationBuilder.DropColumn(
                name: "RestoreUntil",
                table: "hse_violations");

            migrationBuilder.DropColumn(
                name: "ArchiveReason",
                table: "construction_tasks");

            migrationBuilder.DropColumn(
                name: "ArchivedAt",
                table: "construction_tasks");

            migrationBuilder.DropColumn(
                name: "ArchivedByUserId",
                table: "construction_tasks");

            migrationBuilder.DropColumn(
                name: "RestoreUntil",
                table: "construction_tasks");

            migrationBuilder.DropColumn(
                name: "ArchiveReason",
                table: "construction_resource_requests");

            migrationBuilder.DropColumn(
                name: "ArchivedAt",
                table: "construction_resource_requests");

            migrationBuilder.DropColumn(
                name: "ArchivedByUserId",
                table: "construction_resource_requests");

            migrationBuilder.DropColumn(
                name: "RestoreUntil",
                table: "construction_resource_requests");

            migrationBuilder.DropColumn(
                name: "ArchiveReason",
                table: "construction_qs_batches");

            migrationBuilder.DropColumn(
                name: "ArchivedAt",
                table: "construction_qs_batches");

            migrationBuilder.DropColumn(
                name: "ArchivedByUserId",
                table: "construction_qs_batches");

            migrationBuilder.DropColumn(
                name: "RestoreUntil",
                table: "construction_qs_batches");
        }
    }
}
