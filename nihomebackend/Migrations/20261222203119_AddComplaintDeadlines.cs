using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace nihomebackend.Migrations
{
    /// <inheritdoc />
    public partial class AddComplaintDeadlines : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "ComplaintHandlingDays",
                table: "site_settings",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "WarrantyHandlingDays",
                table: "site_settings",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateOnly>(
                name: "DueOn",
                table: "project_complaints",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "OverdueReminderSentAt",
                table: "project_complaints",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "DueOn",
                table: "project_complaint_events",
                type: "date",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ComplaintHandlingDays",
                table: "site_settings");

            migrationBuilder.DropColumn(
                name: "WarrantyHandlingDays",
                table: "site_settings");

            migrationBuilder.DropColumn(
                name: "DueOn",
                table: "project_complaints");

            migrationBuilder.DropColumn(
                name: "OverdueReminderSentAt",
                table: "project_complaints");

            migrationBuilder.DropColumn(
                name: "DueOn",
                table: "project_complaint_events");
        }
    }
}
