using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace nihomebackend.Migrations
{
    /// <inheritdoc />
    public partial class AddPermitDesignTask : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "AwaitingAssignment",
                table: "department_work_tasks",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "SourcePermitId",
                table: "department_work_tasks",
                type: "int",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_department_work_tasks_SourcePermitId",
                table: "department_work_tasks",
                column: "SourcePermitId");

            migrationBuilder.AddForeignKey(
                name: "FK_department_work_tasks_permit_checklist_items_SourcePermitId",
                table: "department_work_tasks",
                column: "SourcePermitId",
                principalTable: "permit_checklist_items",
                principalColumn: "Id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_department_work_tasks_permit_checklist_items_SourcePermitId",
                table: "department_work_tasks");

            migrationBuilder.DropIndex(
                name: "IX_department_work_tasks_SourcePermitId",
                table: "department_work_tasks");

            migrationBuilder.DropColumn(
                name: "AwaitingAssignment",
                table: "department_work_tasks");

            migrationBuilder.DropColumn(
                name: "SourcePermitId",
                table: "department_work_tasks");
        }
    }
}
