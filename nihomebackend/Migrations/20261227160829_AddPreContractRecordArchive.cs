using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NihomeBackend.Migrations
{
    /// <inheritdoc />
    public partial class AddPreContractRecordArchive : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ArchiveReason",
                table: "tenders",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ArchivedAt",
                table: "tenders",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ArchivedByUserId",
                table: "tenders",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "RestoreUntil",
                table: "tenders",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ArchiveReason",
                table: "surveys",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ArchivedAt",
                table: "surveys",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ArchivedByUserId",
                table: "surveys",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "RestoreUntil",
                table: "surveys",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ArchiveReason",
                table: "capability_documents",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ArchivedAt",
                table: "capability_documents",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ArchivedByUserId",
                table: "capability_documents",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "RestoreUntil",
                table: "capability_documents",
                type: "datetime2",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_tenders_ArchivedByUserId",
                table: "tenders",
                column: "ArchivedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_surveys_ArchivedByUserId",
                table: "surveys",
                column: "ArchivedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_capability_documents_ArchivedByUserId",
                table: "capability_documents",
                column: "ArchivedByUserId");

            migrationBuilder.AddForeignKey(
                name: "FK_capability_documents_users_ArchivedByUserId",
                table: "capability_documents",
                column: "ArchivedByUserId",
                principalTable: "users",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_surveys_users_ArchivedByUserId",
                table: "surveys",
                column: "ArchivedByUserId",
                principalTable: "users",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_tenders_users_ArchivedByUserId",
                table: "tenders",
                column: "ArchivedByUserId",
                principalTable: "users",
                principalColumn: "Id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_capability_documents_users_ArchivedByUserId",
                table: "capability_documents");

            migrationBuilder.DropForeignKey(
                name: "FK_surveys_users_ArchivedByUserId",
                table: "surveys");

            migrationBuilder.DropForeignKey(
                name: "FK_tenders_users_ArchivedByUserId",
                table: "tenders");

            migrationBuilder.DropIndex(
                name: "IX_tenders_ArchivedByUserId",
                table: "tenders");

            migrationBuilder.DropIndex(
                name: "IX_surveys_ArchivedByUserId",
                table: "surveys");

            migrationBuilder.DropIndex(
                name: "IX_capability_documents_ArchivedByUserId",
                table: "capability_documents");

            migrationBuilder.DropColumn(
                name: "ArchiveReason",
                table: "tenders");

            migrationBuilder.DropColumn(
                name: "ArchivedAt",
                table: "tenders");

            migrationBuilder.DropColumn(
                name: "ArchivedByUserId",
                table: "tenders");

            migrationBuilder.DropColumn(
                name: "RestoreUntil",
                table: "tenders");

            migrationBuilder.DropColumn(
                name: "ArchiveReason",
                table: "surveys");

            migrationBuilder.DropColumn(
                name: "ArchivedAt",
                table: "surveys");

            migrationBuilder.DropColumn(
                name: "ArchivedByUserId",
                table: "surveys");

            migrationBuilder.DropColumn(
                name: "RestoreUntil",
                table: "surveys");

            migrationBuilder.DropColumn(
                name: "ArchiveReason",
                table: "capability_documents");

            migrationBuilder.DropColumn(
                name: "ArchivedAt",
                table: "capability_documents");

            migrationBuilder.DropColumn(
                name: "ArchivedByUserId",
                table: "capability_documents");

            migrationBuilder.DropColumn(
                name: "RestoreUntil",
                table: "capability_documents");
        }
    }
}
