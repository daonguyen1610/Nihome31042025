import { expect, type APIRequestContext } from "@playwright/test";
import { loginToken, TEST_USERS } from "./auth";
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

/** Sets limit A and returns the old value. A blank A sends every material request to BGĐ. */
export async function setProcurementLimit(api: APIRequestContext, limit: number | null) {
  const headers = { Authorization: `Bearer ${await loginToken(api, TEST_USERS.admin)}` };
  const url = "/api/site-settings/procurement-limit";
  const current = await api.get(url, { headers });
  expect(current.status(), await current.text()).toBe(200);
  const previous = (await current.json()).limit as number | null;
  const saved = await api.put(url, { headers, data: { limit } });
  expect(saved.status(), await saved.text()).toBe(200);
  return previous;
}
