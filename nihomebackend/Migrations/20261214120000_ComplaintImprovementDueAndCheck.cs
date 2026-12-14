using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using NihomeBackend.Data;

#nullable disable

namespace nihomebackend.Migrations;

// QT-12: an improvement task also carries a due date and the check that the fix worked.
[DbContext(typeof(AppDbContext))]
[Migration("20261214120000_ComplaintImprovementDueAndCheck")]
public partial class ComplaintImprovementDueAndCheck : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateOnly>(
            name: "DueOn", table: "project_complaint_improvements", type: "date", nullable: true);
        migrationBuilder.AddColumn<string>(
            name: "EffectivenessNote", table: "project_complaint_improvements",
            type: "nvarchar(2000)", maxLength: 2000, nullable: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(name: "DueOn", table: "project_complaint_improvements");
        migrationBuilder.DropColumn(name: "EffectivenessNote", table: "project_complaint_improvements");
    }
}
