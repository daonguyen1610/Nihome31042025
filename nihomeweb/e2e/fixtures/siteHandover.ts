import { randomUUID } from "node:crypto";
import { type APIRequestContext, expect } from "@playwright/test";
import { execSql } from "./db";

/**
 * The site diary opens once BB-04 (site handover minutes) is attached to the project's start
 * conditions. The document row is a fixture; the attach itself goes through the real API.
 */
export async function attachSiteHandover(
  api: APIRequestContext,
  headers: Record<string, string>,
  operationalProjectId: number,
) {
  const unique = randomUUID().slice(0, 8);
  const documentId = Number(
    execSql(`SET NOCOUNT ON; SET QUOTED_IDENTIFIER ON; SET ANSI_NULLS ON;
      INSERT INTO project_documents
        (OperationalProjectId, Category, SourceModule, SourceType, LocalPath, OriginalFileName,
         ContentType, Size, Sha256, Origin, Generation, DesiredOperation, SyncStatus,
         SyncAttemptCount, IsDownloadable, ConflictState, CreatedAt, UpdatedAt, DriveCheckedAt)
      OUTPUT INSERTED.Id
      VALUES (${operationalProjectId}, 'Handover', 'Handover', 'ManualUpload',
        '/files/project-documents/${operationalProjectId}/bb04-${unique}.pdf', 'bb04-${unique}.pdf',
        'application/pdf', 1, '${"c".repeat(64)}', 'Nicon', 1, 'None', 'Synced',
        0, 1, 'None', SYSUTCDATETIME(), SYSUTCDATETIME(), SYSUTCDATETIME());`).trim(),
  );
  const response = await api.put(
    `/api/operational-projects/${operationalProjectId}/construction/preparation`,
    {
      headers: { ...headers, "Idempotency-Key": `bb04-${unique}` },
      data: {
        wbsBaselineReference: `WBS-${unique}`,
        scheduleBaselineReference: `SCHEDULE-${unique}`,
        sCurveBaselineReference: `SCURVE-${unique}`,
        bchOrganizationReference: `BCH-${unique}`,
        resourcePlanReference: `RESOURCE-${unique}`,
        budgetBaselineReference: `BUDGET-${unique}`,
        siteHandoverDocumentId: documentId,
      },
    },
  );
  expect(response.ok(), await response.text()).toBeTruthy();
}
