using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using NihomeBackend.Data;

#nullable disable

namespace nihomebackend.Migrations
{
    /// <summary>
    /// The roles page no longer has a "Phòng của Trưởng bộ phận" selector: each department's
    /// department-head set is listed on its own. TranslationSeeder only adds keys, so the two
    /// selector labels are removed here. Down does nothing: the seeder never re-adds them and no
    /// screen reads them.
    /// </summary>
    [DbContext(typeof(AppDbContext))]
    [Migration("20261204090000_RemoveDeptHeadDepartmentSelectorText")]
    public partial class RemoveDeptHeadDepartmentSelectorText : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DELETE FROM translations
                WHERE [Key] IN (N'adminRbac.deptHeadDepartment', N'adminRbac.deptHeadDepartmentHelp');
                """);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
        }
    }
}
