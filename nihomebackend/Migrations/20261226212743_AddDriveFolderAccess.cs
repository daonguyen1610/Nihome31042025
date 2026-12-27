using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NihomeBackend.Migrations
{
    /// <inheritdoc />
    public partial class AddDriveFolderAccess : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "SyncFolderAccess",
                table: "google_drive_credentials",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "project_drive_access_grants",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    OperationalProjectId = table.Column<int>(type: "int", nullable: false),
                    ProjectCode = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    ProjectName = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    UserId = table.Column<int>(type: "int", nullable: false),
                    UserName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Category = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    DriveFolderId = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Email = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    PermissionId = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Error = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    Attempts = table.Column<int>(type: "int", nullable: false),
                    NextAttemptAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_project_drive_access_grants", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_project_drive_access_grants_DriveFolderId_UserId_Email",
                table: "project_drive_access_grants",
                columns: new[] { "DriveFolderId", "UserId", "Email" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_project_drive_access_grants_NextAttemptAt",
                table: "project_drive_access_grants",
                column: "NextAttemptAt");

            migrationBuilder.CreateIndex(
                name: "IX_project_drive_access_grants_OperationalProjectId",
                table: "project_drive_access_grants",
                column: "OperationalProjectId");

            migrationBuilder.CreateIndex(
                name: "IX_project_drive_access_grants_UserId",
                table: "project_drive_access_grants",
                column: "UserId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "project_drive_access_grants");

            migrationBuilder.DropColumn(
                name: "SyncFolderAccess",
                table: "google_drive_credentials");
        }
    }
}
