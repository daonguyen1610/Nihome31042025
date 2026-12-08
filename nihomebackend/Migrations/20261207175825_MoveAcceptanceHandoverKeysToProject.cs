using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace nihomebackend.Migrations
{
    /// <inheritdoc />
    public partial class MoveAcceptanceHandoverKeysToProject : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Read-only preflight, before any write: two dossiers of one Project may hold the same acceptance or
            // as-built code, or one handover each. List them and stop; codes are never renamed or merged here.
            migrationBuilder.Sql(@"
                DECLARE @duplicates nvarchar(max) = (SELECT STRING_AGG(CAST(Pair AS nvarchar(max)), N', ') FROM (
                    SELECT N'acceptance ' + CAST(OperationalProjectId AS nvarchar(20)) + N'/' + AcceptanceCode AS Pair
                    FROM acceptance_records GROUP BY OperationalProjectId, AcceptanceCode HAVING COUNT(*) > 1
                    UNION ALL
                    SELECT N'asbuilt ' + CAST(OperationalProjectId AS nvarchar(20)) + N'/' + DocumentCode
                    FROM as_built_documents GROUP BY OperationalProjectId, DocumentCode HAVING COUNT(*) > 1
                    UNION ALL
                    SELECT N'handover ' + CAST(OperationalProjectId AS nvarchar(20))
                    FROM handover_records GROUP BY OperationalProjectId HAVING COUNT(*) > 1
                ) AS duplicate_pairs);
                IF @duplicates IS NOT NULL
                BEGIN
                    DECLARE @duplicateMessage nvarchar(2048) = N'Acceptance and handover keys migration blocked: used twice in one Project (kind ProjectId/code): '
                        + LEFT(@duplicates, 1800) + N'. Rename one record of each pair, or delete one handover or move it to another Project, by hand, then run the migration again.';
                    THROW 51037, @duplicateMessage, 1;
                END");

            migrationBuilder.DropForeignKey(
                name: "FK_as_built_documents_design_projects_DesignProjectId",
                table: "as_built_documents");

            migrationBuilder.DropIndex(
                name: "IX_handover_records_DesignProjectId",
                table: "handover_records");

            migrationBuilder.DropIndex(
                name: "IX_handover_records_OperationalProjectId",
                table: "handover_records");

            migrationBuilder.DropIndex(
                name: "IX_as_built_documents_DesignProjectId_DocumentCode",
                table: "as_built_documents");

            migrationBuilder.DropIndex(
                name: "IX_acceptance_records_DesignProjectId_AcceptanceCode",
                table: "acceptance_records");

            migrationBuilder.AlterColumn<int>(
                name: "DesignProjectId",
                table: "handover_records",
                type: "int",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "int");

            migrationBuilder.AlterColumn<int>(
                name: "DesignProjectId",
                table: "as_built_documents",
                type: "int",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "int");

            migrationBuilder.AlterColumn<int>(
                name: "DesignProjectId",
                table: "acceptance_records",
                type: "int",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "int");

            migrationBuilder.CreateIndex(
                name: "IX_handover_records_DesignProjectId",
                table: "handover_records",
                column: "DesignProjectId");

            migrationBuilder.CreateIndex(
                name: "IX_handover_records_OperationalProjectId",
                table: "handover_records",
                column: "OperationalProjectId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_as_built_documents_OperationalProjectId_DocumentCode",
                table: "as_built_documents",
                columns: new[] { "OperationalProjectId", "DocumentCode" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_acceptance_records_OperationalProjectId_AcceptanceCode",
                table: "acceptance_records",
                columns: new[] { "OperationalProjectId", "AcceptanceCode" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_as_built_documents_design_projects_DesignProjectId",
                table: "as_built_documents",
                column: "DesignProjectId",
                principalTable: "design_projects",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Going back makes the source dossier required again; a record without one would be lost.
            migrationBuilder.Sql(@"
                IF EXISTS (SELECT 1 FROM acceptance_records WHERE DesignProjectId IS NULL)
                    OR EXISTS (SELECT 1 FROM as_built_documents WHERE DesignProjectId IS NULL)
                    OR EXISTS (SELECT 1 FROM handover_records WHERE DesignProjectId IS NULL)
                    THROW 51038, N'Acceptance and handover keys rollback blocked: some acceptance, as-built or handover records have no source design dossier. Attach a dossier to each, or keep this migration.', 1;");

            migrationBuilder.DropForeignKey(
                name: "FK_as_built_documents_design_projects_DesignProjectId",
                table: "as_built_documents");

            migrationBuilder.DropIndex(
                name: "IX_handover_records_DesignProjectId",
                table: "handover_records");

            migrationBuilder.DropIndex(
                name: "IX_handover_records_OperationalProjectId",
                table: "handover_records");

            migrationBuilder.DropIndex(
                name: "IX_as_built_documents_OperationalProjectId_DocumentCode",
                table: "as_built_documents");

            migrationBuilder.DropIndex(
                name: "IX_acceptance_records_OperationalProjectId_AcceptanceCode",
                table: "acceptance_records");

            migrationBuilder.AlterColumn<int>(
                name: "DesignProjectId",
                table: "handover_records",
                type: "int",
                nullable: false,
                defaultValue: 0,
                oldClrType: typeof(int),
                oldType: "int",
                oldNullable: true);

            migrationBuilder.AlterColumn<int>(
                name: "DesignProjectId",
                table: "as_built_documents",
                type: "int",
                nullable: false,
                defaultValue: 0,
                oldClrType: typeof(int),
                oldType: "int",
                oldNullable: true);

            migrationBuilder.AlterColumn<int>(
                name: "DesignProjectId",
                table: "acceptance_records",
                type: "int",
                nullable: false,
                defaultValue: 0,
                oldClrType: typeof(int),
                oldType: "int",
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_handover_records_DesignProjectId",
                table: "handover_records",
                column: "DesignProjectId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_handover_records_OperationalProjectId",
                table: "handover_records",
                column: "OperationalProjectId");

            migrationBuilder.CreateIndex(
                name: "IX_as_built_documents_DesignProjectId_DocumentCode",
                table: "as_built_documents",
                columns: new[] { "DesignProjectId", "DocumentCode" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_acceptance_records_DesignProjectId_AcceptanceCode",
                table: "acceptance_records",
                columns: new[] { "DesignProjectId", "AcceptanceCode" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_as_built_documents_design_projects_DesignProjectId",
                table: "as_built_documents",
                column: "DesignProjectId",
                principalTable: "design_projects",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }
    }
}
