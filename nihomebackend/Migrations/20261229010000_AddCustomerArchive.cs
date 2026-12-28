using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace nihomebackend.Migrations
{
    /// <summary>
    /// #739: customers can be archived. Purge jobs of an earlier version that already removed the customer
    /// return to the queue, so the worker finishes their file and audit cleanup.
    /// </summary>
    public partial class AddCustomerArchive : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ArchiveReason",
                table: "customers",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ArchivedAt",
                table: "customers",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ArchivedByUserId",
                table: "customers",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "RestoreUntil",
                table: "customers",
                type: "datetime2",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_customers_ArchivedByUserId",
                table: "customers",
                column: "ArchivedByUserId");

            migrationBuilder.AddForeignKey(
                name: "FK_customers_users_ArchivedByUserId",
                table: "customers",
                column: "ArchivedByUserId",
                principalTable: "users",
                principalColumn: "Id");

            migrationBuilder.Sql("""
                UPDATE op
                SET Status = N'Failed', NextAttemptAt = SYSUTCDATETIME(), AttemptCount = 0
                FROM dbo.hard_delete_operations AS op
                WHERE op.ResourceType = N'Customer'
                  AND op.Status = N'ManualActionRequired'
                  AND op.HasIrreversibleStep = 1
                  AND NOT EXISTS (
                      SELECT 1
                      FROM dbo.customers AS customer
                      WHERE customer.Id = TRY_CONVERT(int, op.ResourceId)
                  );
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Dropping the columns would put archived customers back in use with no trace,
            // and an older worker would treat a pending purge as approved.
            migrationBuilder.Sql("""
                IF EXISTS (SELECT 1 FROM dbo.customers WHERE ArchivedAt IS NOT NULL)
                    THROW 51000, 'Archived customers exist. Restore or purge them before rolling back.', 1;
                IF EXISTS (SELECT 1 FROM dbo.hard_delete_operations
                           WHERE ResourceType = N'Customer' AND Status NOT IN (N'Completed', N'Cancelled'))
                    THROW 51000, 'Customer purge jobs are still open. Finish or cancel them before rolling back.', 1;
                """);

            migrationBuilder.DropForeignKey(name: "FK_customers_users_ArchivedByUserId", table: "customers");

            migrationBuilder.DropIndex(name: "IX_customers_ArchivedByUserId", table: "customers");

            migrationBuilder.DropColumn(name: "ArchiveReason", table: "customers");

            migrationBuilder.DropColumn(name: "ArchivedAt", table: "customers");

            migrationBuilder.DropColumn(name: "ArchivedByUserId", table: "customers");

            migrationBuilder.DropColumn(name: "RestoreUntil", table: "customers");
        }
    }
}
