using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using NihomeBackend.Data;

#nullable disable

namespace nihomebackend.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20270101125000_SitePaymentRequests")]
public partial class SitePaymentRequests : Migration
{
    private const string Attachments = "payment_request_attachments";
    private const string LegacyPathIndex = "IX_payment_request_attachments_PaymentRequestId_FilePath";
    private const string PaymentDocumentIndex = "IX_payment_request_attachments_PaymentRequestId_ProjectDocumentId";
    private const string DocumentIndex = "IX_payment_request_attachments_ProjectDocumentId";
    private const string RetryIndex = "IX_payment_request_attachments_PaymentRequestId_RetryKey";
    private const string DocumentForeignKey = "FK_payment_request_attachments_project_documents_ProjectDocumentId";

    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>("IsSiteRequest", "payment_requests", type: "bit", nullable: false, defaultValue: false);
        migrationBuilder.AddColumn<long>("ProjectDocumentId", Attachments, type: "bigint", nullable: true);
        migrationBuilder.AddColumn<Guid>("RetryKey", Attachments, type: "uniqueidentifier", nullable: true);
        migrationBuilder.DropIndex(LegacyPathIndex, Attachments);
        migrationBuilder.CreateIndex(LegacyPathIndex, Attachments, new[] { "PaymentRequestId", "FilePath" },
            unique: true, filter: "[ProjectDocumentId] IS NULL");
        migrationBuilder.CreateIndex(PaymentDocumentIndex, Attachments, new[] { "PaymentRequestId", "ProjectDocumentId" },
            unique: true, filter: "[ProjectDocumentId] IS NOT NULL");
        migrationBuilder.CreateIndex(DocumentIndex, Attachments, "ProjectDocumentId");
        migrationBuilder.CreateIndex(RetryIndex, Attachments, new[] { "PaymentRequestId", "RetryKey" },
            unique: true, filter: "[RetryKey] IS NOT NULL");
        migrationBuilder.AddForeignKey(DocumentForeignKey, Attachments, "ProjectDocumentId",
            "project_documents", principalColumn: "Id", onDelete: ReferentialAction.Restrict);

        migrationBuilder.Sql("""
            IF NOT EXISTS (SELECT 1 FROM permissions WHERE Module = N'finance.payments' AND Action = N'request')
                INSERT INTO permissions (Module, Action, DescriptionKey, IsActive, CreatedAt)
                VALUES (N'finance.payments', N'request', N'rbac.perm.finance.payments.request', 1, SYSUTCDATETIME());

            INSERT INTO role_permissions (RoleId, PermissionId, RoleGroupId, CreatedAt)
            SELECT r.Id, p.Id, NULL, SYSUTCDATETIME()
            FROM roles r CROSS JOIN permissions p
            WHERE r.Code IN (N'SITE_QS', N'SITE_COMMANDER') AND r.IsSystem = 0
                AND p.Module = N'finance.payments' AND p.Action = N'request'
                AND NOT EXISTS (
                    SELECT 1 FROM role_permissions existing
                    WHERE existing.RoleId = r.Id AND existing.PermissionId = p.Id AND existing.RoleGroupId IS NULL
                );
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            IF EXISTS (SELECT 1 FROM payment_requests WHERE IsSiteRequest = 1)
                OR EXISTS (SELECT 1 FROM payment_request_attachments WHERE ProjectDocumentId IS NOT NULL)
                OR EXISTS (
                    SELECT 1
                    FROM payment_requests p
                    CROSS APPLY OPENJSON(p.RevisionHistoryJson) WITH (Attachments nvarchar(max) AS JSON) revisions
                    CROSS APPLY OPENJSON(revisions.Attachments) WITH (ProjectDocumentId bigint) attachments
                    WHERE attachments.ProjectDocumentId IS NOT NULL
                )
                THROW 51000, 'Site payment requests and attachment links must be preserved before downgrading.', 1;
            """);
        migrationBuilder.DropForeignKey(DocumentForeignKey, Attachments);
        migrationBuilder.DropIndex(LegacyPathIndex, Attachments);
        migrationBuilder.DropIndex(PaymentDocumentIndex, Attachments);
        migrationBuilder.DropIndex(DocumentIndex, Attachments);
        migrationBuilder.DropIndex(RetryIndex, Attachments);
        migrationBuilder.DropColumn("ProjectDocumentId", Attachments);
        migrationBuilder.DropColumn("RetryKey", Attachments);
        migrationBuilder.DropColumn("IsSiteRequest", "payment_requests");
        migrationBuilder.CreateIndex(LegacyPathIndex, Attachments, new[] { "PaymentRequestId", "FilePath" }, unique: true);
        // Keep grants because rollback cannot distinguish them from later ADMIN edits.
    }
}
