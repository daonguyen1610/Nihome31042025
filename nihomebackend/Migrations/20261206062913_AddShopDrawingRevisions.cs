using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace nihomebackend.Migrations
{
    /// <inheritdoc />
    public partial class AddShopDrawingRevisions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_shop_drawings_DesignProjectId_DrawingCode",
                table: "shop_drawings");

            migrationBuilder.AddColumn<int>(
                name: "RevisionNumber",
                table: "shop_drawings",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "RevisionRecordId",
                table: "shop_drawings",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "SupersededAt",
                table: "shop_drawings",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "SupersedesShopDrawingId",
                table: "shop_drawings",
                type: "int",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_shop_drawings_DesignProjectId_DrawingCode_RevisionNumber",
                table: "shop_drawings",
                columns: new[] { "DesignProjectId", "DrawingCode", "RevisionNumber" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_shop_drawings_RevisionRecordId",
                table: "shop_drawings",
                column: "RevisionRecordId");

            migrationBuilder.CreateIndex(
                name: "IX_shop_drawings_SupersedesShopDrawingId",
                table: "shop_drawings",
                column: "SupersedesShopDrawingId",
                unique: true,
                filter: "[SupersedesShopDrawingId] IS NOT NULL AND [Status] <> 'Released' AND [Status] <> 'Rejected'");

            migrationBuilder.AddForeignKey(
                name: "FK_shop_drawings_drawing_revisions_RevisionRecordId",
                table: "shop_drawings",
                column: "RevisionRecordId",
                principalTable: "drawing_revisions",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_shop_drawings_shop_drawings_SupersedesShopDrawingId",
                table: "shop_drawings",
                column: "SupersedesShopDrawingId",
                principalTable: "shop_drawings",
                principalColumn: "Id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_shop_drawings_drawing_revisions_RevisionRecordId",
                table: "shop_drawings");

            migrationBuilder.DropForeignKey(
                name: "FK_shop_drawings_shop_drawings_SupersedesShopDrawingId",
                table: "shop_drawings");

            migrationBuilder.DropIndex(
                name: "IX_shop_drawings_DesignProjectId_DrawingCode_RevisionNumber",
                table: "shop_drawings");

            migrationBuilder.DropIndex(
                name: "IX_shop_drawings_RevisionRecordId",
                table: "shop_drawings");

            migrationBuilder.DropIndex(
                name: "IX_shop_drawings_SupersedesShopDrawingId",
                table: "shop_drawings");

            migrationBuilder.DropColumn(
                name: "RevisionNumber",
                table: "shop_drawings");

            migrationBuilder.DropColumn(
                name: "RevisionRecordId",
                table: "shop_drawings");

            migrationBuilder.DropColumn(
                name: "SupersededAt",
                table: "shop_drawings");

            migrationBuilder.DropColumn(
                name: "SupersedesShopDrawingId",
                table: "shop_drawings");

            migrationBuilder.CreateIndex(
                name: "IX_shop_drawings_DesignProjectId_DrawingCode",
                table: "shop_drawings",
                columns: new[] { "DesignProjectId", "DrawingCode" },
                unique: true);
        }
    }
}
