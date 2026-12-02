import { randomUUID } from "node:crypto";
import { expect, type APIRequestContext } from "@playwright/test";
import { TEST_USERS } from "./auth";

type SeededUser = (typeof TEST_USERS)[keyof typeof TEST_USERS];

/**
 * The database id of a seeded account. Site records are scoped to the design project's manager
 * and to the owner of a construction task, so a test gives the real actor that role (the PM
 * manages the project; the QA/QC engineer owns the task) instead of acting as an administrator.
 * `adminHeaders` only looks the id up (fixture setup).
 */
export async function seededUserId(
  api: APIRequestContext,
  adminHeaders: Record<string, string>,
  user: SeededUser,
): Promise<number> {
  // Search by phone: tests keep adding users, so the seeded one may not be on a first page.
  const users = await api.get(`/api/users?search=${encodeURIComponent(user.phoneNumber)}`, {
    headers: adminHeaders,
  });
  expect(users.status(), await users.text()).toBe(200);
  const id = ((await users.json()) as { items: { id: number; phoneNumber: string }[] }).items.find(
    (item) => item.phoneNumber === user.phoneNumber,
  )?.id;
  expect(id, `seeded account ${user.phoneNumber} must exist`).toBeTruthy();
  return id!;
}

type AddedMember = {
  api: APIRequestContext;
  adminHeaders: Record<string, string>;
  operationalProjectId: number;
  memberId: number;
  rowVersion: string;
  data: Record<string, unknown>;
};
const addedMembers: AddedMember[] = [];

/**
 * Puts a seeded account on a project's team, so the project appears in its lists. A non-admin
 * user sees only the projects they belong to. The main PM is the project's manager, not a team
 * member; use `roleCode` "Architect", "SiteEngineer", "QuantitySurveyor" and so on for others.
 * Membership also grants the design view rights (PermissionService), so a spec that calls this
 * must end the membership with `test.afterEach(endAddedProjectMembers)`; otherwise the seeded
 * account keeps those rights in later specs, such as the RBAC matrix.
 */
export async function addProjectMember(
  api: APIRequestContext,
  adminHeaders: Record<string, string>,
  operationalProjectId: number,
  user: SeededUser,
  roleCode: string,
  position: string,
): Promise<number> {
  const userId = await seededUserId(api, adminHeaders, user);
  const data = {
    userId,
    position,
    startedAt: new Date(Date.now() - 86_400_000).toISOString(),
    roles: [{ roleCode, scope: "Project" }],
  };
  const response = await api.post(
    `/api/operational-projects/${operationalProjectId}/team/members`,
    { headers: { ...adminHeaders, "Idempotency-Key": randomUUID() }, data },
  );
  expect(response.status(), await response.text()).toBe(201);
  const member = (await response.json()) as { id: number; rowVersion: string };
  addedMembers.push({
    api,
    adminHeaders,
    operationalProjectId,
    memberId: member.id,
    rowVersion: member.rowVersion,
    data,
  });
  return userId;
}

/** The seeded account with this database id, or undefined for a user a test created. */
export async function seededUserById(
  api: APIRequestContext,
  adminHeaders: Record<string, string>,
  userId: number,
): Promise<SeededUser | undefined> {
  const response = await api.get(`/api/users/${userId}`, { headers: adminHeaders });
  expect(response.status(), await response.text()).toBe(200);
  const phoneNumber = ((await response.json()) as { phoneNumber: string }).phoneNumber;
  return Object.values(TEST_USERS).find((user) => user.phoneNumber === phoneNumber);
}

/**
 * Ends every membership `addProjectMember` added in this test (see its note). It tries every
 * membership before failing, so one refused update does not leave the others active.
 */
export async function endAddedProjectMembers(): Promise<void> {
  const failures: string[] = [];
  for (const member of addedMembers.splice(0)) {
    const path = `/api/operational-projects/${member.operationalProjectId}/team/members/${member.memberId}`;
    try {
      const response = await member.api.put(path, {
        headers: { ...member.adminHeaders, "Idempotency-Key": randomUUID() },
        data: { ...member.data, endedAt: new Date().toISOString(), rowVersion: member.rowVersion },
      });
      if (response.status() !== 200)
        failures.push(`${path}: ${response.status()} ${await response.text()}`);
    } catch (error) {
      failures.push(`${path}: ${String(error)}`);
    }
  }
  expect(failures, "every team membership the test added must end").toEqual([]);
}
