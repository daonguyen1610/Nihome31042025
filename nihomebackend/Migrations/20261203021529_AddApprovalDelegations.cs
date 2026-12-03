using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace nihomebackend.Migrations
{
    /// <inheritdoc />
    public partial class AddApprovalDelegations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "approval_delegations",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    DelegatorUserId = table.Column<int>(type: "int", nullable: false),
                    DelegateUserId = table.Column<int>(type: "int", nullable: false),
                    StartDate = table.Column<DateOnly>(type: "date", nullable: false),
                    EndDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Sources = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedByUserId = table.Column<int>(type: "int", nullable: false),
                    RevokedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    RevokedByUserId = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_approval_delegations", x => x.Id);
                    table.CheckConstraint("CK_approval_delegations_dates", "[EndDate] >= [StartDate]");
                    table.ForeignKey(
                        name: "FK_approval_delegations_users_CreatedByUserId",
                        column: x => x.CreatedByUserId,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_approval_delegations_users_DelegateUserId",
                        column: x => x.DelegateUserId,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_approval_delegations_users_DelegatorUserId",
                        column: x => x.DelegatorUserId,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_approval_delegations_users_RevokedByUserId",
                        column: x => x.RevokedByUserId,
                        principalTable: "users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "approval_delegation_uses",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ApprovalDelegationId = table.Column<int>(type: "int", nullable: false),
                    Source = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    RecordId = table.Column<int>(type: "int", nullable: false),
                    Action = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    DecidedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_approval_delegation_uses", x => x.Id);
                    table.ForeignKey(
                        name: "FK_approval_delegation_uses_approval_delegations_ApprovalDelegationId",
                        column: x => x.ApprovalDelegationId,
                        principalTable: "approval_delegations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_approval_delegation_uses_ApprovalDelegationId",
                table: "approval_delegation_uses",
                column: "ApprovalDelegationId");

            migrationBuilder.CreateIndex(
                name: "IX_approval_delegation_uses_Source_RecordId",
                table: "approval_delegation_uses",
                columns: new[] { "Source", "RecordId" });

            migrationBuilder.CreateIndex(
                name: "IX_approval_delegations_CreatedByUserId",
                table: "approval_delegations",
                column: "CreatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_approval_delegations_DelegateUserId_StartDate_EndDate",
                table: "approval_delegations",
                columns: new[] { "DelegateUserId", "StartDate", "EndDate" });

            migrationBuilder.CreateIndex(
                name: "IX_approval_delegations_DelegatorUserId_StartDate_EndDate",
                table: "approval_delegations",
                columns: new[] { "DelegatorUserId", "StartDate", "EndDate" });

            migrationBuilder.CreateIndex(
                name: "IX_approval_delegations_RevokedByUserId",
                table: "approval_delegations",
                column: "RevokedByUserId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "approval_delegation_uses");

            migrationBuilder.DropTable(
                name: "approval_delegations");
        }
    }
}
