using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace nihomebackend.Migrations
{
    /// <inheritdoc />
    public partial class AddRollingPlans : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "construction_rolling_plans",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    OperationalProjectId = table.Column<int>(type: "int", nullable: false),
                    WeekStart = table.Column<DateOnly>(type: "date", nullable: false),
                    BaselineId = table.Column<int>(type: "int", nullable: false),
                    CreatedByUserId = table.Column<int>(type: "int", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedByUserId = table.Column<int>(type: "int", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    FrozenAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ThresholdPercent = table.Column<decimal>(type: "decimal(9,4)", precision: 9, scale: 4, nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_construction_rolling_plans", x => x.Id);
                    table.ForeignKey(
                        name: "FK_construction_rolling_plans_cm_schedule_baselines_BaselineId",
                        column: x => x.BaselineId,
                        principalTable: "cm_schedule_baselines",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_construction_rolling_plans_operational_projects_OperationalProjectId",
                        column: x => x.OperationalProjectId,
                        principalTable: "operational_projects",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "construction_rolling_plan_lines",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    RollingPlanId = table.Column<int>(type: "int", nullable: false),
                    TaskId = table.Column<int>(type: "int", nullable: false),
                    ResponsibleUserId = table.Column<int>(type: "int", nullable: false),
                    ExpectedWeek1Percent = table.Column<decimal>(type: "decimal(5,2)", precision: 5, scale: 2, nullable: false),
                    ExpectedWeek2Percent = table.Column<decimal>(type: "decimal(5,2)", precision: 5, scale: 2, nullable: false),
                    Obstacle = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    LateCause = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    LateCauseByUserId = table.Column<int>(type: "int", nullable: true),
                    LateCauseAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ActualPercentFrozen = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_construction_rolling_plan_lines", x => x.Id);
                    table.ForeignKey(
                        name: "FK_construction_rolling_plan_lines_construction_rolling_plans_RollingPlanId",
                        column: x => x.RollingPlanId,
                        principalTable: "construction_rolling_plans",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_construction_rolling_plan_lines_construction_tasks_TaskId",
                        column: x => x.TaskId,
                        principalTable: "construction_tasks",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateIndex(
                name: "IX_construction_rolling_plan_lines_RollingPlanId_TaskId",
                table: "construction_rolling_plan_lines",
                columns: new[] { "RollingPlanId", "TaskId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_construction_rolling_plan_lines_TaskId",
                table: "construction_rolling_plan_lines",
                column: "TaskId");

            migrationBuilder.CreateIndex(
                name: "IX_construction_rolling_plans_BaselineId",
                table: "construction_rolling_plans",
                column: "BaselineId");

            migrationBuilder.CreateIndex(
                name: "IX_construction_rolling_plans_OperationalProjectId_WeekStart",
                table: "construction_rolling_plans",
                columns: new[] { "OperationalProjectId", "WeekStart" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "construction_rolling_plan_lines");

            migrationBuilder.DropTable(
                name: "construction_rolling_plans");
        }
    }
}
