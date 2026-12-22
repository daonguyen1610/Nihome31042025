using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace nihomebackend.Migrations
{
    /// <inheritdoc />
    public partial class AddQsPendingVoAndVoClientConfirmation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "ClientConfirmationDocumentId",
                table: "variation_orders",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ClientConfirmedByUserId",
                table: "variation_orders",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "ClientConfirmedOn",
                table: "variation_orders",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "PendingVoQuantity",
                table: "construction_qs_batch_lines",
                type: "decimal(18,6)",
                precision: 18,
                scale: 6,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.CreateIndex(
                name: "IX_variation_orders_ClientConfirmationDocumentId",
                table: "variation_orders",
                column: "ClientConfirmationDocumentId");

            migrationBuilder.CreateIndex(
                name: "IX_variation_orders_ClientConfirmedByUserId",
                table: "variation_orders",
                column: "ClientConfirmedByUserId");

            migrationBuilder.AddForeignKey(
                name: "FK_variation_orders_project_documents_ClientConfirmationDocumentId",
                table: "variation_orders",
                column: "ClientConfirmationDocumentId",
                principalTable: "project_documents",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_variation_orders_users_ClientConfirmedByUserId",
                table: "variation_orders",
                column: "ClientConfirmedByUserId",
                principalTable: "users",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_variation_orders_project_documents_ClientConfirmationDocumentId",
                table: "variation_orders");

            migrationBuilder.DropForeignKey(
                name: "FK_variation_orders_users_ClientConfirmedByUserId",
                table: "variation_orders");

            migrationBuilder.DropIndex(
                name: "IX_variation_orders_ClientConfirmationDocumentId",
                table: "variation_orders");

            migrationBuilder.DropIndex(
                name: "IX_variation_orders_ClientConfirmedByUserId",
                table: "variation_orders");

            migrationBuilder.DropColumn(
                name: "ClientConfirmationDocumentId",
                table: "variation_orders");

            migrationBuilder.DropColumn(
                name: "ClientConfirmedByUserId",
                table: "variation_orders");

            migrationBuilder.DropColumn(
                name: "ClientConfirmedOn",
                table: "variation_orders");

            migrationBuilder.DropColumn(
                name: "PendingVoQuantity",
                table: "construction_qs_batch_lines");
        }
    }
}
