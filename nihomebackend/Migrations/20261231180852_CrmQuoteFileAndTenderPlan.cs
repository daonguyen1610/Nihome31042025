using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace nihomebackend.Migrations
{
    /// <inheritdoc />
    public partial class CrmQuoteFileAndTenderPlan : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<DateTime>(
                name: "SubmissionDeadline",
                table: "tenders",
                type: "datetime2",
                nullable: true,
                oldClrType: typeof(DateTime),
                oldType: "datetime2");

            migrationBuilder.AlterColumn<int>(
                name: "InvitationReceivedByUserId",
                table: "tenders",
                type: "int",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "int");

            migrationBuilder.AddColumn<DateTime>(
                name: "InternalDeadline",
                table: "tender_submission_items",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Note",
                table: "tender_submission_items",
                type: "nvarchar(4000)",
                maxLength: 4000,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "OwnerUserId",
                table: "tender_submission_items",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SectionCode",
                table: "tender_submission_items",
                type: "nvarchar(80)",
                maxLength: 80,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Note",
                table: "tender_checklist_items",
                type: "nvarchar(4000)",
                maxLength: 4000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SectionCode",
                table: "tender_checklist_items",
                type: "nvarchar(80)",
                maxLength: 80,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AlterColumn<DateTime>(
                name: "ValidUntil",
                table: "quotes",
                type: "datetime2",
                nullable: true,
                oldClrType: typeof(DateTime),
                oldType: "datetime2");

            migrationBuilder.AlterColumn<int>(
                name: "OpportunityId",
                table: "quotes",
                type: "int",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "int");

            migrationBuilder.AddColumn<int>(
                name: "CustomerId",
                table: "quotes",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "ProjectNameText",
                table: "quotes",
                type: "nvarchar(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsMain",
                table: "quote_documents",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "EvidenceJson",
                table: "quote_approval_logs",
                type: "nvarchar(max)",
                nullable: true);

            // Old quotes take the customer of their opportunity before the foreign key is added.
            migrationBuilder.Sql("""
                UPDATE q SET CustomerId = o.CustomerId
                FROM dbo.quotes AS q
                JOIN dbo.opportunities AS o ON o.Id = q.OpportunityId
                WHERE q.CustomerId = 0;

                IF EXISTS (SELECT 1 FROM dbo.quotes AS q
                           LEFT JOIN dbo.customers AS c ON c.Id = q.CustomerId
                           WHERE c.Id IS NULL)
                    THROW 51000, 'Quote customer backfill is incomplete.', 1;
                """);

            // Old checklist rows get one of the two sections of the new tender form.
            migrationBuilder.Sql("""
                UPDATE dbo.tender_checklist_items
                SET SectionCode = CASE
                        WHEN DocumentKind IN (N'BidSecurity', N'Boq')
                          OR TemplateCode IN (N'bid-bond', N'bid-security', N'boq')
                        THEN N'FINANCIAL' ELSE N'TECHNICAL' END
                WHERE SectionCode = N'';
                """);

            migrationBuilder.CreateIndex(
                name: "IX_quotes_CustomerId",
                table: "quotes",
                column: "CustomerId");

            migrationBuilder.CreateIndex(
                name: "IX_quote_documents_QuoteId",
                table: "quote_documents",
                column: "QuoteId",
                unique: true,
                filter: "[IsMain] = 1");

            migrationBuilder.AddForeignKey(
                name: "FK_quotes_customers_CustomerId",
                table: "quotes",
                column: "CustomerId",
                principalTable: "customers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                IF EXISTS (SELECT 1 FROM [quotes] WHERE [OpportunityId] IS NULL OR [Method] = N'File')
                    OR EXISTS (SELECT 1 FROM [tenders] WHERE [SubmissionDeadline] IS NULL OR [InvitationReceivedByUserId] IS NULL)
                    THROW 51000, 'Cannot downgrade CRM quote and tender schema while file quotes, quotes without opportunities, or tenders without a deadline or receiver exist.', 1;
                """);

            migrationBuilder.DropForeignKey(
                name: "FK_quotes_customers_CustomerId",
                table: "quotes");

            migrationBuilder.DropIndex(
                name: "IX_quotes_CustomerId",
                table: "quotes");

            migrationBuilder.DropIndex(
                name: "IX_quote_documents_QuoteId",
                table: "quote_documents");

            migrationBuilder.DropColumn(
                name: "InternalDeadline",
                table: "tender_submission_items");

            migrationBuilder.DropColumn(
                name: "Note",
                table: "tender_submission_items");

            migrationBuilder.DropColumn(
                name: "OwnerUserId",
                table: "tender_submission_items");

            migrationBuilder.DropColumn(
                name: "SectionCode",
                table: "tender_submission_items");

            migrationBuilder.DropColumn(
                name: "Note",
                table: "tender_checklist_items");

            migrationBuilder.DropColumn(
                name: "SectionCode",
                table: "tender_checklist_items");

            migrationBuilder.DropColumn(
                name: "CustomerId",
                table: "quotes");

            migrationBuilder.DropColumn(
                name: "ProjectNameText",
                table: "quotes");

            migrationBuilder.DropColumn(
                name: "IsMain",
                table: "quote_documents");

            migrationBuilder.DropColumn(
                name: "EvidenceJson",
                table: "quote_approval_logs");

            migrationBuilder.AlterColumn<DateTime>(
                name: "SubmissionDeadline",
                table: "tenders",
                type: "datetime2",
                nullable: false,
                defaultValue: new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified),
                oldClrType: typeof(DateTime),
                oldType: "datetime2",
                oldNullable: true);

            migrationBuilder.AlterColumn<int>(
                name: "InvitationReceivedByUserId",
                table: "tenders",
                type: "int",
                nullable: false,
                defaultValue: 0,
                oldClrType: typeof(int),
                oldType: "int",
                oldNullable: true);

            migrationBuilder.AlterColumn<DateTime>(
                name: "ValidUntil",
                table: "quotes",
                type: "datetime2",
                nullable: false,
                defaultValue: new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified),
                oldClrType: typeof(DateTime),
                oldType: "datetime2",
                oldNullable: true);

            migrationBuilder.AlterColumn<int>(
                name: "OpportunityId",
                table: "quotes",
                type: "int",
                nullable: false,
                defaultValue: 0,
                oldClrType: typeof(int),
                oldType: "int",
                oldNullable: true);
        }
    }
}
