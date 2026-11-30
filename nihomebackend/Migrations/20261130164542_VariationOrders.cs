using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace nihomebackend.Migrations
{
    /// <inheritdoc />
    public partial class VariationOrders : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "VariationOrderApprovalLimit",
                table: "site_settings",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "variation_orders",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    OperationalProjectId = table.Column<int>(type: "int", nullable: false),
                    ContractId = table.Column<int>(type: "int", nullable: false),
                    Number = table.Column<int>(type: "int", nullable: false),
                    Title = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: false),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    SourceBoqRevisionId = table.Column<int>(type: "int", nullable: false),
                    TotalAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    PreparedByUserId = table.Column<int>(type: "int", nullable: false),
                    SubmittedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CheckedByUserId = table.Column<int>(type: "int", nullable: true),
                    CheckedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    RequiresBoardApproval = table.Column<bool>(type: "bit", nullable: false),
                    ApprovalLimit = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
                    ApprovedByUserId = table.Column<int>(type: "int", nullable: true),
                    ApprovedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ReturnedByUserId = table.Column<int>(type: "int", nullable: true),
                    ReturnedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ReturnReason = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    ContractAppendixId = table.Column<int>(type: "int", nullable: true),
                    ResultBoqRevisionId = table.Column<int>(type: "int", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_variation_orders", x => x.Id);
                    table.ForeignKey(
                        name: "FK_variation_orders_contract_appendices_ContractAppendixId",
                        column: x => x.ContractAppendixId,
                        principalTable: "contract_appendices",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_variation_orders_contracts_ContractId",
                        column: x => x.ContractId,
                        principalTable: "contracts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_variation_orders_operational_projects_OperationalProjectId",
                        column: x => x.OperationalProjectId,
                        principalTable: "operational_projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_variation_orders_project_boq_revisions_ResultBoqRevisionId",
                        column: x => x.ResultBoqRevisionId,
                        principalTable: "project_boq_revisions",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_variation_orders_project_boq_revisions_SourceBoqRevisionId",
                        column: x => x.SourceBoqRevisionId,
                        principalTable: "project_boq_revisions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_variation_orders_users_ApprovedByUserId",
                        column: x => x.ApprovedByUserId,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_variation_orders_users_CheckedByUserId",
                        column: x => x.CheckedByUserId,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_variation_orders_users_PreparedByUserId",
                        column: x => x.PreparedByUserId,
                        principalTable: "users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "variation_order_lines",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    VariationOrderId = table.Column<int>(type: "int", nullable: false),
                    ProjectBoqLineId = table.Column<int>(type: "int", nullable: true),
                    ItemCode = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    Description = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    Unit = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    QuantityDelta = table.Column<decimal>(type: "decimal(18,6)", precision: 18, scale: 6, nullable: false),
                    UnitPrice = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    SortOrder = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_variation_order_lines", x => x.Id);
                    table.ForeignKey(
                        name: "FK_variation_order_lines_project_boq_lines_ProjectBoqLineId",
                        column: x => x.ProjectBoqLineId,
                        principalTable: "project_boq_lines",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_variation_order_lines_variation_orders_VariationOrderId",
                        column: x => x.VariationOrderId,
                        principalTable: "variation_orders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_variation_order_lines_ProjectBoqLineId",
                table: "variation_order_lines",
                column: "ProjectBoqLineId");

            migrationBuilder.CreateIndex(
                name: "IX_variation_order_lines_VariationOrderId",
                table: "variation_order_lines",
                column: "VariationOrderId");

            migrationBuilder.CreateIndex(
                name: "IX_variation_orders_ApprovedByUserId",
                table: "variation_orders",
                column: "ApprovedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_variation_orders_CheckedByUserId",
                table: "variation_orders",
                column: "CheckedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_variation_orders_ContractAppendixId",
                table: "variation_orders",
                column: "ContractAppendixId");

            migrationBuilder.CreateIndex(
                name: "IX_variation_orders_ContractId",
                table: "variation_orders",
                column: "ContractId");

            migrationBuilder.CreateIndex(
                name: "IX_variation_orders_OperationalProjectId_Number",
                table: "variation_orders",
                columns: new[] { "OperationalProjectId", "Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_variation_orders_OperationalProjectId_Status",
                table: "variation_orders",
                columns: new[] { "OperationalProjectId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_variation_orders_PreparedByUserId",
                table: "variation_orders",
                column: "PreparedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_variation_orders_ResultBoqRevisionId",
                table: "variation_orders",
                column: "ResultBoqRevisionId");

            migrationBuilder.CreateIndex(
                name: "IX_variation_orders_SourceBoqRevisionId",
                table: "variation_orders",
                column: "SourceBoqRevisionId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "variation_order_lines");

            migrationBuilder.DropTable(
                name: "variation_orders");

            migrationBuilder.DropColumn(
                name: "VariationOrderApprovalLimit",
                table: "site_settings");
        }
    }
}
