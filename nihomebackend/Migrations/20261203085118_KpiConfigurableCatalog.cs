using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace nihomebackend.Migrations
{
    /// <inheritdoc />
    public partial class KpiConfigurableCatalog : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_kpi_definitions_RoleCode_IsActive",
                table: "kpi_definitions");

            migrationBuilder.DropColumn(
                name: "RoleCode",
                table: "kpi_definitions");

            migrationBuilder.AddColumn<decimal>(
                name: "ZeroScoreValue",
                table: "kpi_score_snapshots",
                type: "decimal(18,4)",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "QuantitativeSharePercent",
                table: "kpi_periods",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "KpiPositionId",
                table: "kpi_definitions",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "SortOrder",
                table: "kpi_definitions",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<decimal>(
                name: "ZeroScoreValue",
                table: "kpi_definitions",
                type: "decimal(18,4)",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "kpi_manager_criteria",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Code = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    NameKey = table.Column<string>(type: "nvarchar(160)", maxLength: 160, nullable: false),
                    Weight = table.Column<decimal>(type: "decimal(5,4)", nullable: false),
                    SortOrder = table.Column<int>(type: "int", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedByUserId = table.Column<int>(type: "int", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_kpi_manager_criteria", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "kpi_manager_reviews",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    KpiPeriodId = table.Column<int>(type: "int", nullable: false),
                    ReviewerUserId = table.Column<int>(type: "int", nullable: false),
                    Score = table.Column<decimal>(type: "decimal(8,4)", nullable: false),
                    CriteriaJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Comment = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    ReviewedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_kpi_manager_reviews", x => x.Id);
                    table.ForeignKey(
                        name: "FK_kpi_manager_reviews_kpi_periods_KpiPeriodId",
                        column: x => x.KpiPeriodId,
                        principalTable: "kpi_periods",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_kpi_manager_reviews_users_ReviewerUserId",
                        column: x => x.ReviewerUserId,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "kpi_positions",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Code = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    NameKey = table.Column<string>(type: "nvarchar(160)", maxLength: 160, nullable: false),
                    SortOrder = table.Column<int>(type: "int", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    QuantitativeSharePercent = table.Column<int>(type: "int", nullable: true),
                    EvaluatorRoleCode = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedByUserId = table.Column<int>(type: "int", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_kpi_positions", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "kpi_settings",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    QuantitativeSharePercent = table.Column<int>(type: "int", nullable: false),
                    ScoreFloor = table.Column<decimal>(type: "decimal(8,4)", nullable: false),
                    ScoreCap = table.Column<decimal>(type: "decimal(8,4)", nullable: false),
                    LockDayOfMonth = table.Column<int>(type: "int", nullable: false),
                    AutoCalculationEnabled = table.Column<bool>(type: "bit", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedByUserId = table.Column<int>(type: "int", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_kpi_settings", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "kpi_position_roles",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    KpiPositionId = table.Column<int>(type: "int", nullable: false),
                    RoleCode = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_kpi_position_roles", x => x.Id);
                    table.ForeignKey(
                        name: "FK_kpi_position_roles_kpi_positions_KpiPositionId",
                        column: x => x.KpiPositionId,
                        principalTable: "kpi_positions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_kpi_definitions_KpiPositionId_IsActive",
                table: "kpi_definitions",
                columns: new[] { "KpiPositionId", "IsActive" });

            migrationBuilder.CreateIndex(
                name: "IX_kpi_manager_criteria_Code",
                table: "kpi_manager_criteria",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_kpi_manager_reviews_KpiPeriodId",
                table: "kpi_manager_reviews",
                column: "KpiPeriodId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_kpi_manager_reviews_ReviewerUserId",
                table: "kpi_manager_reviews",
                column: "ReviewerUserId");

            migrationBuilder.CreateIndex(
                name: "IX_kpi_position_roles_KpiPositionId",
                table: "kpi_position_roles",
                column: "KpiPositionId");

            migrationBuilder.CreateIndex(
                name: "IX_kpi_position_roles_RoleCode",
                table: "kpi_position_roles",
                column: "RoleCode",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_kpi_positions_Code",
                table: "kpi_positions",
                column: "Code",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_kpi_definitions_kpi_positions_KpiPositionId",
                table: "kpi_definitions",
                column: "KpiPositionId",
                principalTable: "kpi_positions",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "RoleCode",
                table: "kpi_definitions",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: false,
                defaultValue: "");

            // The old version reads one role per indicator and knows no DataError or SourceUnavailable.
            migrationBuilder.Sql("""
                UPDATE d SET RoleCode = r.RoleCode
                FROM kpi_definitions d
                CROSS APPLY (SELECT TOP 1 RoleCode FROM kpi_position_roles
                             WHERE KpiPositionId = d.KpiPositionId ORDER BY Id) r;
                UPDATE kpi_score_snapshots SET Status = 'MissingData'
                WHERE Status IN ('DataError', 'SourceUnavailable');
                """);

            migrationBuilder.DropForeignKey(
                name: "FK_kpi_definitions_kpi_positions_KpiPositionId",
                table: "kpi_definitions");

            migrationBuilder.DropTable(
                name: "kpi_manager_criteria");

            migrationBuilder.DropTable(
                name: "kpi_manager_reviews");

            migrationBuilder.DropTable(
                name: "kpi_position_roles");

            migrationBuilder.DropTable(
                name: "kpi_settings");

            migrationBuilder.DropTable(
                name: "kpi_positions");

            migrationBuilder.DropIndex(
                name: "IX_kpi_definitions_KpiPositionId_IsActive",
                table: "kpi_definitions");

            migrationBuilder.DropColumn(
                name: "ZeroScoreValue",
                table: "kpi_score_snapshots");

            migrationBuilder.DropColumn(
                name: "QuantitativeSharePercent",
                table: "kpi_periods");

            migrationBuilder.DropColumn(
                name: "KpiPositionId",
                table: "kpi_definitions");

            migrationBuilder.DropColumn(
                name: "SortOrder",
                table: "kpi_definitions");

            migrationBuilder.DropColumn(
                name: "ZeroScoreValue",
                table: "kpi_definitions");

            migrationBuilder.CreateIndex(
                name: "IX_kpi_definitions_RoleCode_IsActive",
                table: "kpi_definitions",
                columns: new[] { "RoleCode", "IsActive" });
        }
    }
}
