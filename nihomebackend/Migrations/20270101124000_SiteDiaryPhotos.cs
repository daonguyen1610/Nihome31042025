using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using NihomeBackend.Data;

#nullable disable

namespace nihomebackend.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20270101124000_SiteDiaryPhotos")]
public partial class SiteDiaryPhotos : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "site_diary_photos",
            columns: table => new
            {
                Id = table.Column<int>(type: "int", nullable: false).Annotation("SqlServer:Identity", "1, 1"),
                SiteDiaryId = table.Column<int>(type: "int", nullable: false),
                ProjectDocumentId = table.Column<long>(type: "bigint", nullable: false),
                ConstructionTaskId = table.Column<int>(type: "int", nullable: true),
                Caption = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                RetryKey = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_site_diary_photos", x => x.Id);
                table.ForeignKey("FK_site_diary_photos_site_diaries_SiteDiaryId", x => x.SiteDiaryId,
                    "site_diaries", "Id", onDelete: ReferentialAction.Restrict);
                table.ForeignKey("FK_site_diary_photos_project_documents_ProjectDocumentId", x => x.ProjectDocumentId,
                    "project_documents", "Id", onDelete: ReferentialAction.Restrict);
                table.ForeignKey("FK_site_diary_photos_construction_tasks_ConstructionTaskId", x => x.ConstructionTaskId,
                    "construction_tasks", "Id", onDelete: ReferentialAction.SetNull);
            });
        migrationBuilder.CreateIndex("IX_site_diary_photos_ProjectDocumentId", "site_diary_photos", "ProjectDocumentId", unique: true);
        migrationBuilder.CreateIndex("IX_site_diary_photos_ConstructionTaskId", "site_diary_photos", "ConstructionTaskId");
        migrationBuilder.CreateIndex("IX_site_diary_photos_SiteDiaryId_RetryKey", "site_diary_photos",
            new[] { "SiteDiaryId", "RetryKey" }, unique: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            IF EXISTS (SELECT 1 FROM site_diary_photos)
                THROW 51000, 'Site diary photo links must be preserved before downgrading.', 1;
            """);
        migrationBuilder.DropTable("site_diary_photos");
    }
}
