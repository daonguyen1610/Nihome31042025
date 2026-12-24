using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NihomeBackend.Migrations
{
    /// <inheritdoc />
    public partial class AddContractAppendixArchive : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ArchiveReason",
                table: "contract_appendices",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ArchivedAt",
                table: "contract_appendices",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ArchivedByUserId",
                table: "contract_appendices",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ArchivedFromStatus",
                table: "contract_appendices",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "RestoreUntil",
                table: "contract_appendices",
                type: "datetime2",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_contract_appendices_ArchivedByUserId",
                table: "contract_appendices",
                column: "ArchivedByUserId");

            migrationBuilder.AddForeignKey(
                name: "FK_contract_appendices_users_ArchivedByUserId",
                table: "contract_appendices",
                column: "ArchivedByUserId",
                principalTable: "users",
                principalColumn: "Id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Dropping the columns would leave archived appendices with no way back.
            migrationBuilder.Sql(
                "IF EXISTS (SELECT 1 FROM contract_appendices WHERE Status = N'Archived') " +
                "THROW 50000, 'Restore or purge archived appendices before downgrading.', 1;");

            migrationBuilder.DropForeignKey(
                name: "FK_contract_appendices_users_ArchivedByUserId",
                table: "contract_appendices");

            migrationBuilder.DropIndex(
                name: "IX_contract_appendices_ArchivedByUserId",
                table: "contract_appendices");

            migrationBuilder.DropColumn(
                name: "ArchiveReason",
                table: "contract_appendices");

            migrationBuilder.DropColumn(
                name: "ArchivedAt",
                table: "contract_appendices");

            migrationBuilder.DropColumn(
                name: "ArchivedByUserId",
                table: "contract_appendices");

            migrationBuilder.DropColumn(
                name: "ArchivedFromStatus",
                table: "contract_appendices");

            migrationBuilder.DropColumn(
                name: "RestoreUntil",
                table: "contract_appendices");
        }
    }
}
