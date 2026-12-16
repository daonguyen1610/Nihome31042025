using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace nihomebackend.Migrations
{
    /// <inheritdoc />
    public partial class ProjectCloseGate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "WarrantyReminderDays",
                table: "site_settings",
                type: "int",
                nullable: false,
                defaultValue: 30);

            migrationBuilder.AddColumn<string>(
                name: "LessonsLearned",
                table: "project_closure_gates",
                type: "nvarchar(4000)",
                maxLength: 4000,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "WarrantyReminderSentAt",
                table: "project_closure_gates",
                type: "datetime2",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "WarrantyReminderDays",
                table: "site_settings");

            migrationBuilder.DropColumn(
                name: "LessonsLearned",
                table: "project_closure_gates");

            migrationBuilder.DropColumn(
                name: "WarrantyReminderSentAt",
                table: "project_closure_gates");
        }
    }
}
