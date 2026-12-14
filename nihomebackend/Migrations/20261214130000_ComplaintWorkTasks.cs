using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using NihomeBackend.Data;

#nullable disable

namespace nihomebackend.Migrations
{
    /// <summary>Links a work task to the complaint ticket whose fix plan or improvement it carries.</summary>
    [DbContext(typeof(AppDbContext))]
    [Migration("20261214130000_ComplaintWorkTasks")]
    public partial class ComplaintWorkTasks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "SourceComplaintId",
                table: "department_work_tasks",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SourceComplaintStep",
                table: "department_work_tasks",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_department_work_tasks_SourceComplaintId_SourceComplaintStep",
                table: "department_work_tasks",
                columns: new[] { "SourceComplaintId", "SourceComplaintStep" });

            migrationBuilder.AddForeignKey(
                name: "FK_department_work_tasks_project_complaints_SourceComplaintId",
                table: "department_work_tasks",
                column: "SourceComplaintId",
                principalTable: "project_complaints",
                principalColumn: "Id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_department_work_tasks_project_complaints_SourceComplaintId",
                table: "department_work_tasks");

            migrationBuilder.DropIndex(
                name: "IX_department_work_tasks_SourceComplaintId_SourceComplaintStep",
                table: "department_work_tasks");

            migrationBuilder.DropColumn(
                name: "SourceComplaintStep",
                table: "department_work_tasks");

            migrationBuilder.DropColumn(
                name: "SourceComplaintId",
                table: "department_work_tasks");
        }
    }
}
