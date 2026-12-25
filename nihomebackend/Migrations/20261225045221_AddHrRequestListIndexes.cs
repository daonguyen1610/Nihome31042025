using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NihomeBackend.Migrations
{
    /// <inheritdoc />
    public partial class AddHrRequestListIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_hr_requests_SubmittedAt_Id",
                table: "hr_requests",
                columns: new[] { "SubmittedAt", "Id" },
                descending: new bool[0]);

            migrationBuilder.CreateIndex(
                name: "IX_hr_requests_Type_LeaveFrom_LeaveTo",
                table: "hr_requests",
                columns: new[] { "Type", "LeaveFrom", "LeaveTo" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_hr_requests_SubmittedAt_Id",
                table: "hr_requests");

            migrationBuilder.DropIndex(
                name: "IX_hr_requests_Type_LeaveFrom_LeaveTo",
                table: "hr_requests");
        }
    }
}
