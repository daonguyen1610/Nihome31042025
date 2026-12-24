using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NihomeBackend.Migrations
{
    /// <inheritdoc />
    public partial class AddConstructionRecordArchive : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_handover_records_OperationalProjectId",
                table: "handover_records");

            migrationBuilder.AddColumn<string>(
                name: "ArchiveReason",
                table: "handover_records",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ArchivedAt",
                table: "handover_records",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ArchivedByUserId",
                table: "handover_records",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "RestoreUntil",
                table: "handover_records",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RemoveReason",
                table: "as_built_documents",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "RemovedAt",
                table: "as_built_documents",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "RemovedByUserId",
                table: "as_built_documents",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "RestoreUntil",
                table: "as_built_documents",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ArchiveReason",
                table: "acceptance_records",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ArchivedAt",
                table: "acceptance_records",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ArchivedByUserId",
                table: "acceptance_records",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "RestoreUntil",
                table: "acceptance_records",
                type: "datetime2",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_handover_records_ArchivedByUserId",
                table: "handover_records",
                column: "ArchivedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_handover_records_OperationalProjectId",
                table: "handover_records",
                column: "OperationalProjectId",
                unique: true,
                filter: "[ArchivedAt] IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_as_built_documents_RemovedByUserId",
                table: "as_built_documents",
                column: "RemovedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_acceptance_records_ArchivedByUserId",
                table: "acceptance_records",
                column: "ArchivedByUserId");

            migrationBuilder.AddForeignKey(
                name: "FK_acceptance_records_users_ArchivedByUserId",
                table: "acceptance_records",
                column: "ArchivedByUserId",
                principalTable: "users",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_as_built_documents_users_RemovedByUserId",
                table: "as_built_documents",
                column: "RemovedByUserId",
                principalTable: "users",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_handover_records_users_ArchivedByUserId",
                table: "handover_records",
                column: "ArchivedByUserId",
                principalTable: "users",
                principalColumn: "Id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_acceptance_records_users_ArchivedByUserId",
                table: "acceptance_records");

            migrationBuilder.DropForeignKey(
                name: "FK_as_built_documents_users_RemovedByUserId",
                table: "as_built_documents");

            migrationBuilder.DropForeignKey(
                name: "FK_handover_records_users_ArchivedByUserId",
                table: "handover_records");

            migrationBuilder.DropIndex(
                name: "IX_handover_records_ArchivedByUserId",
                table: "handover_records");

            migrationBuilder.DropIndex(
                name: "IX_handover_records_OperationalProjectId",
                table: "handover_records");

            migrationBuilder.DropIndex(
                name: "IX_as_built_documents_RemovedByUserId",
                table: "as_built_documents");

            migrationBuilder.DropIndex(
                name: "IX_acceptance_records_ArchivedByUserId",
                table: "acceptance_records");

            migrationBuilder.DropColumn(
                name: "ArchiveReason",
                table: "handover_records");

            migrationBuilder.DropColumn(
                name: "ArchivedAt",
                table: "handover_records");

            migrationBuilder.DropColumn(
                name: "ArchivedByUserId",
                table: "handover_records");

            migrationBuilder.DropColumn(
                name: "RestoreUntil",
                table: "handover_records");

            migrationBuilder.DropColumn(
                name: "RemoveReason",
                table: "as_built_documents");

            migrationBuilder.DropColumn(
                name: "RemovedAt",
                table: "as_built_documents");

            migrationBuilder.DropColumn(
                name: "RemovedByUserId",
                table: "as_built_documents");

            migrationBuilder.DropColumn(
                name: "RestoreUntil",
                table: "as_built_documents");

            migrationBuilder.DropColumn(
                name: "ArchiveReason",
                table: "acceptance_records");

            migrationBuilder.DropColumn(
                name: "ArchivedAt",
                table: "acceptance_records");

            migrationBuilder.DropColumn(
                name: "ArchivedByUserId",
                table: "acceptance_records");

            migrationBuilder.DropColumn(
                name: "RestoreUntil",
                table: "acceptance_records");

            migrationBuilder.CreateIndex(
                name: "IX_handover_records_OperationalProjectId",
                table: "handover_records",
                column: "OperationalProjectId",
                unique: true);
        }
    }
}
