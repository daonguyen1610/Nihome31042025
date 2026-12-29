import { randomUUID } from "node:crypto";
import { expect, type APIRequestContext, type APIResponse } from "@playwright/test";
import { TEST_USERS, loginToken } from "./auth";

interface DeletionImpact {
  planToken: string;
  rowVersion?: string;
  requiredConfirmation: string;
  items: { key: string; action: string; count: number }[];
}

const PENDING_APPROVAL_EMAILS = new Set([
  "quote.pendingApprovalEmails",
  "contract.approvalEmailsPending",
  "design.approvalEmailsPending",
  "workTasks.approvalEmailsPending",
  "workPackages.taskApprovalEmailsPending",
  "operations.approvalEmailsPending",
  "operations.scheduleEmailsInFlight",
  "workPackages.sendingEmails",
]);

/** Waits until the worker has sent the approval emails that block the hard delete of a root. */
export async function waitForApprovalEmailsSent(
  api: APIRequestContext,
  headers: { Authorization: string },
  resourcePath: string,
) {
  await expect
    .poll(
      async () => {
        const impact = (await (
          await api.get(`${resourcePath}/deletion-impact`, { headers })
        ).json()) as DeletionImpact;
        return waitsOnlyOnPendingApprovalEmails(impact);
      },
      { timeout: 60_000, intervals: [2_000] },
    )
    .toBe(false);
}

/**
 * Approving a quote, a contract review or a task queues an email in the durable outbox. The hard
 * delete plan blocks while that email is still pending, so cleanup must wait
 * for the worker, the same way the approval helper waits for the request
 * email. Only a plan whose blockers are all pending approval emails qualifies.
 */
function waitsOnlyOnPendingApprovalEmails(impact: DeletionImpact) {
  const blocking = (impact.items ?? []).filter((item) => item.action === "Block" && item.count > 0);
  return blocking.length > 0 && blocking.every((item) => PENDING_APPROVAL_EMAILS.has(item.key));
}

interface ResourceDetail {
  rowVersion?: string;
  archivedAt?: string | null;
}

interface HardDeleteOperation {
  operationId: string;
  isComplete: boolean;
  requiresManualAction: boolean;
  errorMessage?: string;
}

/** Sales records are archived before they are permanently deleted (002-crm-sales FR-048). */
const SALES_ROOT =
  /^\/api\/(customers|leads|opportunities|quotes|surveys|tenders|capability-documents)\/\d+$/;

/**
 * Deleting a project or purging a sales record needs its own permission, which only ADMIN holds by
 * default, and the person who built the fixture is a sales or project role. Cleanup is
 * configuration work, so those roots are removed as ADMIN; every other root keeps the caller's own
 * rights.
 */
async function cleanupHeaders(
  api: APIRequestContext,
  headers: { Authorization: string },
  resourcePath: string,
) {
  if (!resourcePath.startsWith("/api/operational-projects/") && !SALES_ROOT.test(resourcePath))
    return headers;
  return { Authorization: `Bearer ${await loginToken(api, TEST_USERS.admin)}` };
}

/**
 * A spec that failed half way leaves a quote waiting for approval, and an approval just given leaves
 * an email in the outbox. Both block the archive, and a cleanup that gives up there replaces the
 * error of the test itself. The quote is withdrawn and the email is waited for.
 */
async function archiveSalesRoot(
  api: APIRequestContext,
  headers: { Authorization: string },
  resourcePath: string,
) {
  const deadline = Date.now() + 60_000;
  let withdrawn = false;
  for (;;) {
    const detail = await api.get(resourcePath, { headers });
    if (detail.status() === 404) return;
    const { archivedAt, rowVersion } = (await detail.json()) as ResourceDetail;
    if (archivedAt) return;
    const archived = await api.post(`${resourcePath}/archive`, {
      headers,
      data: { reason: "E2E cleanup" },
    });
    if (archived.ok()) return;
    const body = await archived.text();
    if (
      !withdrawn &&
      body.includes("RECORD_ARCHIVE_IN_APPROVAL") &&
      resourcePath.startsWith("/api/quotes/")
    ) {
      const withdrawal = await api.post(`${resourcePath}/withdraw-approval`, {
        headers: { ...headers, "Idempotency-Key": randomUUID() },
        data: { rowVersion },
      });
      expect(withdrawal.ok(), `withdraw ${resourcePath}: ${await withdrawal.text()}`).toBe(true);
      withdrawn = true;
      continue;
    }
    const emailPending = body.includes("RECORD_ARCHIVE_EMAIL_PENDING");
    expect(emailPending && Date.now() < deadline, `archive ${resourcePath}: ${body}`).toBe(true);
    await new Promise((resolve) => setTimeout(resolve, 2_000));
  }
}

export async function hardDeleteBusinessRoot(
  api: APIRequestContext,
  callerHeaders: { Authorization: string },
  resourcePath: string,
) {
  const headers = await cleanupHeaders(api, callerHeaders, resourcePath);
  if (SALES_ROOT.test(resourcePath)) await archiveSalesRoot(api, headers, resourcePath);
  let deleteResponse: APIResponse | undefined;
  const pendingEmailDeadline = Date.now() + 60_000;
  for (let attempt = 1; attempt <= 40; attempt += 1) {
    const detailResponse = await api.get(resourcePath, { headers });
    if (detailResponse.status() === 404) return;
    expect(detailResponse.status(), `read ${resourcePath} before cleanup`).toBe(200);

    const impactResponse = await api.get(`${resourcePath}/deletion-impact`, { headers });
    expect(impactResponse.status(), `preview ${resourcePath} cleanup`).toBe(200);

    const detail = (await detailResponse.json()) as ResourceDetail;
    const impact = (await impactResponse.json()) as DeletionImpact;
    deleteResponse = await api.delete(resourcePath, {
      headers: { ...headers, "Idempotency-Key": randomUUID() },
      data: {
        planToken: impact.planToken,
        confirmation: impact.requiredConfirmation,
        rowVersion: impact.rowVersion ?? detail.rowVersion,
      },
    });
    if ([202, 204].includes(deleteResponse.status())) break;

    const errorBody = await deleteResponse.text();
    if (Date.now() < pendingEmailDeadline && waitsOnlyOnPendingApprovalEmails(impact)) {
      await new Promise((resolve) => setTimeout(resolve, 2_000));
      continue;
    }
    const isTransient = errorBody.includes("transient failure");
    if (!isTransient || attempt === 3) {
      expect([202, 204], errorBody).toContain(deleteResponse.status());
    }
    await new Promise((resolve) => setTimeout(resolve, attempt * 250));
  }

  expect(deleteResponse, `delete ${resourcePath}`).toBeDefined();
  if (!deleteResponse) return;
  if (deleteResponse.status() === 204) return;

  const acceptedOperation = (await deleteResponse.json()) as HardDeleteOperation;
  await expect
    .poll(
      async () => {
        const statusResponse = await api.get(
          `/api/hard-delete-operations/${acceptedOperation.operationId}`,
          { headers },
        );
        expect(statusResponse.status(), `read ${resourcePath} cleanup status`).toBe(200);
        const operation = (await statusResponse.json()) as HardDeleteOperation;
        expect(
          operation.requiresManualAction,
          operation.errorMessage ?? `${resourcePath} cleanup requires manual action`,
        ).toBe(false);
        return operation.isComplete;
      },
      {
        message: `wait for ${resourcePath} cleanup`,
        timeout: 30_000,
      },
    )
    .toBe(true);
}
