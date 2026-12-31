using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace nihomebackend.Migrations
{
    /// <inheritdoc />
    public partial class AddHseSeriousIncidents : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Language",
                table: "users",
                type: "nvarchar(5)",
                maxLength: 5,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "AlertFailedCount",
                table: "hse_violations",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "AlertRecipientCount",
                table: "hse_violations",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTime>(
                name: "AlertSentAt",
                table: "hse_violations",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "IncidentCause",
                table: "hse_violations",
                type: "nvarchar(4000)",
                maxLength: 4000,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "IncidentKinds",
                table: "hse_violations",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "RecordType",
                table: "hse_violations",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "Violation");

            migrationBuilder.AddColumn<int>(
                name: "SeriouslyInjuredCount",
                table: "hse_violations",
                type: "int",
                nullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "Kind",
                table: "hse_violation_evidence",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(20)",
                oldMaxLength: 20);

            migrationBuilder.CreateTable(
                name: "hse_incident_declarations",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    HseViolationId = table.Column<int>(type: "int", nullable: false),
                    Duty = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    DeclaredBy = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    ReceivingAgency = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    DeclaredAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ExemptionReason = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    CreatedByUserId = table.Column<int>(type: "int", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_hse_incident_declarations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_hse_incident_declarations_hse_violations_HseViolationId",
                        column: x => x.HseViolationId,
                        principalTable: "hse_violations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_hse_incident_declarations_users_CreatedByUserId",
                        column: x => x.CreatedByUserId,
                        principalTable: "users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateIndex(
                name: "IX_hse_incident_declarations_CreatedByUserId",
                table: "hse_incident_declarations",
                column: "CreatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_hse_incident_declarations_HseViolationId_Duty",
                table: "hse_incident_declarations",
                columns: new[] { "HseViolationId", "Duty" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Language",
                table: "users");

            migrationBuilder.DropTable(
                name: "hse_incident_declarations");

            migrationBuilder.DropColumn(
                name: "AlertFailedCount",
                table: "hse_violations");

            migrationBuilder.DropColumn(
                name: "AlertRecipientCount",
                table: "hse_violations");

            migrationBuilder.DropColumn(
                name: "AlertSentAt",
                table: "hse_violations");

            migrationBuilder.DropColumn(
                name: "IncidentCause",
                table: "hse_violations");

            migrationBuilder.DropColumn(
                name: "IncidentKinds",
                table: "hse_violations");

            migrationBuilder.DropColumn(
                name: "RecordType",
                table: "hse_violations");

            migrationBuilder.DropColumn(
                name: "SeriouslyInjuredCount",
                table: "hse_violations");

            migrationBuilder.AlterColumn<string>(
                name: "Kind",
                table: "hse_violation_evidence",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(30)",
                oldMaxLength: 30);
        }
    }
}
