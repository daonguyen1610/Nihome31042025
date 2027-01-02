using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using NihomeBackend.Data;

#nullable disable

namespace nihomebackend.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20270101125100_MaterialSamplePreparation")]
public partial class MaterialSamplePreparation : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>("SampleBuyerUserId", "material_samples", type: "int", nullable: true);
        migrationBuilder.AddColumn<DateTime>("SampleNeededOn", "material_samples", type: "date", nullable: true);
        migrationBuilder.CreateIndex("IX_material_samples_SampleBuyerUserId", "material_samples", "SampleBuyerUserId");
        migrationBuilder.AddForeignKey("FK_material_samples_users_SampleBuyerUserId", "material_samples",
            "SampleBuyerUserId", "users", principalColumn: "Id", onDelete: ReferentialAction.Restrict);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            IF EXISTS (SELECT 1 FROM material_samples WHERE SampleBuyerUserId IS NOT NULL OR SampleNeededOn IS NOT NULL)
                THROW 51000, 'Material sample preparation data must be preserved before downgrading.', 1;
            """);
        migrationBuilder.DropForeignKey("FK_material_samples_users_SampleBuyerUserId", "material_samples");
        migrationBuilder.DropIndex("IX_material_samples_SampleBuyerUserId", "material_samples");
        migrationBuilder.DropColumn("SampleBuyerUserId", "material_samples");
        migrationBuilder.DropColumn("SampleNeededOn", "material_samples");
    }
}
