using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NihomeBackend.Migrations
{
    /// <inheritdoc />
    public partial class AddVendorApproval : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "ApprovedAt",
                table: "procurement_vendors",
                type: "datetime2",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "procurement_vendor_approval_events",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    VendorId = table.Column<int>(type: "int", nullable: false),
                    Approved = table.Column<bool>(type: "bit", nullable: false),
                    ActorUserId = table.Column<int>(type: "int", nullable: true),
                    At = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Note = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_procurement_vendor_approval_events", x => x.Id);
                    table.ForeignKey(
                        name: "FK_procurement_vendor_approval_events_procurement_vendors_VendorId",
                        column: x => x.VendorId,
                        principalTable: "procurement_vendors",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_procurement_vendor_approval_events_users_ActorUserId",
                        column: x => x.ActorUserId,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_procurement_vendor_approval_events_ActorUserId",
                table: "procurement_vendor_approval_events",
                column: "ActorUserId");

            migrationBuilder.CreateIndex(
                name: "IX_procurement_vendor_approval_events_VendorId",
                table: "procurement_vendor_approval_events",
                column: "VendorId");

            // Suppliers already in use stay usable. EXEC lets a generated script parse the new column.
            migrationBuilder.Sql("""
                EXEC(N'UPDATE procurement_vendors SET ApprovedAt = SYSUTCDATETIME() WHERE IsActive = 1;
                INSERT INTO procurement_vendor_approval_events (VendorId, Approved, ActorUserId, At, Note)
                SELECT Id, 1, NULL, ApprovedAt, N''Chuyển từ danh sách đang hoạt động, chưa có phiếu BB-10''
                FROM procurement_vendors WHERE ApprovedAt IS NOT NULL;');
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "procurement_vendor_approval_events");

            migrationBuilder.DropColumn(
                name: "ApprovedAt",
                table: "procurement_vendors");
        }
    }
}
