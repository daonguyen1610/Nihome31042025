using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace nihomebackend.Migrations
{
    /// <inheritdoc />
    public partial class AddSiteSubmittals : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "site_submittals",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    OperationalProjectId = table.Column<int>(type: "int", nullable: false),
                    Number = table.Column<int>(type: "int", nullable: false),
                    WorkItem = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    Source = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    ContractStartDate = table.Column<DateTime>(type: "date", nullable: true),
                    PlannedSubmitDate = table.Column<DateTime>(type: "date", nullable: true),
                    ActualSubmitDate = table.Column<DateTime>(type: "date", nullable: true),
                    ApprovalRequiredDate = table.Column<DateTime>(type: "date", nullable: true),
                    ActualApprovalDate = table.Column<DateTime>(type: "date", nullable: true),
                    Note = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    ResponsibleUserId = table.Column<int>(type: "int", nullable: false),
                    CancelReason = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    CancelledAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CancelledByUserId = table.Column<int>(type: "int", nullable: true),
                    CreatedByUserId = table.Column<int>(type: "int", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_site_submittals", x => x.Id);
                    table.ForeignKey(
                        name: "FK_site_submittals_operational_projects_OperationalProjectId",
                        column: x => x.OperationalProjectId,
                        principalTable: "operational_projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_site_submittals_users_CreatedByUserId",
                        column: x => x.CreatedByUserId,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_site_submittals_users_ResponsibleUserId",
                        column: x => x.ResponsibleUserId,
                        principalTable: "users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "site_submittal_submissions",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    SiteSubmittalId = table.Column<int>(type: "int", nullable: false),
                    Round = table.Column<int>(type: "int", nullable: false),
                    Kind = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    SubmittedDate = table.Column<DateTime>(type: "date", nullable: false),
                    Recipient = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    FilePath = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    FileName = table.Column<string>(type: "nvarchar(260)", maxLength: 260, nullable: false),
                    FileSize = table.Column<long>(type: "bigint", nullable: false),
                    ContentType = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    ReviewComment = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    ReviewedAt = table.Column<DateTime>(type: "date", nullable: true),
                    ApprovedFilePath = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    ApprovedFileName = table.Column<string>(type: "nvarchar(260)", maxLength: 260, nullable: true),
                    ApprovedFileSize = table.Column<long>(type: "bigint", nullable: true),
                    ApprovedContentType = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    RecalledAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    RecalledByUserId = table.Column<int>(type: "int", nullable: true),
                    RecallReason = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    RecordedByUserId = table.Column<int>(type: "int", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_site_submittal_submissions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_site_submittal_submissions_site_submittals_SiteSubmittalId",
                        column: x => x.SiteSubmittalId,
                        principalTable: "site_submittals",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_site_submittal_submissions_users_RecordedByUserId",
                        column: x => x.RecordedByUserId,
                        principalTable: "users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "site_submittal_recipients",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    SiteSubmittalSubmissionId = table.Column<int>(type: "int", nullable: false),
                    UserId = table.Column<int>(type: "int", nullable: false),
                    DistributedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    DistributedByUserId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_site_submittal_recipients", x => x.Id);
                    table.ForeignKey(
                        name: "FK_site_submittal_recipients_site_submittal_submissions_SiteSubmittalSubmissionId",
                        column: x => x.SiteSubmittalSubmissionId,
                        principalTable: "site_submittal_submissions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_site_submittal_recipients_users_UserId",
                        column: x => x.UserId,
                        principalTable: "users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateIndex(
                name: "IX_site_submittal_recipients_SiteSubmittalSubmissionId_UserId",
                table: "site_submittal_recipients",
                columns: new[] { "SiteSubmittalSubmissionId", "UserId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_site_submittal_recipients_UserId",
                table: "site_submittal_recipients",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_site_submittal_submissions_RecordedByUserId",
                table: "site_submittal_submissions",
                column: "RecordedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_site_submittal_submissions_SiteSubmittalId_Round",
                table: "site_submittal_submissions",
                columns: new[] { "SiteSubmittalId", "Round" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_site_submittals_CreatedByUserId",
                table: "site_submittals",
                column: "CreatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_site_submittals_OperationalProjectId_Number",
                table: "site_submittals",
                columns: new[] { "OperationalProjectId", "Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_site_submittals_OperationalProjectId_Status",
                table: "site_submittals",
                columns: new[] { "OperationalProjectId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_site_submittals_ResponsibleUserId",
                table: "site_submittals",
                column: "ResponsibleUserId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "site_submittal_recipients");

            migrationBuilder.DropTable(
                name: "site_submittal_submissions");

            migrationBuilder.DropTable(
                name: "site_submittals");
        }
    }
}
