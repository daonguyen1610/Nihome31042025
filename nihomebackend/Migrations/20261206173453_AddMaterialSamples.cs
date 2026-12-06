using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace nihomebackend.Migrations
{
    /// <inheritdoc />
    public partial class AddMaterialSamples : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "material_samples",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    OperationalProjectId = table.Column<int>(type: "int", nullable: false),
                    Number = table.Column<int>(type: "int", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Specification = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    Brand = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Origin = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Supplier = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    UsageLocation = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    NeedByDate = table.Column<DateTime>(type: "date", nullable: true),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    CancelReason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    CancelledAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CancelledByUserId = table.Column<int>(type: "int", nullable: true),
                    CreatedByUserId = table.Column<int>(type: "int", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_material_samples", x => x.Id);
                    table.ForeignKey(
                        name: "FK_material_samples_operational_projects_OperationalProjectId",
                        column: x => x.OperationalProjectId,
                        principalTable: "operational_projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_material_samples_users_CreatedByUserId",
                        column: x => x.CreatedByUserId,
                        principalTable: "users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "material_sample_boq_lines",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    MaterialSampleId = table.Column<int>(type: "int", nullable: false),
                    ProjectBoqLineId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_material_sample_boq_lines", x => x.Id);
                    table.ForeignKey(
                        name: "FK_material_sample_boq_lines_material_samples_MaterialSampleId",
                        column: x => x.MaterialSampleId,
                        principalTable: "material_samples",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_material_sample_boq_lines_project_boq_lines_ProjectBoqLineId",
                        column: x => x.ProjectBoqLineId,
                        principalTable: "project_boq_lines",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "material_sample_rounds",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    MaterialSampleId = table.Column<int>(type: "int", nullable: false),
                    Round = table.Column<int>(type: "int", nullable: false),
                    SubmittedDate = table.Column<DateTime>(type: "date", nullable: false),
                    Recipient = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    NeedByDate = table.Column<DateTime>(type: "date", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Specification = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    Brand = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Origin = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Supplier = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    UsageLocation = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    BoqItemCodes = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    Result = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    ResultDate = table.Column<DateTime>(type: "date", nullable: true),
                    ResultComment = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    ConfirmationFilePath = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    ConfirmationFileName = table.Column<string>(type: "nvarchar(260)", maxLength: 260, nullable: true),
                    ConfirmationFileSize = table.Column<long>(type: "bigint", nullable: true),
                    ConfirmationContentType = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    SubmittedByUserId = table.Column<int>(type: "int", nullable: false),
                    ResultRecordedByUserId = table.Column<int>(type: "int", nullable: true),
                    ResultRecordedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_material_sample_rounds", x => x.Id);
                    table.ForeignKey(
                        name: "FK_material_sample_rounds_material_samples_MaterialSampleId",
                        column: x => x.MaterialSampleId,
                        principalTable: "material_samples",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_material_sample_rounds_users_ResultRecordedByUserId",
                        column: x => x.ResultRecordedByUserId,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_material_sample_rounds_users_SubmittedByUserId",
                        column: x => x.SubmittedByUserId,
                        principalTable: "users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "material_sample_files",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    MaterialSampleRoundId = table.Column<int>(type: "int", nullable: false),
                    FilePath = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    FileName = table.Column<string>(type: "nvarchar(260)", maxLength: 260, nullable: false),
                    FileSize = table.Column<long>(type: "bigint", nullable: false),
                    ContentType = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_material_sample_files", x => x.Id);
                    table.ForeignKey(
                        name: "FK_material_sample_files_material_sample_rounds_MaterialSampleRoundId",
                        column: x => x.MaterialSampleRoundId,
                        principalTable: "material_sample_rounds",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_material_sample_boq_lines_MaterialSampleId_ProjectBoqLineId",
                table: "material_sample_boq_lines",
                columns: new[] { "MaterialSampleId", "ProjectBoqLineId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_material_sample_boq_lines_ProjectBoqLineId",
                table: "material_sample_boq_lines",
                column: "ProjectBoqLineId");

            migrationBuilder.CreateIndex(
                name: "IX_material_sample_files_MaterialSampleRoundId",
                table: "material_sample_files",
                column: "MaterialSampleRoundId");

            migrationBuilder.CreateIndex(
                name: "IX_material_sample_rounds_MaterialSampleId_Round",
                table: "material_sample_rounds",
                columns: new[] { "MaterialSampleId", "Round" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_material_sample_rounds_ResultRecordedByUserId",
                table: "material_sample_rounds",
                column: "ResultRecordedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_material_sample_rounds_SubmittedByUserId",
                table: "material_sample_rounds",
                column: "SubmittedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_material_samples_CreatedByUserId",
                table: "material_samples",
                column: "CreatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_material_samples_OperationalProjectId_Number",
                table: "material_samples",
                columns: new[] { "OperationalProjectId", "Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_material_samples_OperationalProjectId_Status",
                table: "material_samples",
                columns: new[] { "OperationalProjectId", "Status" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "material_sample_boq_lines");

            migrationBuilder.DropTable(
                name: "material_sample_files");

            migrationBuilder.DropTable(
                name: "material_sample_rounds");

            migrationBuilder.DropTable(
                name: "material_samples");
        }
    }
}
