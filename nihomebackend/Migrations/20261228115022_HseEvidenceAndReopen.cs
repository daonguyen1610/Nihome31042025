using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace nihomebackend.Migrations
{
    /// <inheritdoc />
    public partial class HseEvidenceAndReopen : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "RemediationRound",
                table: "hse_violations",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "hse_violation_evidence",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    HseViolationId = table.Column<int>(type: "int", nullable: false),
                    ProjectDocumentId = table.Column<long>(type: "bigint", nullable: false),
                    Sha256 = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    Kind = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Round = table.Column<int>(type: "int", nullable: false),
                    CreatedByUserId = table.Column<int>(type: "int", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_hse_violation_evidence", x => x.Id);
                    table.ForeignKey(
                        name: "FK_hse_violation_evidence_hse_violations_HseViolationId",
                        column: x => x.HseViolationId,
                        principalTable: "hse_violations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_hse_violation_evidence_project_documents_ProjectDocumentId",
                        column: x => x.ProjectDocumentId,
                        principalTable: "project_documents",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_hse_violation_evidence_users_CreatedByUserId",
                        column: x => x.CreatedByUserId,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_hse_violation_evidence_CreatedByUserId",
                table: "hse_violation_evidence",
                column: "CreatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_hse_violation_evidence_HseViolationId_Kind_Round_Sha256",
                table: "hse_violation_evidence",
                columns: new[] { "HseViolationId", "Kind", "Round", "Sha256" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_hse_violation_evidence_ProjectDocumentId",
                table: "hse_violation_evidence",
                column: "ProjectDocumentId");

            // FR-024a – HSE (#883): review moves from PM to the head of Construction (Phòng CM). Permissions are
            // seeded only once, so existing databases change here and a later ADMIN revocation stays.
            migrationBuilder.Sql("""
                DECLARE @removed int, @added int;
                DELETE rp
                FROM role_permissions rp
                JOIN roles r ON r.Id = rp.RoleId
                JOIN permissions p ON p.Id = rp.PermissionId
                WHERE r.Code = 'PM' AND p.Module = 'construction.hse' AND p.Action IN ('confirm', 'close');
                SET @removed = @@ROWCOUNT;
                INSERT INTO role_permissions (RoleId, PermissionId, RoleGroupId, CreatedAt)
                SELECT r.Id, p.Id, g.Id, SYSUTCDATETIME()
                FROM roles r
                CROSS JOIN permissions p
                LEFT JOIN role_groups g ON r.Code = 'DEPT_HEAD' AND g.Code = 'CONSTRUCTION'
                WHERE p.Module = 'construction.hse'
                  AND ((r.Code = 'DEPT_HEAD' AND g.Id IS NOT NULL
                          AND p.Action IN ('manage', 'confirm', 'close', 'archive', 'restore'))
                      OR (r.Code = 'SITE_QAQC' AND p.Action IN ('manage', 'archive', 'restore')))
                  AND NOT EXISTS (SELECT 1 FROM role_permissions x
                      WHERE x.RoleId = r.Id AND x.PermissionId = p.Id
                        AND (x.RoleGroupId = g.Id OR (x.RoleGroupId IS NULL AND g.Id IS NULL)));
                SET @added = @@ROWCOUNT;
                IF @removed + @added > 0
                    INSERT INTO audit_logs (AuditId, CreatedAt, ActorType, Action, ResourceType, Message,
                        SourceSystem, Channel, Status)
                    VALUES (CONVERT(nvarchar(36), NEWID()), SYSUTCDATETIME(), 'system',
                        'rbac.hse.review-owner', 'RolePermission',
                        CONCAT('Removed HSE confirm and close from PM (', @removed, ' grants); granted HSE review to ',
                            'DEPT_HEAD of CONSTRUCTION and HSE editing to SITE_QAQC (', @added, ' grants)'),
                        'nihomebackend', 'job', 'success');
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "hse_violation_evidence");

            migrationBuilder.DropColumn(
                name: "RemediationRound",
                table: "hse_violations");
        }
    }
}
