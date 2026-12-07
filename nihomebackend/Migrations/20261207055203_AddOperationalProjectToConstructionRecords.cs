using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace nihomebackend.Migrations
{
    /// <inheritdoc />
    public partial class AddOperationalProjectToConstructionRecords : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Read-only preflight, before any write. Only dossiers that own construction records
            // can block: the app runs migrations at startup, so a wider check would stop it for
            // dossiers this change does not touch.
            migrationBuilder.Sql(@"
                IF EXISTS (
                    SELECT 1 FROM design_projects dp
                    JOIN contracts c ON c.Id = dp.ContractId
                    WHERE dp.OperationalProjectId IS NOT NULL
                      AND c.OperationalProjectId IS NOT NULL
                      AND dp.OperationalProjectId <> c.OperationalProjectId
                      AND dp.Id IN (
                    SELECT DesignProjectId FROM construction_tasks
                    UNION
                    SELECT DesignProjectId FROM site_diaries
                    UNION
                    SELECT DesignProjectId FROM punch_items
                    UNION
                    SELECT DesignProjectId FROM acceptance_records
                    UNION
                    SELECT DesignProjectId FROM as_built_documents
                    UNION
                    SELECT DesignProjectId FROM handover_records
                      )
                )
                BEGIN
                    DECLARE @conflicts nvarchar(max) = (
                        SELECT STRING_AGG(CAST(dp.ProjectCode AS nvarchar(max)), N', ')
                        FROM design_projects dp
                        JOIN contracts c ON c.Id = dp.ContractId
                        WHERE dp.OperationalProjectId IS NOT NULL
                          AND c.OperationalProjectId IS NOT NULL
                          AND dp.OperationalProjectId <> c.OperationalProjectId
                          AND dp.Id IN (
                    SELECT DesignProjectId FROM construction_tasks
                    UNION
                    SELECT DesignProjectId FROM site_diaries
                    UNION
                    SELECT DesignProjectId FROM punch_items
                    UNION
                    SELECT DesignProjectId FROM acceptance_records
                    UNION
                    SELECT DesignProjectId FROM as_built_documents
                    UNION
                    SELECT DesignProjectId FROM handover_records
                          ));
                    DECLARE @conflictMessage nvarchar(2048) = N'Construction records migration blocked: design dossiers whose Project differs from their contract''s Project: '
                        + LEFT(@conflicts, 1800) + N'. Fix each dossier by hand, then run the migration again.';
                    THROW 51032, @conflictMessage, 1;
                END");

            migrationBuilder.Sql(@"
                IF EXISTS (
                    SELECT 1 FROM design_projects dp
                    LEFT JOIN contracts c ON c.Id = dp.ContractId
                    WHERE dp.OperationalProjectId IS NULL
                      AND c.OperationalProjectId IS NULL
                      AND dp.Id IN (
                    SELECT DesignProjectId FROM construction_tasks
                    UNION
                    SELECT DesignProjectId FROM site_diaries
                    UNION
                    SELECT DesignProjectId FROM punch_items
                    UNION
                    SELECT DesignProjectId FROM acceptance_records
                    UNION
                    SELECT DesignProjectId FROM as_built_documents
                    UNION
                    SELECT DesignProjectId FROM handover_records
                      )
                )
                BEGIN
                    DECLARE @orphans nvarchar(max) = (
                        SELECT STRING_AGG(CAST(dp.ProjectCode AS nvarchar(max)), N', ')
                        FROM design_projects dp
                        LEFT JOIN contracts c ON c.Id = dp.ContractId
                        WHERE dp.OperationalProjectId IS NULL
                          AND c.OperationalProjectId IS NULL
                          AND dp.Id IN (
                    SELECT DesignProjectId FROM construction_tasks
                    UNION
                    SELECT DesignProjectId FROM site_diaries
                    UNION
                    SELECT DesignProjectId FROM punch_items
                    UNION
                    SELECT DesignProjectId FROM acceptance_records
                    UNION
                    SELECT DesignProjectId FROM as_built_documents
                    UNION
                    SELECT DesignProjectId FROM handover_records
                          ));
                    DECLARE @orphanMessage nvarchar(2048) = N'Construction records migration blocked: design dossiers with construction records but no Project and no contract Project: '
                        + LEFT(@orphans, 1800) + N'. Attach each dossier to a Project by hand, then run the migration again.';
                    THROW 51033, @orphanMessage, 1;
                END");

            // Attach the remaining dossiers through their contract. Safe to run again.
            migrationBuilder.Sql(@"
                PRINT N'Dossiers attached to a Project through their contract:';
                SELECT dp.ProjectCode, c.OperationalProjectId AS AttachedProjectId
                INTO #q16_attached
                FROM design_projects dp
                JOIN contracts c ON c.Id = dp.ContractId
                WHERE dp.OperationalProjectId IS NULL
                  AND c.OperationalProjectId IS NOT NULL
                  AND dp.Id IN (
                SELECT DesignProjectId FROM construction_tasks
                    UNION
                    SELECT DesignProjectId FROM site_diaries
                    UNION
                    SELECT DesignProjectId FROM punch_items
                    UNION
                    SELECT DesignProjectId FROM acceptance_records
                    UNION
                    SELECT DesignProjectId FROM as_built_documents
                    UNION
                    SELECT DesignProjectId FROM handover_records
                  );
                DECLARE @attached nvarchar(max) = (SELECT STRING_AGG(CAST(ProjectCode AS nvarchar(max)) + N'->' + CAST(AttachedProjectId AS nvarchar(20)), N', ') FROM #q16_attached);
                PRINT ISNULL(@attached, N'(none)');
                DROP TABLE #q16_attached;
                UPDATE dp SET dp.OperationalProjectId = c.OperationalProjectId
                FROM design_projects dp
                JOIN contracts c ON c.Id = dp.ContractId
                WHERE dp.OperationalProjectId IS NULL
                  AND c.OperationalProjectId IS NOT NULL
                  AND dp.Id IN (
                SELECT DesignProjectId FROM construction_tasks
                    UNION
                    SELECT DesignProjectId FROM site_diaries
                    UNION
                    SELECT DesignProjectId FROM punch_items
                    UNION
                    SELECT DesignProjectId FROM acceptance_records
                    UNION
                    SELECT DesignProjectId FROM as_built_documents
                    UNION
                    SELECT DesignProjectId FROM handover_records
                  );");

            migrationBuilder.AddColumn<int>(
                name: "OperationalProjectId",
                table: "construction_tasks",
                type: "int",
                nullable: true);

            migrationBuilder.Sql(@"
                UPDATE r SET r.OperationalProjectId = dp.OperationalProjectId
                FROM construction_tasks r
                JOIN design_projects dp ON dp.Id = r.DesignProjectId;");

            migrationBuilder.AddColumn<int>(
                name: "OperationalProjectId",
                table: "site_diaries",
                type: "int",
                nullable: true);

            migrationBuilder.Sql(@"
                UPDATE r SET r.OperationalProjectId = dp.OperationalProjectId
                FROM site_diaries r
                JOIN design_projects dp ON dp.Id = r.DesignProjectId;");

            migrationBuilder.AddColumn<int>(
                name: "OperationalProjectId",
                table: "punch_items",
                type: "int",
                nullable: true);

            migrationBuilder.Sql(@"
                UPDATE r SET r.OperationalProjectId = dp.OperationalProjectId
                FROM punch_items r
                JOIN design_projects dp ON dp.Id = r.DesignProjectId;");

            migrationBuilder.AddColumn<int>(
                name: "OperationalProjectId",
                table: "acceptance_records",
                type: "int",
                nullable: true);

            migrationBuilder.Sql(@"
                UPDATE r SET r.OperationalProjectId = dp.OperationalProjectId
                FROM acceptance_records r
                JOIN design_projects dp ON dp.Id = r.DesignProjectId;");

            migrationBuilder.AddColumn<int>(
                name: "OperationalProjectId",
                table: "as_built_documents",
                type: "int",
                nullable: true);

            migrationBuilder.Sql(@"
                UPDATE r SET r.OperationalProjectId = dp.OperationalProjectId
                FROM as_built_documents r
                JOIN design_projects dp ON dp.Id = r.DesignProjectId;");

            migrationBuilder.AddColumn<int>(
                name: "OperationalProjectId",
                table: "handover_records",
                type: "int",
                nullable: true);

            migrationBuilder.Sql(@"
                UPDATE r SET r.OperationalProjectId = dp.OperationalProjectId
                FROM handover_records r
                JOIN design_projects dp ON dp.Id = r.DesignProjectId;");

            // Integrity check before the columns become NOT NULL.
            migrationBuilder.Sql(@"
                IF EXISTS (
                    SELECT 1 FROM construction_tasks r JOIN design_projects dp ON dp.Id = r.DesignProjectId WHERE r.OperationalProjectId IS NULL OR r.OperationalProjectId <> dp.OperationalProjectId
                    UNION ALL
                    SELECT 1 FROM site_diaries r JOIN design_projects dp ON dp.Id = r.DesignProjectId WHERE r.OperationalProjectId IS NULL OR r.OperationalProjectId <> dp.OperationalProjectId
                    UNION ALL
                    SELECT 1 FROM punch_items r JOIN design_projects dp ON dp.Id = r.DesignProjectId WHERE r.OperationalProjectId IS NULL OR r.OperationalProjectId <> dp.OperationalProjectId
                    UNION ALL
                    SELECT 1 FROM acceptance_records r JOIN design_projects dp ON dp.Id = r.DesignProjectId WHERE r.OperationalProjectId IS NULL OR r.OperationalProjectId <> dp.OperationalProjectId
                    UNION ALL
                    SELECT 1 FROM as_built_documents r JOIN design_projects dp ON dp.Id = r.DesignProjectId WHERE r.OperationalProjectId IS NULL OR r.OperationalProjectId <> dp.OperationalProjectId
                    UNION ALL
                    SELECT 1 FROM handover_records r JOIN design_projects dp ON dp.Id = r.DesignProjectId WHERE r.OperationalProjectId IS NULL OR r.OperationalProjectId <> dp.OperationalProjectId
                )
                    THROW 51034, 'Construction records migration: post-migration integrity validation failed.', 1;");

            // Groups that already share a key within one Project: reported, not blocking (spec 001, FR-028).
            migrationBuilder.Sql(@"
                DECLARE @dup_construction_tasks int = (SELECT COUNT(*) FROM (SELECT 1 AS n FROM construction_tasks GROUP BY OperationalProjectId, TaskCode HAVING COUNT(*) > 1) q);
                PRINT N'construction_tasks: ' + CAST(@dup_construction_tasks AS nvarchar(20)) + N' groups already share a key within one Project.';
                DECLARE @dup_site_diaries int = (SELECT COUNT(*) FROM (SELECT 1 AS n FROM site_diaries GROUP BY OperationalProjectId, DiaryDate HAVING COUNT(*) > 1) q);
                PRINT N'site_diaries: ' + CAST(@dup_site_diaries AS nvarchar(20)) + N' groups already share a key within one Project.';
                DECLARE @dup_punch_items int = (SELECT COUNT(*) FROM (SELECT 1 AS n FROM punch_items GROUP BY OperationalProjectId, PunchCode HAVING COUNT(*) > 1) q);
                PRINT N'punch_items: ' + CAST(@dup_punch_items AS nvarchar(20)) + N' groups already share a key within one Project.';
                DECLARE @dup_acceptance_records int = (SELECT COUNT(*) FROM (SELECT 1 AS n FROM acceptance_records GROUP BY OperationalProjectId, AcceptanceCode HAVING COUNT(*) > 1) q);
                PRINT N'acceptance_records: ' + CAST(@dup_acceptance_records AS nvarchar(20)) + N' groups already share a key within one Project.';
                DECLARE @dup_as_built_documents int = (SELECT COUNT(*) FROM (SELECT 1 AS n FROM as_built_documents GROUP BY OperationalProjectId, DocumentCode HAVING COUNT(*) > 1) q);
                PRINT N'as_built_documents: ' + CAST(@dup_as_built_documents AS nvarchar(20)) + N' groups already share a key within one Project.';
                DECLARE @dup_handover_records int = (SELECT COUNT(*) FROM (SELECT 1 AS n FROM handover_records GROUP BY OperationalProjectId HAVING COUNT(*) > 1) q);
                PRINT N'handover_records: ' + CAST(@dup_handover_records AS nvarchar(20)) + N' groups already share a key within one Project.';");

            migrationBuilder.AlterColumn<int>(
                name: "OperationalProjectId",
                table: "construction_tasks",
                type: "int",
                nullable: false,
                oldClrType: typeof(int),
                oldType: "int",
                oldNullable: true);

            migrationBuilder.AlterColumn<int>(
                name: "OperationalProjectId",
                table: "site_diaries",
                type: "int",
                nullable: false,
                oldClrType: typeof(int),
                oldType: "int",
                oldNullable: true);

            migrationBuilder.AlterColumn<int>(
                name: "OperationalProjectId",
                table: "punch_items",
                type: "int",
                nullable: false,
                oldClrType: typeof(int),
                oldType: "int",
                oldNullable: true);

            migrationBuilder.AlterColumn<int>(
                name: "OperationalProjectId",
                table: "acceptance_records",
                type: "int",
                nullable: false,
                oldClrType: typeof(int),
                oldType: "int",
                oldNullable: true);

            migrationBuilder.AlterColumn<int>(
                name: "OperationalProjectId",
                table: "as_built_documents",
                type: "int",
                nullable: false,
                oldClrType: typeof(int),
                oldType: "int",
                oldNullable: true);

            migrationBuilder.AlterColumn<int>(
                name: "OperationalProjectId",
                table: "handover_records",
                type: "int",
                nullable: false,
                oldClrType: typeof(int),
                oldType: "int",
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_site_diaries_OperationalProjectId",
                table: "site_diaries",
                column: "OperationalProjectId");

            migrationBuilder.CreateIndex(
                name: "IX_punch_items_OperationalProjectId",
                table: "punch_items",
                column: "OperationalProjectId");

            migrationBuilder.CreateIndex(
                name: "IX_handover_records_OperationalProjectId",
                table: "handover_records",
                column: "OperationalProjectId");

            migrationBuilder.CreateIndex(
                name: "IX_construction_tasks_OperationalProjectId",
                table: "construction_tasks",
                column: "OperationalProjectId");

            migrationBuilder.CreateIndex(
                name: "IX_as_built_documents_OperationalProjectId",
                table: "as_built_documents",
                column: "OperationalProjectId");

            migrationBuilder.CreateIndex(
                name: "IX_acceptance_records_OperationalProjectId",
                table: "acceptance_records",
                column: "OperationalProjectId");

            migrationBuilder.AddForeignKey(
                name: "FK_acceptance_records_operational_projects_OperationalProjectId",
                table: "acceptance_records",
                column: "OperationalProjectId",
                principalTable: "operational_projects",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_as_built_documents_operational_projects_OperationalProjectId",
                table: "as_built_documents",
                column: "OperationalProjectId",
                principalTable: "operational_projects",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_construction_tasks_operational_projects_OperationalProjectId",
                table: "construction_tasks",
                column: "OperationalProjectId",
                principalTable: "operational_projects",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_handover_records_operational_projects_OperationalProjectId",
                table: "handover_records",
                column: "OperationalProjectId",
                principalTable: "operational_projects",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_punch_items_operational_projects_OperationalProjectId",
                table: "punch_items",
                column: "OperationalProjectId",
                principalTable: "operational_projects",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_site_diaries_operational_projects_OperationalProjectId",
                table: "site_diaries",
                column: "OperationalProjectId",
                principalTable: "operational_projects",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_acceptance_records_operational_projects_OperationalProjectId",
                table: "acceptance_records");

            migrationBuilder.DropForeignKey(
                name: "FK_as_built_documents_operational_projects_OperationalProjectId",
                table: "as_built_documents");

            migrationBuilder.DropForeignKey(
                name: "FK_construction_tasks_operational_projects_OperationalProjectId",
                table: "construction_tasks");

            migrationBuilder.DropForeignKey(
                name: "FK_handover_records_operational_projects_OperationalProjectId",
                table: "handover_records");

            migrationBuilder.DropForeignKey(
                name: "FK_punch_items_operational_projects_OperationalProjectId",
                table: "punch_items");

            migrationBuilder.DropForeignKey(
                name: "FK_site_diaries_operational_projects_OperationalProjectId",
                table: "site_diaries");

            migrationBuilder.DropIndex(
                name: "IX_site_diaries_OperationalProjectId",
                table: "site_diaries");

            migrationBuilder.DropIndex(
                name: "IX_punch_items_OperationalProjectId",
                table: "punch_items");

            migrationBuilder.DropIndex(
                name: "IX_handover_records_OperationalProjectId",
                table: "handover_records");

            migrationBuilder.DropIndex(
                name: "IX_construction_tasks_OperationalProjectId",
                table: "construction_tasks");

            migrationBuilder.DropIndex(
                name: "IX_as_built_documents_OperationalProjectId",
                table: "as_built_documents");

            migrationBuilder.DropIndex(
                name: "IX_acceptance_records_OperationalProjectId",
                table: "acceptance_records");

            migrationBuilder.DropColumn(
                name: "OperationalProjectId",
                table: "site_diaries");

            migrationBuilder.DropColumn(
                name: "OperationalProjectId",
                table: "punch_items");

            migrationBuilder.DropColumn(
                name: "OperationalProjectId",
                table: "handover_records");

            migrationBuilder.DropColumn(
                name: "OperationalProjectId",
                table: "construction_tasks");

            migrationBuilder.DropColumn(
                name: "OperationalProjectId",
                table: "as_built_documents");

            migrationBuilder.DropColumn(
                name: "OperationalProjectId",
                table: "acceptance_records");
        }
    }
}
