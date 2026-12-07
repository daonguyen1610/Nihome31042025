using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace nihomebackend.Migrations
{
    /// <inheritdoc />
    public partial class AddQaQcAcceptanceChain : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "OwnerInvitedDate",
                table: "qa_qc_dossiers",
                type: "datetime2",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "qa_qc_dossier_reviews",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    QaQcDossierId = table.Column<int>(type: "int", nullable: false),
                    Action = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    ActorUserId = table.Column<int>(type: "int", nullable: false),
                    At = table.Column<DateTime>(type: "datetime2", nullable: false),
                    EventDate = table.Column<DateTime>(type: "datetime2", nullable: true),
                    Comment = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    SignedDocumentId = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_qa_qc_dossier_reviews", x => x.Id);
                    table.ForeignKey(
                        name: "FK_qa_qc_dossier_reviews_qa_qc_dossiers_QaQcDossierId",
                        column: x => x.QaQcDossierId,
                        principalTable: "qa_qc_dossiers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_qa_qc_dossier_reviews_users_ActorUserId",
                        column: x => x.ActorUserId,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_qa_qc_dossier_reviews_ActorUserId",
                table: "qa_qc_dossier_reviews",
                column: "ActorUserId");

            migrationBuilder.CreateIndex(
                name: "IX_qa_qc_dossier_reviews_QaQcDossierId",
                table: "qa_qc_dossier_reviews",
                column: "QaQcDossierId");

            // Dossiers approved or returned by Phòng CM keep that decision as a history row, then take the new status:
            // approved is "Đạt nội bộ" and stays valid evidence, a returned one goes back to Nháp, waiting ones are unchanged in meaning.
            migrationBuilder.Sql(@"
INSERT INTO qa_qc_dossier_reviews (QaQcDossierId, Action, ActorUserId, At, Comment)
SELECT d.Id, CASE d.Status WHEN 'CmApproved' THEN 'CmApproved' ELSE 'CmReturned' END, d.CmReviewedByUserId, ISNULL(d.CmReviewedAt, d.UpdatedAt), d.CmDecisionReason
FROM qa_qc_dossiers d JOIN users u ON u.Id = d.CmReviewedByUserId WHERE d.Status IN ('CmApproved', 'CmRejected');
UPDATE qa_qc_dossiers SET Status = 'InternallyAccepted' WHERE Status = 'CmApproved';
UPDATE qa_qc_dossiers SET Status = 'PendingCm' WHERE Status = 'PendingCmReview';
UPDATE qa_qc_dossiers SET Status = 'Draft' WHERE Status = 'CmRejected';");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
UPDATE qa_qc_dossiers SET Status = 'CmApproved' WHERE Status IN ('InternallyAccepted', 'PendingOwner', 'OwnerAccepted');
UPDATE qa_qc_dossiers SET Status = 'PendingCmReview' WHERE Status IN ('PendingSiteCheck', 'PendingCm');");

            migrationBuilder.DropTable(
                name: "qa_qc_dossier_reviews");

            migrationBuilder.DropColumn(
                name: "OwnerInvitedDate",
                table: "qa_qc_dossiers");
        }
    }
}
