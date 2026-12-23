using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace nihomebackend.Migrations
{
    /// <inheritdoc />
    public partial class AddPunchEvidenceAndPins : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "punch_evidence",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    PunchItemId = table.Column<int>(type: "int", nullable: false),
                    ProjectDocumentId = table.Column<long>(type: "bigint", nullable: false),
                    Sha256 = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    ReopenCycle = table.Column<int>(type: "int", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedByUserId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_punch_evidence", x => x.Id);
                    table.ForeignKey(
                        name: "FK_punch_evidence_project_documents_ProjectDocumentId",
                        column: x => x.ProjectDocumentId,
                        principalTable: "project_documents",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_punch_evidence_punch_items_PunchItemId",
                        column: x => x.PunchItemId,
                        principalTable: "punch_items",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_punch_evidence_users_CreatedByUserId",
                        column: x => x.CreatedByUserId,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "punch_pins",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    PunchItemId = table.Column<int>(type: "int", nullable: false),
                    IfcReleaseItemId = table.Column<int>(type: "int", nullable: false),
                    Page = table.Column<int>(type: "int", nullable: false),
                    X = table.Column<decimal>(type: "decimal(7,6)", precision: 7, scale: 6, nullable: false),
                    Y = table.Column<decimal>(type: "decimal(7,6)", precision: 7, scale: 6, nullable: false),
                    ReopenCycle = table.Column<int>(type: "int", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedByUserId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_punch_pins", x => x.Id);
                    table.ForeignKey(
                        name: "FK_punch_pins_ifc_release_items_IfcReleaseItemId",
                        column: x => x.IfcReleaseItemId,
                        principalTable: "ifc_release_items",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_punch_pins_punch_items_PunchItemId",
                        column: x => x.PunchItemId,
                        principalTable: "punch_items",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_punch_pins_users_CreatedByUserId",
                        column: x => x.CreatedByUserId,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_punch_evidence_CreatedByUserId",
                table: "punch_evidence",
                column: "CreatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_punch_evidence_ProjectDocumentId",
                table: "punch_evidence",
                column: "ProjectDocumentId");

            migrationBuilder.CreateIndex(
                name: "IX_punch_evidence_PunchItemId_ReopenCycle_Sha256",
                table: "punch_evidence",
                columns: new[] { "PunchItemId", "ReopenCycle", "Sha256" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_punch_pins_CreatedByUserId",
                table: "punch_pins",
                column: "CreatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_punch_pins_IfcReleaseItemId",
                table: "punch_pins",
                column: "IfcReleaseItemId");

            migrationBuilder.CreateIndex(
                name: "IX_punch_pins_PunchItemId",
                table: "punch_pins",
                column: "PunchItemId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "punch_evidence");

            migrationBuilder.DropTable(
                name: "punch_pins");
        }
    }
}
