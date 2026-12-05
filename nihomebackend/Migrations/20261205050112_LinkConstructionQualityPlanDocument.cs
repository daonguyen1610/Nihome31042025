using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace nihomebackend.Migrations
{
    /// <inheritdoc />
    public partial class LinkConstructionQualityPlanDocument : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "QualityPlanDocumentId",
                table: "construction_preparations",
                type: "bigint",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_construction_preparations_QualityPlanDocumentId",
                table: "construction_preparations",
                column: "QualityPlanDocumentId");

            migrationBuilder.AddForeignKey(
                name: "FK_construction_preparations_project_documents_QualityPlanDocumentId",
                table: "construction_preparations",
                column: "QualityPlanDocumentId",
                principalTable: "project_documents",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_construction_preparations_project_documents_QualityPlanDocumentId",
                table: "construction_preparations");

            migrationBuilder.DropIndex(
                name: "IX_construction_preparations_QualityPlanDocumentId",
                table: "construction_preparations");

            migrationBuilder.DropColumn(
                name: "QualityPlanDocumentId",
                table: "construction_preparations");
        }
    }
}
