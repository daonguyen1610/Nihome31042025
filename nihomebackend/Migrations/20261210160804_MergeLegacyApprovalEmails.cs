using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace nihomebackend.Migrations
{
    /// <inheritdoc />
    public partial class MergeLegacyApprovalEmails : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(GuardSql);

            migrationBuilder.AddColumn<string>(
                name: "ApprovalCcUserIdsJson",
                table: "project_boq_revisions",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: false,
                defaultValue: "[]");

            migrationBuilder.AddColumn<string>(
                name: "ApprovalCcUserIdsJson",
                table: "procurement_input_price_offers",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: false,
                defaultValue: "[]");

            migrationBuilder.AddColumn<int>(
                name: "SubmittedByUserId",
                table: "procurement_input_price_offers",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ApprovalCcUserIdsJson",
                table: "department_finance_reviews",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: false,
                defaultValue: "[]");

            migrationBuilder.AddColumn<int>(
                name: "SubmittedByUserId",
                table: "department_finance_reviews",
                type: "int",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_procurement_input_price_offers_SubmittedByUserId",
                table: "procurement_input_price_offers",
                column: "SubmittedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_department_finance_reviews_SubmittedByUserId",
                table: "department_finance_reviews",
                column: "SubmittedByUserId");

            migrationBuilder.AddForeignKey(
                name: "FK_department_finance_reviews_users_SubmittedByUserId",
                table: "department_finance_reviews",
                column: "SubmittedByUserId",
                principalTable: "users",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_procurement_input_price_offers_users_SubmittedByUserId",
                table: "procurement_input_price_offers",
                column: "SubmittedByUserId",
                principalTable: "users",
                principalColumn: "Id");

            migrationBuilder.Sql(CopyRowsSql);

            migrationBuilder.Sql(CopyTemplatesSql());

            // The schedule email review screen is gone, so its administrator alert can never fire.

            migrationBuilder.Sql("DELETE FROM notification_templates WHERE Code = N'project.schedule.email-needs-review';");

            migrationBuilder.DropTable(
                name: "project_schedule_emails");

            migrationBuilder.DropTable(
                name: "quote_approval_emails");

            migrationBuilder.DropTable(
                name: "work_package_approval_emails");

            migrationBuilder.DropColumn(
                name: "CmScheduleEmailBodyTemplate",
                table: "site_settings");

            migrationBuilder.DropColumn(
                name: "CmScheduleEmailSubjectTemplate",
                table: "site_settings");

            migrationBuilder.DropColumn(
                name: "ProjectScheduleEmailBodyTemplate",
                table: "site_settings");

            migrationBuilder.DropColumn(
                name: "ProjectScheduleEmailSubjectTemplate",
                table: "site_settings");

            migrationBuilder.DropColumn(
                name: "QuoteApprovalDecisionEmailBodyTemplate",
                table: "site_settings");

            migrationBuilder.DropColumn(
                name: "QuoteApprovalDecisionEmailSubjectTemplate",
                table: "site_settings");

            migrationBuilder.DropColumn(
                name: "QuoteApprovalEmailBodyTemplate",
                table: "site_settings");

            migrationBuilder.DropColumn(
                name: "QuoteApprovalEmailSubjectTemplate",
                table: "site_settings");

            migrationBuilder.DropColumn(
                name: "WorkPackageApprovalEmailBodyTemplate",
                table: "site_settings");

            migrationBuilder.DropColumn(
                name: "WorkPackageApprovalEmailSubjectTemplate",
                table: "site_settings");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_department_finance_reviews_users_SubmittedByUserId",
                table: "department_finance_reviews");

            migrationBuilder.DropForeignKey(
                name: "FK_procurement_input_price_offers_users_SubmittedByUserId",
                table: "procurement_input_price_offers");

            migrationBuilder.DropIndex(
                name: "IX_procurement_input_price_offers_SubmittedByUserId",
                table: "procurement_input_price_offers");

            migrationBuilder.DropIndex(
                name: "IX_department_finance_reviews_SubmittedByUserId",
                table: "department_finance_reviews");

            migrationBuilder.DropColumn(
                name: "ApprovalCcUserIdsJson",
                table: "project_boq_revisions");

            migrationBuilder.DropColumn(
                name: "ApprovalCcUserIdsJson",
                table: "procurement_input_price_offers");

            migrationBuilder.DropColumn(
                name: "SubmittedByUserId",
                table: "procurement_input_price_offers");

            migrationBuilder.DropColumn(
                name: "ApprovalCcUserIdsJson",
                table: "department_finance_reviews");

            migrationBuilder.DropColumn(
                name: "SubmittedByUserId",
                table: "department_finance_reviews");

            migrationBuilder.AddColumn<string>(
                name: "CmScheduleEmailBodyTemplate",
                table: "site_settings",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CmScheduleEmailSubjectTemplate",
                table: "site_settings",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ProjectScheduleEmailBodyTemplate",
                table: "site_settings",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ProjectScheduleEmailSubjectTemplate",
                table: "site_settings",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "QuoteApprovalDecisionEmailBodyTemplate",
                table: "site_settings",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "QuoteApprovalDecisionEmailSubjectTemplate",
                table: "site_settings",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "QuoteApprovalEmailBodyTemplate",
                table: "site_settings",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "QuoteApprovalEmailSubjectTemplate",
                table: "site_settings",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "WorkPackageApprovalEmailBodyTemplate",
                table: "site_settings",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "WorkPackageApprovalEmailSubjectTemplate",
                table: "site_settings",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "project_schedule_emails",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    CmScheduleBaselineId = table.Column<int>(type: "int", nullable: true),
                    RevisionId = table.Column<int>(type: "int", nullable: false),
                    AttemptCount = table.Column<int>(type: "int", nullable: false),
                    Body = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    LastAttemptAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    LastError = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    NextAttemptAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    OperationalProjectId = table.Column<int>(type: "int", nullable: false),
                    RecipientUserId = table.Column<int>(type: "int", nullable: true),
                    ReviewedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ReviewedByUserId = table.Column<int>(type: "int", nullable: true),
                    SentAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Subject = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    ToEmail = table.Column<string>(type: "nvarchar(254)", maxLength: 254, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_project_schedule_emails", x => x.Id);
                    table.ForeignKey(
                        name: "FK_project_schedule_emails_cm_schedule_baselines_CmScheduleBaselineId",
                        column: x => x.CmScheduleBaselineId,
                        principalTable: "cm_schedule_baselines",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_project_schedule_emails_project_schedule_revisions_RevisionId",
                        column: x => x.RevisionId,
                        principalTable: "project_schedule_revisions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "quote_approval_emails",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    QuoteId = table.Column<int>(type: "int", nullable: false),
                    ApproverUserId = table.Column<int>(type: "int", nullable: false),
                    AttemptedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    Body = table.Column<string>(type: "nvarchar(max)", maxLength: 16000, nullable: false),
                    CcEmailsJson = table.Column<string>(type: "nvarchar(max)", maxLength: 20000, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Decision = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    Kind = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false, defaultValue: "Request"),
                    RecipientUserId = table.Column<int>(type: "int", nullable: true),
                    SentAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Subject = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    ToEmail = table.Column<string>(type: "nvarchar(254)", maxLength: 254, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_quote_approval_emails", x => x.Id);
                    table.ForeignKey(
                        name: "FK_quote_approval_emails_quotes_QuoteId",
                        column: x => x.QuoteId,
                        principalTable: "quotes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "work_package_approval_emails",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    WorkPackageId = table.Column<int>(type: "int", nullable: false),
                    AttemptedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    AuthorUserId = table.Column<int>(type: "int", nullable: false),
                    Body = table.Column<string>(type: "nvarchar(max)", maxLength: 16000, nullable: false),
                    CcEmailsJson = table.Column<string>(type: "nvarchar(max)", maxLength: 20000, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    LeadEmail = table.Column<string>(type: "nvarchar(254)", maxLength: 254, nullable: false),
                    PreviewHash = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    RecipientUserId = table.Column<int>(type: "int", nullable: false),
                    RecordId = table.Column<int>(type: "int", nullable: false),
                    RecordType = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    SentAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Subject = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    ToEmail = table.Column<string>(type: "nvarchar(254)", maxLength: 254, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_work_package_approval_emails", x => x.Id);
                    table.ForeignKey(
                        name: "FK_work_package_approval_emails_department_work_packages_WorkPackageId",
                        column: x => x.WorkPackageId,
                        principalTable: "department_work_packages",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_project_schedule_emails_CmScheduleBaselineId",
                table: "project_schedule_emails",
                column: "CmScheduleBaselineId");

            migrationBuilder.CreateIndex(
                name: "IX_project_schedule_emails_OperationalProjectId",
                table: "project_schedule_emails",
                column: "OperationalProjectId");

            migrationBuilder.CreateIndex(
                name: "IX_project_schedule_emails_RevisionId",
                table: "project_schedule_emails",
                column: "RevisionId");

            migrationBuilder.CreateIndex(
                name: "IX_project_schedule_emails_Status_NextAttemptAt_Id",
                table: "project_schedule_emails",
                columns: new[] { "Status", "NextAttemptAt", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_quote_approval_emails_QuoteId_CreatedAt",
                table: "quote_approval_emails",
                columns: new[] { "QuoteId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_quote_approval_emails_Status_Kind",
                table: "quote_approval_emails",
                columns: new[] { "Status", "Kind" });

            migrationBuilder.CreateIndex(
                name: "IX_work_package_approval_emails_PreviewHash",
                table: "work_package_approval_emails",
                column: "PreviewHash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_work_package_approval_emails_Status_CreatedAt",
                table: "work_package_approval_emails",
                columns: new[] { "Status", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_work_package_approval_emails_WorkPackageId",
                table: "work_package_approval_emails",
                column: "WorkPackageId");

            migrationBuilder.Sql(CopyBackSql);
        }

        // Stops before any change when an old row cannot fit the shared queue (data-model.md, guard).
        // A result row written before 07/11/2026 has no RecipientUserId, and returning a quote clears SubmittedByUserId.
        // The address the email went to names the person best; the owner (the salesperson) is the last resort. Such
        // rows are history: a Pending one became NeedsReview on 07/11/2026, so it copies as NeedsAction and never sends.
        private const string QuoteResultRecipientSql = """
            COALESCE(e.RecipientUserId, (SELECT TOP 1 r.Id FROM users r WHERE r.Email = e.ToEmail ORDER BY r.Id),
                q.SubmittedByUserId, q.OwnerUserId)
            """;

        private const string GuardSql = $"""
            IF EXISTS (SELECT 1 FROM quote_approval_emails WHERE LEN(Body) > 32000)
                OR EXISTS (SELECT 1 FROM work_package_approval_emails WHERE LEN(Body) > 32000)
                OR EXISTS (SELECT 1 FROM project_schedule_emails WHERE LEN(Body) > 32000)
                THROW 50000, N'MergeLegacyApprovalEmails: an old approval email body is longer than 32000 characters. Shorten that body, then run the migration again.', 1;
            IF EXISTS (SELECT 1 FROM quote_approval_emails e JOIN quotes q ON q.Id = e.QuoteId
                    WHERE NOT EXISTS (SELECT 1 FROM users u WHERE u.Id =
                        CASE WHEN e.Kind = N'Decision' THEN {QuoteResultRecipientSql} ELSE e.ApproverUserId END))
                OR EXISTS (SELECT 1 FROM work_package_approval_emails e WHERE NOT EXISTS (SELECT 1 FROM users u WHERE u.Id = e.RecipientUserId))
                OR EXISTS (SELECT 1 FROM project_schedule_emails e WHERE NOT EXISTS (SELECT 1 FROM users u WHERE u.Id = e.RecipientUserId))
                THROW 50000, N'MergeLegacyApprovalEmails: an old approval email has no recipient account. Set its recipient, then run the migration again.', 1;
            """;

        // Every old row moves to the shared queue, so history and Gửi lại stay in /admin/email-queue and nothing
        // is sent twice: a row the old worker may have been sending needs an admin's decision (research R6).
        private const string CopyRowsSql = $"""
            INSERT INTO approval_emails (TemplateCode, RefEntityType, RefEntityId, Kind, ToUserId, ToEmail, DelegationId,
                CcEmailsJson, SkippedCcJson, Subject, Body, Status, AttemptCount, NextAttemptAt, LastErrorCode, CreatedAt, AttemptedAt, SentAt)
            SELECT CASE WHEN e.Kind = N'Decision' THEN CASE WHEN e.Decision = N'Approved' THEN N'quote.approved' ELSE N'quote.rejected' END
                        ELSE N'quote.approval-requested' END,
                   N'Quote', e.QuoteId, CASE WHEN e.Kind = N'Decision' THEN N'Result' ELSE N'Request' END,
                   CASE WHEN e.Kind = N'Decision' THEN {QuoteResultRecipientSql} ELSE e.ApproverUserId END,
                   e.ToEmail, NULL, e.CcEmailsJson, N'[]', e.Subject, e.Body,
                   CASE WHEN e.Status IN (N'Sent', N'ConfirmedReceived') THEN N'Sent'
                 WHEN e.Status = N'Cancelled' THEN N'Cancelled'
                 WHEN e.Status = N'Pending'  THEN N'Pending'
                 ELSE N'NeedsAction' END,
                   CASE WHEN e.Status IN (N'Pending', N'Cancelled')  THEN 0 ELSE 1 END, e.CreatedAt,
                   CASE WHEN e.Status IN (N'Sent', N'ConfirmedReceived', N'Cancelled') THEN NULL
                 WHEN e.Status = N'Pending' THEN NULL
                 ELSE N'EMAIL_OUTCOME_UNKNOWN' END,
                   e.CreatedAt, COALESCE(e.AttemptedAt, e.CreatedAt), e.SentAt
            FROM quote_approval_emails e JOIN quotes q ON q.Id = e.QuoteId;

            INSERT INTO approval_emails (TemplateCode, RefEntityType, RefEntityId, Kind, ToUserId, ToEmail, DelegationId,
                CcEmailsJson, SkippedCcJson, Subject, Body, Status, AttemptCount, NextAttemptAt, LastErrorCode, CreatedAt, AttemptedAt, SentAt)
            SELECT CASE e.RecordType WHEN N'InputPriceOffer' THEN N'input-price-offer.requested'
                        WHEN N'FinanceReview' THEN N'finance-review.requested' ELSE N'work-package-boq.requested' END,
                   CASE e.RecordType WHEN N'InputPriceOffer' THEN N'ProcurementInputPriceOffer'
                        WHEN N'FinanceReview' THEN N'DepartmentFinanceReview' ELSE N'ProjectBoqRevision' END,
                   e.RecordId, N'Request', e.RecipientUserId, e.ToEmail, NULL, e.CcEmailsJson, N'[]', e.Subject, e.Body,
                   CASE WHEN e.Status IN (N'Sent', N'ConfirmedReceived') THEN N'Sent'
                 WHEN e.Status = N'Cancelled' THEN N'Cancelled'
                 WHEN e.Status = N'Pending' AND NOT (e.ToEmail COLLATE Latin1_General_BIN2 <> COALESCE(u.Email, N'') COLLATE Latin1_General_BIN2) THEN N'Pending'
                 ELSE N'NeedsAction' END,
                   CASE WHEN e.Status IN (N'Pending', N'Cancelled') AND NOT (e.Status = N'Pending' AND e.ToEmail COLLATE Latin1_General_BIN2 <> COALESCE(u.Email, N'') COLLATE Latin1_General_BIN2) THEN 0 ELSE 1 END, e.CreatedAt,
                   CASE WHEN e.Status IN (N'Sent', N'ConfirmedReceived', N'Cancelled') THEN NULL
                 WHEN e.Status = N'Pending' AND e.ToEmail COLLATE Latin1_General_BIN2 <> COALESCE(u.Email, N'') COLLATE Latin1_General_BIN2 THEN N'EMAIL_RECIPIENT_CHANGED'
                 WHEN e.Status = N'Pending' THEN NULL
                 ELSE N'EMAIL_OUTCOME_UNKNOWN' END,
                   e.CreatedAt, COALESCE(e.AttemptedAt, e.CreatedAt), e.SentAt
            FROM work_package_approval_emails e LEFT JOIN users u ON u.Id = e.RecipientUserId;

            INSERT INTO approval_emails (TemplateCode, RefEntityType, RefEntityId, Kind, ToUserId, ToEmail, DelegationId,
                CcEmailsJson, SkippedCcJson, Subject, Body, Status, AttemptCount, NextAttemptAt, LastErrorCode, CreatedAt, AttemptedAt, SentAt)
            SELECT CASE WHEN e.CmScheduleBaselineId IS NOT NULL THEN N'cm-schedule.approval-requested'
                        WHEN e.RecipientUserId = r.ApproverUserId AND (r.ReviewedAt IS NULL OR e.CreatedAt <= r.ReviewedAt)
                            THEN N'project-schedule.approval-requested'
                        ELSE N'project-schedule.published' END,
                   CASE WHEN e.CmScheduleBaselineId IS NOT NULL THEN N'CmScheduleBaseline' ELSE N'ProjectScheduleRevision' END,
                   COALESCE(e.CmScheduleBaselineId, e.RevisionId),
                   CASE WHEN e.CmScheduleBaselineId IS NOT NULL OR
                             e.RecipientUserId = r.ApproverUserId AND (r.ReviewedAt IS NULL OR e.CreatedAt <= r.ReviewedAt)
                        THEN N'Request' ELSE N'Result' END,
                   e.RecipientUserId, e.ToEmail, NULL, N'[]', N'[]', e.Subject, e.Body,
                   CASE WHEN e.Status IN (N'Sent', N'ConfirmedReceived') THEN N'Sent'
                 WHEN e.Status = N'Cancelled' THEN N'Cancelled'
                 WHEN e.Status = N'Pending'  THEN N'Pending'
                 ELSE N'NeedsAction' END,
                   e.AttemptCount, COALESCE(e.NextAttemptAt, e.CreatedAt),
                   CASE WHEN e.Status IN (N'Sent', N'ConfirmedReceived', N'Cancelled') THEN NULL
                 WHEN e.Status = N'Pending' AND e.LastError IS NOT NULL THEN N'EMAIL_SEND_FAILED'
                 WHEN e.Status = N'Pending' THEN NULL
                 ELSE N'EMAIL_OUTCOME_UNKNOWN' END,
                   e.CreatedAt, COALESCE(e.LastAttemptAt, e.CreatedAt), e.SentAt
            FROM project_schedule_emails e JOIN project_schedule_revisions r ON r.Id = e.RevisionId;
            """;

        private sealed record LegacyPair(string Column, string DefaultSubject, string[] DefaultBodies, string LinkToken, string[] Codes);

        // The legacy defaults as they were when this migration was written. DbSeeder stored them in SiteSettings, so a
        // stored value is an ADMIN edit only when it differs from these (research R7).
        private static readonly LegacyPair[] Pairs =
        [
            new("QuoteApprovalEmail", LegacyQuoteSubject, [LegacyQuoteBody], "{{quoteUrl}}", ["quote.approval-requested"]),
            new("QuoteApprovalDecisionEmail", LegacyDecisionSubject, [LegacyDecisionBody], "{{quoteUrl}}", ["quote.approved", "quote.rejected"]),
            new("WorkPackageApprovalEmail", LegacyWorkPackageSubject, [LegacyWorkPackageBody, LegacyWorkPackageLegacyBody], "{{workPackageUrl}}", ["input-price-offer.requested", "finance-review.requested", "work-package-boq.requested"]),
            new("ProjectScheduleEmail", LegacyScheduleSubject, [LegacyScheduleBody, LegacyScheduleLegacyBody], null, ["project-schedule.approval-requested", "project-schedule.published"]),
            new("CmScheduleEmail", LegacyCmSubject, [LegacyCmBody, LegacyCmLegacyBody], null, ["cm-schedule.approval-requested"]),
        ];

        private const string LegacyCmBody = "<div style=\"margin:0;padding:24px;background:#f3f6fb;font-family:Arial,sans-serif;color:#1f2937\">\n  <table role=\"presentation\" width=\"100%\" cellspacing=\"0\" cellpadding=\"0\" style=\"width:100%;max-width:600px;margin:0 auto;background:#ffffff;border:1px solid #e5e7eb\">\n    <tr><td style=\"padding:18px 24px;background:#e5394a;color:#ffffff\">\n      <div style=\"font-size:20px;font-weight:700\">NICON</div>\n      <div style=\"font-size:12px;margin:6px 0 0\">KẾ HOẠCH CM &#183; {{eventName}}</div>\n    </td></tr>\n    <tr><td style=\"padding:24px\">\n<p style=\"margin:0 0 16px;font-size:15px;line-height:24px\">Kính gửi <strong>{{recipientName}}</strong>,</p>\n<p style=\"margin:0 0 18px;font-size:14px;line-height:22px\">Kế hoạch CM của dự án dưới đây đang chờ anh/chị xem xét và duyệt trong NICON.</p>\n<div style=\"padding:16px;background:#f8fafc;border:1px solid #e5e7eb\">\n  <div style=\"font-size:12px;font-weight:700;color:#64748b\">DỰ ÁN · KẾ HOẠCH CM v{{version}}</div>\n  <p style=\"margin:8px 0 0;font-size:16px;font-weight:700;line-height:24px\">{{projectCode}}</p>\n  <p style=\"margin:4px 0 0;font-size:14px;line-height:22px\">{{projectName}}</p>\n  <p style=\"margin:16px 0 0;font-size:13px;line-height:20px;color:#64748b\">Lý do lập hoặc điều chỉnh</p>\n  <p style=\"margin:4px 0 0;font-size:14px;line-height:22px;white-space:pre-line\">{{changeReason}}</p>\n</div>\n<div style=\"margin:18px 0 0;padding:16px;background:#eff6ff;border:1px solid #bfdbfe\">\n  <div style=\"font-size:12px;font-weight:700;color:#1d4ed8\">HẠNG MỤC TRONG KẾ HOẠCH</div>\n  <p style=\"margin:8px 0 0;font-size:14px;line-height:22px;white-space:pre-line\">{{changeSummary}}</p>\n</div>\n<p style=\"margin:18px 0 0;font-size:14px;line-height:22px\"><strong>Việc cần làm:</strong> đăng nhập NICON, mở Tiến độ CRM – CM – BCH của dự án, kiểm tra kế hoạch rồi ra quyết định.</p>\n<p style=\"margin:12px 0 0;font-size:13px;line-height:20px;color:#64748b\">Email này chỉ thông báo; việc phê duyệt được thực hiện trong hệ thống.</p>\n<p style=\"margin:22px 0 0;font-size:14px;line-height:22px\">Trân trọng,<br /><strong>NICON</strong></p>\n    </td></tr>\n    <tr><td style=\"padding:12px 24px;background:#f8fafc;color:#64748b;font-size:12px;line-height:18px\">NICON &#183; Th&#244;ng b&#225;o kế hoạch CM</td></tr>\n  </table>\n</div>";
        private const string LegacyCmLegacyBody = "<div style=\"font-family:Arial,sans-serif;max-width:640px;margin:auto;padding:24px;color:#17233b\">\n<div style=\"font-size:20px;font-weight:700\">NICON · KẾ HOẠCH CM · {{eventName}}</div>\n<p>Kính gửi {{recipientName}},</p>\n<p>Kế hoạch CM dự án <strong>{{projectCode}} · {{projectName}}</strong>, phiên bản {{version}} cần được duyệt.</p>\n<p><strong>Lý do:</strong> {{changeReason}}</p>\n<p style=\"white-space:pre-line\">{{changeSummary}}</p>\n<p>Đăng nhập NICON, mở Tiến độ CRM – CM – BCH của dự án để kiểm tra và duyệt. Email chỉ thông báo, không thay thế phê duyệt trên hệ thống.</p>\n<p>Trân trọng,<br />NICON</p>\n</div>";
        private const string LegacyCmSubject = "NICON · {{eventName}} · {{projectCode}} · CM v{{version}}";
        private const string LegacyDecisionBody = "<div style=\"margin:0;padding:24px;background:#f3f6fb;font-family:Arial,sans-serif;color:#1f2937\">\n  <table role=\"presentation\" width=\"100%\" cellspacing=\"0\" cellpadding=\"0\" style=\"width:100%;max-width:600px;margin:0 auto;background:#ffffff;border:1px solid #e5e7eb\">\n    <tr><td style=\"padding:18px 24px;background:#e5394a;color:#ffffff\">\n      <div style=\"font-size:20px;font-weight:700\">NICON</div>\n      <div style=\"font-size:12px;margin:6px 0 0\">KẾT QUẢ DUYỆT B&#193;O GI&#193; &#183; {{quoteCode}}</div>\n    </td></tr>\n    <tr><td style=\"padding:24px\">\n<p style=\"margin:0 0 16px;font-size:15px;line-height:24px\">Kính gửi <strong>{{recipientName}}</strong>,</p>\n<p style=\"margin:0 0 18px;font-size:14px;line-height:22px\"><strong>{{approverName}}</strong> đã ghi nhận kết quả duyệt cho báo giá anh/chị gửi.</p>\n<div style=\"padding:16px;background:#f8fafc;border:1px solid #e5e7eb\">\n  <div style=\"font-size:12px;font-weight:700;color:#64748b\">KẾT QUẢ PHÊ DUYỆT</div>\n  <p style=\"margin:8px 0 0;font-size:18px;font-weight:700;line-height:26px\">{{decisionLabel}}</p>\n  <p style=\"margin:16px 0 0;font-size:16px;font-weight:700;line-height:24px\">{{quoteCode}} · Phiên bản {{quoteVersion}}</p>\n  <p style=\"margin:16px 0 0;font-size:13px;line-height:20px;color:#64748b\">Tổng giá trị</p>\n  <p style=\"margin:4px 0 0;font-size:18px;font-weight:700;line-height:26px\">{{grandTotal}} {{currency}}</p>\n  <p style=\"margin:12px 0 0;font-size:13px;line-height:20px;color:#64748b\">Hiệu lực đến</p>\n  <p style=\"margin:4px 0 0;font-size:14px;font-weight:700;line-height:22px\">{{validUntil}}</p>\n  <p style=\"margin:12px 0 0;font-size:13px;line-height:20px;color:#64748b\">Ghi chú của người duyệt</p>\n  <p style=\"margin:4px 0 0;font-size:14px;line-height:22px\">{{decisionNote}}</p>\n</div>\n<p style=\"margin:16px 0 0;font-size:14px;line-height:22px\"><a href=\"{{quoteUrl}}\">Mở báo giá trong hệ thống</a></p>\n<p style=\"margin:16px 0 0;font-size:13px;line-height:20px;color:#64748b\">Email này chỉ thông báo kết quả; mọi thao tác tiếp theo được thực hiện trong hệ thống.</p>\n<p style=\"margin:22px 0 0;font-size:14px;line-height:22px\">Trân trọng,<br /><strong>NICON</strong></p>\n    </td></tr>\n    <tr><td style=\"padding:12px 24px;background:#f8fafc;color:#64748b;font-size:12px;line-height:18px\">NICON &#183; Kết quả ph&#234; duyệt b&#225;o gi&#225;</td></tr>\n  </table>\n</div>";
        private const string LegacyDecisionSubject = "NICON – Kết quả duyệt báo giá {{quoteCode}}: {{decisionLabel}}";
        private const string LegacyQuoteBody = "<div style=\"margin:0;padding:24px;background:#f3f6fb;font-family:Arial,sans-serif;color:#1f2937\">\n  <table role=\"presentation\" width=\"100%\" cellspacing=\"0\" cellpadding=\"0\" style=\"width:100%;max-width:600px;margin:0 auto;background:#ffffff;border:1px solid #e5e7eb\">\n    <tr><td style=\"padding:18px 24px;background:#e5394a;color:#ffffff\">\n      <div style=\"font-size:20px;font-weight:700\">NICON</div>\n      <div style=\"font-size:12px;margin:6px 0 0\">Y&#202;U CẦU DUYỆT B&#193;O GI&#193; &#183; {{quoteCode}}</div>\n    </td></tr>\n    <tr><td style=\"padding:24px\">\n<p style=\"margin:0 0 16px;font-size:15px;line-height:24px\">Kính gửi <strong>{{recipientName}}</strong>,</p>\n<p style=\"margin:0 0 18px;font-size:14px;line-height:22px\"><strong>{{senderName}}</strong> đã gửi báo giá để anh/chị kiểm tra và phê duyệt.</p>\n<div style=\"padding:16px;background:#f8fafc;border:1px solid #e5e7eb\">\n  <div style=\"font-size:12px;font-weight:700;color:#64748b\">THÔNG TIN BÁO GIÁ</div>\n  <p style=\"margin:8px 0 0;font-size:16px;font-weight:700;line-height:24px\">{{quoteCode}} · Phiên bản {{quoteVersion}}</p>\n  <p style=\"margin:16px 0 0;font-size:13px;line-height:20px;color:#64748b\">Tổng giá trị</p>\n  <p style=\"margin:4px 0 0;font-size:18px;font-weight:700;line-height:26px\">{{grandTotal}} {{currency}}</p>\n  <p style=\"margin:12px 0 0;font-size:13px;line-height:20px;color:#64748b\">Hiệu lực đến</p>\n  <p style=\"margin:4px 0 0;font-size:14px;font-weight:700;line-height:22px\">{{validUntil}}</p>\n</div>\n<div style=\"margin:18px 0 0;padding:16px;background:#fff1f2;color:#9f1239;font-size:14px;line-height:22px\">Vui lòng đăng nhập NICON, kiểm tra báo giá và ghi nhận quyết định trong hệ thống.</div>\n<p style=\"margin:16px 0 0;font-size:14px;line-height:22px\"><a href=\"{{quoteUrl}}\">Mở báo giá để duyệt hoặc từ chối</a></p>\n<p style=\"margin:16px 0 0;font-size:13px;line-height:20px;color:#64748b\">Email này chỉ thông báo; quyết định phê duyệt không được thực hiện qua email.</p>\n<p style=\"margin:22px 0 0;font-size:14px;line-height:22px\">Trân trọng,<br /><strong>NICON</strong></p>\n    </td></tr>\n    <tr><td style=\"padding:12px 24px;background:#f8fafc;color:#64748b;font-size:12px;line-height:18px\">NICON &#183; Th&#244;ng b&#225;o ph&#234; duyệt b&#225;o gi&#225;</td></tr>\n  </table>\n</div>";
        private const string LegacyQuoteSubject = "NICON – Duyệt báo giá {{quoteCode}}";
        private const string LegacyScheduleBody = "<div style=\"margin:0;padding:24px;background:#f3f6fb;font-family:Arial,sans-serif;color:#1f2937\">\n  <table role=\"presentation\" width=\"100%\" cellspacing=\"0\" cellpadding=\"0\" style=\"width:100%;max-width:600px;margin:0 auto;background:#ffffff;border:1px solid #e5e7eb\">\n    <tr><td style=\"padding:18px 24px;background:#e5394a;color:#ffffff\">\n      <div style=\"font-size:20px;font-weight:700\">NICON</div>\n      <div style=\"font-size:12px;margin:6px 0 0\">TIẾN ĐỘ TỔNG THỂ &#183; {{eventName}}</div>\n    </td></tr>\n    <tr><td style=\"padding:24px\">\n<p style=\"margin:0 0 16px;font-size:15px;line-height:24px\">Kính gửi <strong>{{recipientName}}</strong>,</p>\n<p style=\"margin:0 0 18px;font-size:14px;line-height:22px\">Tiến độ tổng thể của dự án dưới đây đang cần anh/chị theo dõi trong NICON.</p>\n<div style=\"padding:16px;background:#f8fafc;border:1px solid #e5e7eb\">\n  <div style=\"font-size:12px;font-weight:700;color:#64748b\">DỰ ÁN · PHIÊN BẢN v{{version}}</div>\n  <p style=\"margin:8px 0 0;font-size:16px;font-weight:700;line-height:24px\">{{projectCode}}</p>\n  <p style=\"margin:4px 0 0;font-size:14px;line-height:22px\">{{projectName}}</p>\n  <p style=\"margin:16px 0 0;font-size:13px;line-height:20px;color:#64748b\">Lý do cập nhật</p>\n  <p style=\"margin:4px 0 0;font-size:14px;line-height:22px;white-space:pre-line\">{{changeReason}}</p>\n</div>\n<div style=\"margin:18px 0 0;padding:16px;background:#fff1f2;border:1px solid #fecdd3\">\n  <div style=\"font-size:12px;font-weight:700;color:#9f1239\">THAY ĐỔI SO VỚI BẢN ĐÃ PHÁT HÀNH TRƯỚC</div>\n  <p style=\"margin:8px 0 0;font-size:14px;line-height:22px;white-space:pre-line\">{{changeSummary}}</p>\n</div>\n<p style=\"margin:18px 0 0;font-size:14px;line-height:22px\">Vui lòng đăng nhập NICON, mở tiến độ tổng thể của dự án và thực hiện bước được giao.</p>\n<p style=\"margin:12px 0 0;font-size:13px;line-height:20px;color:#64748b\">Email này chỉ thông báo; việc phê duyệt và cập nhật tiến độ được thực hiện trong hệ thống.</p>\n<p style=\"margin:22px 0 0;font-size:14px;line-height:22px\">Trân trọng,<br /><strong>NICON</strong></p>\n    </td></tr>\n    <tr><td style=\"padding:12px 24px;background:#f8fafc;color:#64748b;font-size:12px;line-height:18px\">NICON &#183; Th&#244;ng b&#225;o tiến độ dự &#225;n</td></tr>\n  </table>\n</div>";
        private const string LegacyScheduleLegacyBody = "<div style=\"font-family:Arial,sans-serif;max-width:640px;margin:auto;padding:24px;color:#17233b\"><p><strong>NICON · {{eventName}}</strong></p><p>Kính gửi {{recipientName}},</p><p>Tiến độ tổng thể dự án <strong>{{projectCode}} · {{projectName}}</strong>, phiên bản v{{version}}.</p><p><strong>Lý do cập nhật:</strong> {{changeReason}}</p><p><strong>Thay đổi so với bản đã phát hành trước:</strong><br />{{changeSummary}}</p><p>Vui lòng đăng nhập NICON để xem tiến độ và thực hiện bước được giao.</p></div>";
        private const string LegacyScheduleSubject = "NICON · {{eventName}} · {{projectCode}} · v{{version}}";
        private const string LegacyWorkPackageBody = "<div style=\"margin:0;padding:24px;background:#f3f6fb;font-family:Arial,sans-serif;color:#1f2937\">\n  <table role=\"presentation\" width=\"100%\" cellspacing=\"0\" cellpadding=\"0\" style=\"width:100%;max-width:600px;margin:0 auto;background:#ffffff;border:1px solid #e5e7eb\">\n    <tr><td style=\"padding:18px 24px;background:#e5394a;color:#ffffff\">\n      <div style=\"font-size:20px;font-weight:700\">NICON</div>\n      <div style=\"font-size:12px;margin:6px 0 0\">Y&#202;U CẦU PH&#202; DUYỆT &#183; {{workPackageCode}}</div>\n    </td></tr>\n    <tr><td style=\"padding:24px\">\n<p style=\"margin:0 0 16px;font-size:15px;line-height:24px\">Kính gửi <strong>{{recipientName}}</strong>,</p>\n<p style=\"margin:0 0 18px;font-size:14px;line-height:22px\"><strong>{{senderName}}</strong> đã gửi hồ sơ để anh/chị kiểm tra và phê duyệt.</p>\n<div style=\"padding:16px;background:#f8fafc;border:1px solid #e5e7eb\">\n  <div style=\"font-size:12px;font-weight:700;color:#64748b\">NHÓM CÔNG VIỆC</div>\n  <p style=\"margin:8px 0 0;font-size:16px;font-weight:700;line-height:24px\">{{workPackageCode}}</p>\n  <p style=\"margin:4px 0 0;font-size:14px;line-height:22px\">{{workPackageName}}</p>\n  <p style=\"margin:16px 0 0;font-size:13px;line-height:20px;color:#64748b\">Loại hồ sơ</p>\n  <p style=\"margin:4px 0 0;font-size:14px;font-weight:700;line-height:22px\">{{recordType}}</p>\n  <p style=\"margin:12px 0 0;font-size:13px;line-height:20px;color:#64748b\">Hồ sơ</p>\n  <p style=\"margin:4px 0 0;font-size:14px;font-weight:700;line-height:22px\">{{recordReference}}</p>\n</div>\n<div style=\"margin:18px 0 0;padding:16px;background:#fff1f2;color:#9f1239;font-size:14px;line-height:22px\">Vui lòng đăng nhập hệ thống NICON và mở nhóm công việc trên để xem chi tiết.</div>\n<p style=\"margin:16px 0 0;font-size:14px;line-height:22px\"><a href=\"{{workPackageUrl}}\">Mở nhóm công việc trong NICON</a></p>\n<p style=\"margin:16px 0 0;font-size:13px;line-height:20px;color:#64748b\">Email này chỉ thông báo; quyết định phê duyệt được thực hiện trong hệ thống.</p>\n<p style=\"margin:22px 0 0;font-size:14px;line-height:22px\">Trân trọng,<br /><strong>NICON</strong></p>\n    </td></tr>\n    <tr><td style=\"padding:12px 24px;background:#f8fafc;color:#64748b;font-size:12px;line-height:18px\">NICON &#183; Th&#244;ng b&#225;o ph&#234; duyệt hồ sơ</td></tr>\n  </table>\n</div>";
        private const string LegacyWorkPackageLegacyBody = "<div style='font-family:Arial,sans-serif;max-width:640px;margin:auto;padding:24px;color:#17233b'><p style='color:#ed1c24;font-size:20px'><strong>NICON – Yêu cầu phê duyệt</strong></p><p>Kính gửi {{recipientName}},</p><p>{{senderName}} đã gửi hồ sơ để anh/chị kiểm tra và phê duyệt.</p><p><strong>Nhóm công việc:</strong> {{workPackageCode}} · {{workPackageName}}</p><p><strong>Loại hồ sơ:</strong> {{recordType}}</p><p><strong>Hồ sơ:</strong> {{recordReference}}</p><p>Vui lòng đăng nhập hệ thống NICON và mở nhóm công việc trên để xem chi tiết. Email này chỉ thông báo; quyết định phê duyệt được thực hiện trong hệ thống.</p></div>";
        private const string LegacyWorkPackageSubject = "NICON – Yêu cầu duyệt {{workPackageCode}}";

        private static string Sql(string value) => "N'" + value.Replace("'", "''") + "'";

        // Copies each edited legacy pair to its new codes; the stored link token becomes {{link}}. Line breaks are
        // ignored when comparing, as the old CM template did.
        private static string CopyTemplatesSql()
        {
            var sql = new System.Text.StringBuilder("DECLARE @s nvarchar(max), @b nvarchar(max);\n");
            foreach (var pair in Pairs)
            {
                var bodyIsDefault = string.Join(" OR ", pair.DefaultBodies.Select(body =>
                    $"REPLACE(@b, NCHAR(13), N'') COLLATE Latin1_General_BIN2 = REPLACE({Sql(body)}, NCHAR(13), N'') COLLATE Latin1_General_BIN2"));
                sql.Append($"SELECT @s = NULL, @b = NULL;\n");
                sql.Append($"SELECT TOP 1 @s = COALESCE({pair.Column}SubjectTemplate, {Sql(pair.DefaultSubject)}), ");
                sql.Append($"@b = COALESCE({pair.Column}BodyTemplate, {Sql(pair.DefaultBodies[0])}) FROM site_settings ORDER BY Id;\n");
                sql.Append($"IF @s IS NOT NULL AND (@s COLLATE Latin1_General_BIN2 <> {Sql(pair.DefaultSubject)} COLLATE Latin1_General_BIN2 OR NOT ({bodyIsDefault}))\nBEGIN\n");
                if (pair.LinkToken is not null) sql.Append($"    SET @b = REPLACE(@b, {Sql(pair.LinkToken)}, N'{{{{link}}}}');\n");
                foreach (var code in pair.Codes)
                {
                    sql.Append($"    IF EXISTS (SELECT 1 FROM approval_email_templates WHERE Code = {Sql(code)})\n");
                    sql.Append($"        UPDATE approval_email_templates SET SubjectVi = @s, BodyVi = @b, UpdatedAt = SYSUTCDATETIME() WHERE Code = {Sql(code)};\n");
                    sql.Append("    ELSE\n");
                    sql.Append($"        INSERT INTO approval_email_templates (Code, Enabled, SubjectVi, BodyVi, UpdatedAt) VALUES ({Sql(code)}, 1, @s, @b, SYSUTCDATETIME());\n");
                }
                sql.Append("END;\n");
            }
            return sql.ToString();
        }

        // Rollback: puts back what the old tables can hold and cancels the shared copies of rows still waiting, so the
        // old and the shared worker never send the same email. Rows the old tables cannot hold (delegate rows, results
        // other than quote decisions, withdrawn and reassigned notices) stay in approval_emails. Schedule and CM
        // template text stays NULL so the old code uses its built-in default: the new text uses {{link}}, which the old
        // schedule templates do not know.
        private const string CopyBackSql = """
            SELECT a.Id, a.TemplateCode, a.RefEntityType, a.RefEntityId, a.Kind, a.ToUserId, a.ToEmail, a.CcEmailsJson, a.Subject, a.Body,
                   CASE a.Status WHEN N'Pending' THEN N'Pending' WHEN N'Sent' THEN N'Sent' ELSE N'NeedsReview' END AS LegacyStatus,
                   a.Status, a.AttemptCount, a.NextAttemptAt, a.CreatedAt, a.AttemptedAt, a.SentAt
            INTO #restore
            FROM approval_emails a
            WHERE a.DelegationId IS NULL AND (
                a.TemplateCode IN (N'quote.approval-requested', N'quote.approved', N'quote.rejected') AND EXISTS (SELECT 1 FROM quotes q WHERE q.Id = a.RefEntityId)
                OR a.TemplateCode = N'input-price-offer.requested' AND EXISTS (SELECT 1 FROM procurement_input_price_offers o WHERE o.Id = a.RefEntityId)
                OR a.TemplateCode = N'finance-review.requested' AND EXISTS (SELECT 1 FROM department_finance_reviews f WHERE f.Id = a.RefEntityId)
                OR a.TemplateCode = N'work-package-boq.requested' AND EXISTS (SELECT 1 FROM project_boq_revisions b WHERE b.Id = a.RefEntityId AND b.SourceWorkPackageId IS NOT NULL)
                OR a.TemplateCode IN (N'project-schedule.approval-requested', N'project-schedule.published') AND EXISTS (SELECT 1 FROM project_schedule_revisions r WHERE r.Id = a.RefEntityId)
                OR a.TemplateCode = N'cm-schedule.approval-requested' AND EXISTS (SELECT 1 FROM cm_schedule_baselines c WHERE c.Id = a.RefEntityId));

            INSERT INTO quote_approval_emails (QuoteId, ApproverUserId, RecipientUserId, Kind, Decision, ToEmail, CcEmailsJson, Subject, Body, Status, CreatedAt, AttemptedAt, SentAt)
            SELECT RefEntityId, ToUserId, CASE WHEN Kind = N'Result' THEN ToUserId END,
                   CASE WHEN Kind = N'Result' THEN N'Decision' ELSE N'Request' END,
                   CASE TemplateCode WHEN N'quote.approved' THEN N'Approved' WHEN N'quote.rejected' THEN N'Rejected' END,
                   ToEmail, CcEmailsJson, Subject, Body, LegacyStatus, CreatedAt, AttemptedAt, SentAt
            FROM #restore WHERE TemplateCode LIKE N'quote.%';

            INSERT INTO work_package_approval_emails (WorkPackageId, RecordType, RecordId, AuthorUserId, RecipientUserId, ToEmail, LeadEmail,
                CcEmailsJson, Subject, Body, PreviewHash, Status, CreatedAt, AttemptedAt, SentAt)
            SELECT p.Id, CASE x.TemplateCode WHEN N'input-price-offer.requested' THEN N'InputPriceOffer'
                        WHEN N'finance-review.requested' THEN N'FinanceReview' ELSE N'ProjectBoqRevision' END,
                   x.RefEntityId, COALESCE(o.CreatedByUserId, f.CreatedByUserId, b.PreparedByUserId, x.ToUserId), x.ToUserId, x.ToEmail,
                   COALESCE(lead.Email, N''), x.CcEmailsJson, x.Subject, x.Body, N'restored-' + CAST(x.Id AS nvarchar(20)),
                   x.LegacyStatus, x.CreatedAt, x.AttemptedAt, x.SentAt
            FROM #restore x
            LEFT JOIN procurement_input_price_offers o ON x.TemplateCode = N'input-price-offer.requested' AND o.Id = x.RefEntityId
            LEFT JOIN department_finance_reviews f ON x.TemplateCode = N'finance-review.requested' AND f.Id = x.RefEntityId
            LEFT JOIN project_boq_revisions b ON x.TemplateCode = N'work-package-boq.requested' AND b.Id = x.RefEntityId
            JOIN department_work_packages p ON p.Id = COALESCE(o.WorkPackageId, f.WorkPackageId, b.SourceWorkPackageId)
            LEFT JOIN users lead ON lead.Id = p.LeadUserId
            WHERE x.TemplateCode IN (N'input-price-offer.requested', N'finance-review.requested', N'work-package-boq.requested');

            INSERT INTO project_schedule_emails (OperationalProjectId, RevisionId, CmScheduleBaselineId, RecipientUserId, ToEmail, Subject, Body,
                Status, AttemptCount, NextAttemptAt, CreatedAt, LastAttemptAt, SentAt)
            SELECT COALESCE(r.OperationalProjectId, c.OperationalProjectId), COALESCE(r.Id, c.CrmRevisionId), c.Id, x.ToUserId, x.ToEmail,
                   x.Subject, x.Body, x.LegacyStatus, x.AttemptCount, x.NextAttemptAt, x.CreatedAt, x.AttemptedAt, x.SentAt
            FROM #restore x
            LEFT JOIN project_schedule_revisions r ON x.TemplateCode LIKE N'project-schedule.%' AND r.Id = x.RefEntityId
            LEFT JOIN cm_schedule_baselines c ON x.TemplateCode = N'cm-schedule.approval-requested' AND c.Id = x.RefEntityId
            WHERE x.TemplateCode LIKE N'project-schedule.%' OR x.TemplateCode = N'cm-schedule.approval-requested';

            UPDATE approval_emails SET Status = N'Cancelled'
            WHERE Id IN (SELECT Id FROM #restore WHERE Status = N'Pending');

            UPDATE site_settings SET
                QuoteApprovalEmailSubjectTemplate = (SELECT SubjectVi FROM approval_email_templates WHERE Code = N'quote.approval-requested'),
                QuoteApprovalEmailBodyTemplate = (SELECT REPLACE(BodyVi, N'{{link}}', N'{{quoteUrl}}') FROM approval_email_templates WHERE Code = N'quote.approval-requested'),
                -- The old decision template served both outcomes through {{decisionLabel}}; the shared
                -- quote.approved text says "approved", so NULL brings back the old default instead.
                QuoteApprovalDecisionEmailSubjectTemplate = NULL,
                QuoteApprovalDecisionEmailBodyTemplate = NULL,
                WorkPackageApprovalEmailSubjectTemplate = (SELECT SubjectVi FROM approval_email_templates WHERE Code = N'input-price-offer.requested'),
                WorkPackageApprovalEmailBodyTemplate = (SELECT REPLACE(BodyVi, N'{{link}}', N'{{workPackageUrl}}') FROM approval_email_templates WHERE Code = N'input-price-offer.requested');

            DROP TABLE #restore;
            """;
    }
}
