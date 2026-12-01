using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace nihomebackend.Migrations
{
    /// <inheritdoc />
    public partial class RbacDepartmentScopedGrants : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_role_permissions_RoleId_PermissionId",
                table: "role_permissions");

            migrationBuilder.AddColumn<bool>(
                name: "GrantsByDepartment",
                table: "roles",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "RoleGroupId",
                table: "role_permissions",
                type: "int",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_role_permissions_RoleGroupId",
                table: "role_permissions",
                column: "RoleGroupId");

            migrationBuilder.CreateIndex(
                name: "IX_role_permissions_RoleId_PermissionId_RoleGroupId",
                table: "role_permissions",
                columns: new[] { "RoleId", "PermissionId", "RoleGroupId" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_role_permissions_role_groups_RoleGroupId",
                table: "role_permissions",
                column: "RoleGroupId",
                principalTable: "role_groups",
                principalColumn: "Id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_role_permissions_role_groups_RoleGroupId",
                table: "role_permissions");

            migrationBuilder.DropIndex(
                name: "IX_role_permissions_RoleGroupId",
                table: "role_permissions");

            migrationBuilder.DropIndex(
                name: "IX_role_permissions_RoleId_PermissionId_RoleGroupId",
                table: "role_permissions");

            migrationBuilder.DropColumn(
                name: "GrantsByDepartment",
                table: "roles");

            migrationBuilder.DropColumn(
                name: "RoleGroupId",
                table: "role_permissions");

            migrationBuilder.CreateIndex(
                name: "IX_role_permissions_RoleId_PermissionId",
                table: "role_permissions",
                columns: new[] { "RoleId", "PermissionId" },
                unique: true);
        }
    }
}
