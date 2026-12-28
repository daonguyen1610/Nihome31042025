using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace nihomebackend.Migrations;

public partial class AddComplaintLateEntry : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(name: "LateEntryDays", table: "project_complaints", type: "int", nullable: true);
        // The marker survives Down, so a repeated Up never resets an ADMIN's saved zero.
        migrationBuilder.Sql("""
            IF COL_LENGTH('site_settings', 'ComplaintDaysBackfilledAt') IS NULL
                ALTER TABLE site_settings ADD ComplaintDaysBackfilledAt datetime2 NULL;
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.DropColumn(name: "LateEntryDays", table: "project_complaints");
}
