using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace nihomebackend.Migrations
{
    /// <inheritdoc />
    public partial class DesignRecordCancellation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_shop_drawings_SupersedesShopDrawingId",
                table: "shop_drawings");

            migrationBuilder.AddColumn<string>(
                name: "CancelReason",
                table: "shop_drawings",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CancelReason",
                table: "ifc_releases",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CancelReason",
                table: "concept_options",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CancelReason",
                table: "basic_design_docs",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_shop_drawings_SupersedesShopDrawingId",
                table: "shop_drawings",
                column: "SupersedesShopDrawingId",
                unique: true,
                filter: "[SupersedesShopDrawingId] IS NOT NULL AND [Status] <> 'Rejected' AND [Status] <> 'Cancelled'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_shop_drawings_SupersedesShopDrawingId",
                table: "shop_drawings");

            migrationBuilder.DropColumn(
                name: "CancelReason",
                table: "shop_drawings");

            migrationBuilder.DropColumn(
                name: "CancelReason",
                table: "ifc_releases");

            migrationBuilder.DropColumn(
                name: "CancelReason",
                table: "concept_options");

            migrationBuilder.DropColumn(
                name: "CancelReason",
                table: "basic_design_docs");

            migrationBuilder.CreateIndex(
                name: "IX_shop_drawings_SupersedesShopDrawingId",
                table: "shop_drawings",
                column: "SupersedesShopDrawingId",
                unique: true,
                filter: "[SupersedesShopDrawingId] IS NOT NULL AND [Status] <> 'Rejected'");
        }
    }
}
