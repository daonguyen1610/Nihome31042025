using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace nihomebackend.Migrations
{
    /// <inheritdoc />
    public partial class KpiPeriodPosition : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "RequireQuantitativeData",
                table: "kpi_settings",
                type: "bit",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<int>(
                name: "DepartmentRoleGroupId",
                table: "kpi_periods",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "KpiPositionId",
                table: "kpi_periods",
                type: "int",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_kpi_periods_KpiPositionId",
                table: "kpi_periods",
                column: "KpiPositionId");

            migrationBuilder.AddForeignKey(
                name: "FK_kpi_periods_kpi_positions_KpiPositionId",
                table: "kpi_periods",
                column: "KpiPositionId",
                principalTable: "kpi_positions",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            // Periods locked before the manager part existed were scored on the indicators alone.
            migrationBuilder.Sql(
                "UPDATE kpi_periods SET QuantitativeSharePercent = 100 WHERE Status = 'Locked' AND QuantitativeSharePercent IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_kpi_periods_kpi_positions_KpiPositionId",
                table: "kpi_periods");

            migrationBuilder.DropIndex(
                name: "IX_kpi_periods_KpiPositionId",
                table: "kpi_periods");

            migrationBuilder.DropColumn(
                name: "RequireQuantitativeData",
                table: "kpi_settings");

            migrationBuilder.DropColumn(
                name: "DepartmentRoleGroupId",
                table: "kpi_periods");

            migrationBuilder.DropColumn(
                name: "KpiPositionId",
                table: "kpi_periods");
        }
    }
}
