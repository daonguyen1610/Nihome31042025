import type { APIRequestContext } from "@playwright/test";
import { expect, loginToken, TEST_USERS, type TestUser } from "./auth";
import { execSql } from "./db";
import { createDesignProject } from "./designProjects";

type Headers = Record<string, string>;

interface IfcReleaseBody {
  status: string;
  rowVersion: string;
  approval: { currentStepName?: string | null };
}

async function seededUserId(api: APIRequestContext, headers: Headers, user: TestUser) {
  const users = await (await api.get("/api/users?take=200", { headers })).json();
  const found = users.items.find(
    (item: { phoneNumber: string }) => item.phoneNumber === user.phoneNumber,
  );
  expect(found, `seeded user ${user.role} ${user.phoneNumber}`).toBeTruthy();
  return found.id as number;
}

/**
 * Design project whose Chủ nhiệm (design manager) is the seeded designManager user and whose
 * operational project has the seeded pm user as PM chính. They are two different people, and
 * both differ from the preparer (architect), so the IFC approval chain has two real steps.
 */
export async function createIfcDesignProject(
  api: APIRequestContext,
  options: { headers: Headers; name: string; customerId: number },
): Promise<number> {
  const designManagerId = await seededUserId(api, options.headers, TEST_USERS.designManager);
  const pmId = await seededUserId(api, options.headers, TEST_USERS.pm);
  const designId = await createDesignProject(api, {
    ...options,
    projectManagerUserId: designManagerId,
  });
  const design = await (
    await api.get(`/api/design-projects/${designId}`, { headers: options.headers })
  ).json();
  // Fixture setup outside the flow under test: only the PM chính differs from the design manager.
  execSql(
    `SET QUOTED_IDENTIFIER ON; UPDATE operational_projects SET ProjectManagerUserId=${pmId} WHERE Id=${design.operationalProjectId};`,
  );
  return designId;
}

async function actorHeaders(api: APIRequestContext, user: TestUser): Promise<Headers> {
  return { Authorization: `Bearer ${await loginToken(api, user)}` };
}

async function load(api: APIRequestContext, headers: Headers, releaseId: number) {
  const response = await api.get(`/api/ifc-releases/${releaseId}`, { headers });
  expect(response.ok(), await response.text()).toBe(true);
  return (await response.json()) as IfcReleaseBody;
}

/**
 * The preparer (architect) sends the packet and picks designManager for the check and pm for the
 * approval. Returns the raw response so a test can assert a block.
 */
export async function submitIfcRelease(api: APIRequestContext, releaseId: number) {
  const headers = await actorHeaders(api, TEST_USERS.architect);
  const { rowVersion } = await load(api, headers, releaseId);
  // The preparer may not list users, so fixture setup looks the ids up as the super admin.
  const lookup = await actorHeaders(api, TEST_USERS.superAdmin);
  const approverUserIds = [
    await seededUserId(api, lookup, TEST_USERS.designManager),
    await seededUserId(api, lookup, TEST_USERS.pm),
  ];
  return api.post(`/api/ifc-releases/${releaseId}/submit`, {
    headers,
    data: { rowVersion, approverUserIds },
  });
}

async function decide(
  api: APIRequestContext,
  releaseId: number,
  user: TestUser,
  action: "approve" | "return",
  reason?: string,
) {
  const headers = await actorHeaders(api, user);
  const { rowVersion } = await load(api, headers, releaseId);
  return api.post(`/api/ifc-releases/${releaseId}/${action}`, {
    headers,
    data: { rowVersion, reason },
  });
}

/**
 * Real chain: architect sends, designManager (step 1, design check) checks, pm (step 2, release
 * approval) approves and the packet is released. The preparer cannot approve his own packet.
 */
export async function releaseIfcThroughApproval(api: APIRequestContext, releaseId: number) {
  const submitted = await submitIfcRelease(api, releaseId);
  expect(submitted.ok(), await submitted.text()).toBe(true);
  expect((await submitted.json()).status).toBe("PendingCheck");

  const byPreparer = await decide(api, releaseId, TEST_USERS.architect, "approve");
  expect(byPreparer.status()).toBe(400);
  expect((await byPreparer.json()).code).toBe("IFC_NOT_YOUR_TURN");

  const checked = await decide(api, releaseId, TEST_USERS.designManager, "approve");
  expect(checked.ok(), await checked.text()).toBe(true);
  expect((await checked.json()).status).toBe("PendingApproval");

  const approved = await decide(api, releaseId, TEST_USERS.pm, "approve");
  expect(approved.ok(), await approved.text()).toBe(true);
  const released = (await approved.json()) as IfcReleaseBody;
  expect(released.status).toBe("Released");
  return released;
}
