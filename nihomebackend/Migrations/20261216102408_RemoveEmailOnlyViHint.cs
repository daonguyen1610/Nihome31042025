using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace nihomebackend.Migrations
{
    /// <inheritdoc />
    public partial class RemoveEmailOnlyViHint : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // The translation seeder never deletes, so the stale hint rows go here.
            migrationBuilder.Sql("DELETE FROM translations WHERE [Key] = N'approvalQueue.onlyVi';");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
