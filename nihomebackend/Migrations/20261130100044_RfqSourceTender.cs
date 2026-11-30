using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace nihomebackend.Migrations
{
    /// <inheritdoc />
    public partial class RfqSourceTender : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "SourceTenderId",
                table: "rfqs",
                type: "int",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_rfqs_SourceTenderId",
                table: "rfqs",
                column: "SourceTenderId");

            migrationBuilder.AddForeignKey(
                name: "FK_rfqs_tenders_SourceTenderId",
                table: "rfqs",
                column: "SourceTenderId",
                principalTable: "tenders",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_rfqs_tenders_SourceTenderId",
                table: "rfqs");

            migrationBuilder.DropIndex(
                name: "IX_rfqs_SourceTenderId",
                table: "rfqs");

            migrationBuilder.DropColumn(
                name: "SourceTenderId",
                table: "rfqs");
        }
    }
}
