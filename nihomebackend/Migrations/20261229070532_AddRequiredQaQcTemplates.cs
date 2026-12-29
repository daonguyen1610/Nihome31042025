using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace nihomebackend.Migrations
{
    /// <inheritdoc />
    public partial class AddRequiredQaQcTemplates : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "project_required_qa_qc_templates",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    OperationalProjectId = table.Column<int>(type: "int", nullable: false),
                    QaQcTemplateId = table.Column<int>(type: "int", nullable: false),
                    TemplateCode = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    SelectedByUserId = table.Column<int>(type: "int", nullable: false),
                    SelectedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ApprovedByUserId = table.Column<int>(type: "int", nullable: true),
                    ApprovedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    NotApplicableReason = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    NotApplicableRequestedByUserId = table.Column<int>(type: "int", nullable: true),
                    NotApplicableRequestedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    NotApplicableApprovedByUserId = table.Column<int>(type: "int", nullable: true),
                    NotApplicableApprovedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_project_required_qa_qc_templates", x => x.Id);
                    table.ForeignKey(
                        name: "FK_project_required_qa_qc_templates_operational_projects_OperationalProjectId",
                        column: x => x.OperationalProjectId,
                        principalTable: "operational_projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_project_required_qa_qc_templates_qa_qc_templates_QaQcTemplateId",
                        column: x => x.QaQcTemplateId,
                        principalTable: "qa_qc_templates",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_project_required_qa_qc_templates_OperationalProjectId_TemplateCode",
                table: "project_required_qa_qc_templates",
                columns: new[] { "OperationalProjectId", "TemplateCode" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_project_required_qa_qc_templates_QaQcTemplateId",
                table: "project_required_qa_qc_templates",
                column: "QaQcTemplateId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "project_required_qa_qc_templates");
        }
    }
}
