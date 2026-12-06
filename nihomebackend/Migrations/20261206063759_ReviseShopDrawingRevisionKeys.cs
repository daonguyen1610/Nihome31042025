using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace nihomebackend.Migrations
{
    /// <inheritdoc />
    public partial class ReviseShopDrawingRevisionKeys : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_shop_drawings_drawing_revisions_RevisionRecordId",
                table: "shop_drawings");

            migrationBuilder.DropIndex(
                name: "IX_shop_drawings_SupersedesShopDrawingId",
                table: "shop_drawings");

            migrationBuilder.CreateIndex(
                name: "IX_shop_drawings_SupersedesShopDrawingId",
                table: "shop_drawings",
                column: "SupersedesShopDrawingId",
                unique: true,
                filter: "[SupersedesShopDrawingId] IS NOT NULL AND [Status] <> 'Rejected'");

            migrationBuilder.AddForeignKey(
                name: "FK_shop_drawings_drawing_revisions_RevisionRecordId",
                table: "shop_drawings",
                column: "RevisionRecordId",
                principalTable: "drawing_revisions",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_shop_drawings_drawing_revisions_RevisionRecordId",
                table: "shop_drawings");

            migrationBuilder.DropIndex(
                name: "IX_shop_drawings_SupersedesShopDrawingId",
                table: "shop_drawings");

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
        }
    }
}
