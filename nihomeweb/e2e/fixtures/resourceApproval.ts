import { execSql } from "./db";

/** Prepares a published site baseline for the approval flow on the E2E database. */
export function seedMaterialRequestSiteManager(
  projectId: number,
  siteManagerId: number,
  pmId: number,
) {
  if (![projectId, siteManagerId, pmId].every((id) => Number.isSafeInteger(id) && id > 0)) {
    throw new Error("Each resource approval fixture ID must be a positive integer.");
  }

  execSql(`
    SET NOCOUNT ON;
    IF NOT EXISTS (
      SELECT 1 FROM operational_project_members
      WHERE OperationalProjectId = ${projectId} AND UserId = ${siteManagerId} AND EndedAt IS NULL
    )
    INSERT INTO operational_project_members
      (OperationalProjectId, UserId, Position, StartedAt, Source, CreatedAt, CreatedByUserId,
       UpdatedAt, UpdatedByUserId)
    VALUES (${projectId}, ${siteManagerId}, N'Site manager', DATEADD(second,-1,SYSUTCDATETIME()),
      N'Manual', SYSUTCDATETIME(), ${pmId}, SYSUTCDATETIME(), ${pmId});
    IF NOT EXISTS (
      SELECT 1 FROM cm_schedule_baselines
      WHERE OperationalProjectId = ${projectId} AND Status = N'Published' AND SiteManagerUserId = ${siteManagerId}
    )
    INSERT INTO cm_schedule_baselines
      (OperationalProjectId, Version, CrmRevisionId, Status, ChangeReason, ItemsJson, SiteManagerUserId,
       ApproverUserId, CreatedByUserId, CreatedAt, PublishedAt)
    SELECT ${projectId}, COALESCE(MAX(Version),0)+1, 0, N'Published', N'E2E resource checks', N'[]',
      ${siteManagerId}, ${pmId}, ${pmId}, SYSUTCDATETIME(), SYSUTCDATETIME()
    FROM cm_schedule_baselines WHERE OperationalProjectId = ${projectId};
  `);
}
