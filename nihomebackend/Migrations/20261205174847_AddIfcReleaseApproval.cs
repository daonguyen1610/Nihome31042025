using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace nihomebackend.Migrations
{
    /// <inheritdoc />
    public partial class AddIfcReleaseApproval : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "ApprovalStepIndex",
                table: "ifc_releases",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ApprovalStepsJson",
                table: "ifc_releases",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "SubmittedAt",
                table: "ifc_releases",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "SubmittedByUserId",
                table: "ifc_releases",
                type: "int",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ifc_release_decisions",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    IfcReleaseId = table.Column<int>(type: "int", nullable: false),
                    Action = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    StepOrder = table.Column<int>(type: "int", nullable: true),
                    StepName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    ActorUserId = table.Column<int>(type: "int", nullable: false),
                    OnBehalfOfUserId = table.Column<int>(type: "int", nullable: true),
                    Reason = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ifc_release_decisions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ifc_release_decisions_ifc_releases_IfcReleaseId",
                        column: x => x.IfcReleaseId,
                        principalTable: "ifc_releases",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ifc_release_decisions_users_ActorUserId",
                        column: x => x.ActorUserId,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_ifc_release_decisions_users_OnBehalfOfUserId",
                        column: x => x.OnBehalfOfUserId,
                        principalTable: "users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateIndex(
                name: "IX_ifc_releases_SubmittedByUserId",
                table: "ifc_releases",
                column: "SubmittedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_ifc_release_decisions_ActorUserId",
                table: "ifc_release_decisions",
                column: "ActorUserId");

            migrationBuilder.CreateIndex(
                name: "IX_ifc_release_decisions_IfcReleaseId",
                table: "ifc_release_decisions",
                column: "IfcReleaseId");

            migrationBuilder.CreateIndex(
                name: "IX_ifc_release_decisions_OnBehalfOfUserId",
                table: "ifc_release_decisions",
                column: "OnBehalfOfUserId");

            migrationBuilder.AddForeignKey(
                name: "FK_ifc_releases_users_SubmittedByUserId",
                table: "ifc_releases",
                column: "SubmittedByUserId",
                principalTable: "users",
                principalColumn: "Id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_ifc_releases_users_SubmittedByUserId",
                table: "ifc_releases");

            migrationBuilder.DropTable(
                name: "ifc_release_decisions");

            migrationBuilder.DropIndex(
                name: "IX_ifc_releases_SubmittedByUserId",
                table: "ifc_releases");

            migrationBuilder.DropColumn(
                name: "ApprovalStepIndex",
                table: "ifc_releases");

            migrationBuilder.DropColumn(
                name: "ApprovalStepsJson",
                table: "ifc_releases");

            migrationBuilder.DropColumn(
                name: "SubmittedAt",
                table: "ifc_releases");

            migrationBuilder.DropColumn(
                name: "SubmittedByUserId",
                table: "ifc_releases");
        }
    }
}
