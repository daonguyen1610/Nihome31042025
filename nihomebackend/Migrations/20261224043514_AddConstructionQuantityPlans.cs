using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NihomeBackend.Migrations
{
    /// <inheritdoc />
    public partial class AddConstructionQuantityPlans : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "construction_quantity_plans",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    OperationalProjectId = table.Column<int>(type: "int", nullable: false),
                    ContractId = table.Column<int>(type: "int", nullable: false),
                    Version = table.Column<int>(type: "int", nullable: false),
                    Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    DecisionNote = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    LockedBeforeMonth = table.Column<DateOnly>(type: "date", nullable: true),
                    CreatedByUserId = table.Column<int>(type: "int", nullable: false),
                    EditorUserIds = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    SubmittedByUserId = table.Column<int>(type: "int", nullable: true),
                    DecidedByUserId = table.Column<int>(type: "int", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    SubmittedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    PublishedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_construction_quantity_plans", x => x.Id);
                    table.ForeignKey(
                        name: "FK_construction_quantity_plans_operational_projects_OperationalProjectId",
                        column: x => x.OperationalProjectId,
                        principalTable: "operational_projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_construction_quantity_plans_users_CreatedByUserId",
                        column: x => x.CreatedByUserId,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_construction_quantity_plans_users_DecidedByUserId",
                        column: x => x.DecidedByUserId,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_construction_quantity_plans_users_SubmittedByUserId",
                        column: x => x.SubmittedByUserId,
                        principalTable: "users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "construction_quantity_plan_lines",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ConstructionQuantityPlanId = table.Column<int>(type: "int", nullable: false),
                    ItemCode = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    Unit = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false, collation: "Latin1_General_100_BIN2"),
                    Month = table.Column<DateOnly>(type: "date", nullable: false),
                    Quantity = table.Column<decimal>(type: "decimal(18,6)", precision: 18, scale: 6, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_construction_quantity_plan_lines", x => x.Id);
                    table.ForeignKey(
                        name: "FK_construction_quantity_plan_lines_construction_quantity_plans_ConstructionQuantityPlanId",
                        column: x => x.ConstructionQuantityPlanId,
                        principalTable: "construction_quantity_plans",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_construction_quantity_plan_lines_ConstructionQuantityPlanId_ItemCode_Unit_Month",
                table: "construction_quantity_plan_lines",
                columns: new[] { "ConstructionQuantityPlanId", "ItemCode", "Unit", "Month" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_construction_quantity_plans_CreatedByUserId",
                table: "construction_quantity_plans",
                column: "CreatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_construction_quantity_plans_DecidedByUserId",
                table: "construction_quantity_plans",
                column: "DecidedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_construction_quantity_plans_OperationalProjectId_ContractId_Version",
                table: "construction_quantity_plans",
                columns: new[] { "OperationalProjectId", "ContractId", "Version" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_construction_quantity_plans_SubmittedByUserId",
                table: "construction_quantity_plans",
                column: "SubmittedByUserId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "construction_quantity_plan_lines");

            migrationBuilder.DropTable(
                name: "construction_quantity_plans");
        }
    }
}
