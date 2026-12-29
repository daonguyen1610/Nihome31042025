using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace nihomebackend.Migrations
{
    /// <inheritdoc />
    public partial class CmScheduleVariationOrder : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "VariationOrderId",
                table: "cm_schedule_baselines",
                type: "int",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_cm_schedule_baselines_VariationOrderId",
                table: "cm_schedule_baselines",
                column: "VariationOrderId");

            migrationBuilder.AddForeignKey(
                name: "FK_cm_schedule_baselines_variation_orders_VariationOrderId",
                table: "cm_schedule_baselines",
                column: "VariationOrderId",
                principalTable: "variation_orders",
                principalColumn: "Id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_cm_schedule_baselines_variation_orders_VariationOrderId",
                table: "cm_schedule_baselines");

            migrationBuilder.DropIndex(
                name: "IX_cm_schedule_baselines_VariationOrderId",
                table: "cm_schedule_baselines");

            migrationBuilder.DropColumn(
                name: "VariationOrderId",
                table: "cm_schedule_baselines");
        }
    }
}
