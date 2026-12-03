import type { APIRequestContext } from "@playwright/test";

import { test, expect, TEST_USERS, loginToken } from "../fixtures/auth";

/**
 * Each department has its own "Trưởng bộ phận · {phòng}" permission set on
 * /admin/roles. Ticking the FINANCE set must not touch HR, unsaved edits stay
 * with their own department, and the FINANCE head (chiefAccountant) gets the
 * new permission while the HR head does not. A new department can start as a
 * copy of FINANCE. afterAll puts every set back as it was.
 */
test.describe.configure({ mode: "serial" });

const PERM = "crm.leads.view";
const NEW_GROUP = "E2E_DEPTSET";

interface Role {
  id: number;
  code: string;
  grantsByDepartment?: boolean;
}
interface Group {
  id: number;
  code: string;
  names: { vi: string };
}

let token = "";
let deptHead: Role;
let finance: Group;
let hr: Group;
const original = new Map<number, string[]>();

const headers = () => ({ Authorization: `Bearer ${token}` });
const getSet = async (api: APIRequestContext, groupId: number) => {
  const res = await api.get(
    `/api/admin/rbac/roles/${deptHead.id}/permissions?roleGroupId=${groupId}`,
    { headers: headers() },
  );
  expect(res.ok()).toBeTruthy();
  return (await res.json()).permissions as string[];
};
const putSet = async (api: APIRequestContext, groupId: number, permissions: string[]) => {
  const res = await api.put(
    `/api/admin/rbac/roles/${deptHead.id}/permissions?roleGroupId=${groupId}`,
    { headers: headers(), data: { permissions } },
  );
  expect(res.ok(), await res.text()).toBeTruthy();
};
const deleteGroup = async (api: APIRequestContext, code: string) => {
  const groups = (await (
    await api.get("/api/admin/rbac/role-groups", { headers: headers() })
  ).json()) as Group[];
  const group = groups.find((item) => item.code === code);
  if (!group) return;
  const preview = await api.get(`/api/admin/rbac/role-groups/${group.id}/deletion-impact`, {
    headers: headers(),
  });
  const impact = await preview.json();
  if (impact.canDelete)
    await api.delete(`/api/admin/rbac/role-groups/${group.id}`, {
      headers: headers(),
      data: { confirmation: code, planToken: impact.planToken },
    });
};

test.beforeAll(async ({ api }) => {
  token = await loginToken(api, TEST_USERS.superAdmin);
  const roles = (await (
    await api.get("/api/admin/rbac/roles", { headers: headers() })
  ).json()) as Role[];
  deptHead = roles.find((role) => role.grantsByDepartment)!;
  const groups = (await (
    await api.get("/api/admin/rbac/role-groups", { headers: headers() })
  ).json()) as Group[];
  finance = groups.find((group) => group.code === "FINANCE")!;
  hr = groups.find((group) => group.code === "HR")!;
  for (const group of [finance, hr]) original.set(group.id, await getSet(api, group.id));
  // Start from a known state: neither department grants the permission.
  for (const group of [finance, hr])
    await putSet(
      api,
      group.id,
      original.get(group.id)!.filter((code) => code !== PERM),
    );
  await deleteGroup(api, NEW_GROUP);
});

test.afterAll(async ({ api }) => {
  for (const [groupId, permissions] of original) await putSet(api, groupId, permissions);
  await deleteGroup(api, NEW_GROUP);
});

test("each department set is edited and saved on its own", async ({ page, loginInBrowserAs }) => {
  await loginInBrowserAs(page, TEST_USERS.superAdmin);
  await page.setViewportSize({ width: 1440, height: 900 });
  await page.goto("/admin/roles");
  await expect(page.getByTestId("rbac-role-editor")).toBeVisible({ timeout: 15_000 });

  // a. The detached department selector is gone.
  await expect(page.getByTestId("rbac-dept-head-group")).toHaveCount(0);

  // b. Tick the permission in the FINANCE column of the matrix; HR stays as it was.
  await page.getByTestId("rbac-view-matrix").click();
  const financeCode = `DEPT_HEAD:FINANCE`;
  await expect(page.getByTestId(`rbac-col-${financeCode}`)).toContainText(`Trưởng bộ phận`);
  await expect(page.getByTestId(`rbac-col-${financeCode}`)).toContainText(finance.names.vi);
  await page.locator("#rbac-search").fill(PERM);
  const financeBox = page.getByLabel(`${financeCode} ${PERM}`, { exact: true }).first();
  const hrBox = page.getByLabel(`DEPT_HEAD:HR ${PERM}`, { exact: true }).first();
  await expect(financeBox).not.toBeChecked();
  await financeBox.check();
  await expect(hrBox).not.toBeChecked();
  await expect(page.getByTestId(`rbac-save-${financeCode}`)).toBeEnabled();
  await expect(page.getByTestId("rbac-save-DEPT_HEAD:HR")).toBeDisabled();

  // c. The editor shows the same draft. Edit and undo HR, then save FINANCE.
  await page.getByTestId("rbac-view-editor").click();
  await page.getByTestId(`rbac-role-${financeCode}`).click();
  await expect(page.getByRole("heading", { level: 2, name: finance.names.vi })).toBeVisible();
  await expect(page.getByTestId("rbac-role-group")).toHaveCount(0);
  await expect(page.getByLabel(`${financeCode} ${PERM}`, { exact: true })).toBeChecked();
  await page.getByTestId("rbac-role-DEPT_HEAD:HR").click();
  const hrEditorBox = page.getByLabel(`DEPT_HEAD:HR ${PERM}`, { exact: true });
  await hrEditorBox.click();
  await expect(page.getByTestId("rbac-save-DEPT_HEAD:HR")).toBeEnabled();
  await page
    .getByTestId("rbac-role-editor")
    .getByRole("button", { name: /Hoàn tác|Reset/i })
    .click();
  await expect(hrEditorBox).not.toBeChecked();
  await page.getByTestId(`rbac-role-${financeCode}`).click();
  const saved = page.waitForResponse(
    (res) =>
      res.request().method() === "PUT" &&
      res.url().includes(`/roles/${deptHead.id}/permissions?roleGroupId=${finance.id}`),
  );
  await page.getByTestId(`rbac-save-${financeCode}`).click();
  expect((await saved).ok()).toBeTruthy();
  await page.goto(`/admin/roles/${deptHead.id}?department=FINANCE`);
  await page.locator("#rbac-search").fill(PERM);
  await expect(page.getByLabel(`${financeCode} ${PERM}`, { exact: true })).toBeChecked();
});

test("the FINANCE head gets the permission and the HR head does not", async ({
  page,
  loginInBrowserAs,
  api,
}) => {
  expect(await getSet(api, finance.id)).toContain(PERM);
  expect(await getSet(api, hr.id)).not.toContain(PERM);

  await loginInBrowserAs(page, TEST_USERS.chiefAccountant);
  await page.goto("/admin/leads");
  await expect(page.getByText(/^403$/)).toHaveCount(0, { timeout: 15_000 });

  await page.context().clearCookies();
  await loginInBrowserAs(page, TEST_USERS.hrHead);
  await page.goto("/admin/leads");
  await expect(page.getByText(/^403$/)).toBeVisible({ timeout: 15_000 });
});

test("a new department can start as a copy of FINANCE", async ({ page, loginInBrowserAs, api }) => {
  const created = await api.post("/api/admin/rbac/role-groups", {
    headers: headers(),
    data: {
      code: NEW_GROUP,
      names: { vi: "Phòng E2E", en: "E2E Department", zh: "E2E 部门", ja: "E2E 部署" },
      sortOrder: 95,
    },
  });
  expect(created.status(), await created.text()).toBe(201);
  const groupId = (await created.json()).id as number;
  const financeSet = await getSet(api, finance.id);
  const catalog = (await (
    await api.get("/api/admin/rbac/permissions", { headers: headers() })
  ).json()) as { code: string }[];
  const extra = catalog.map((p) => p.code).find((code) => !financeSet.includes(code))!;

  await loginInBrowserAs(page, TEST_USERS.superAdmin);
  await page.setViewportSize({ width: 1440, height: 900 });
  await page.goto(`/admin/roles/${deptHead.id}?department=${NEW_GROUP}`);
  const code = `DEPT_HEAD:${NEW_GROUP}`;
  await expect(page.getByRole("heading", { level: 2, name: /Phòng E2E/ })).toBeVisible({
    timeout: 15_000,
  });

  // The empty set warns and offers the copy.
  await page.getByTestId("rbac-copy-open").click();
  await expect(page.getByTestId("rbac-copy-source-fresh")).toBeChecked();
  await page.getByTestId("rbac-copy-source-copy").check();
  const value = await page
    .locator("#rbac-copy-template option", { hasText: "(DEPT_HEAD:FINANCE)" })
    .getAttribute("value");
  await page.getByTestId("rbac-copy-template").selectOption(value!);
  await page.getByTestId("rbac-copy-apply").click();

  // Copied into the draft only: nothing saved yet.
  await expect(page.getByTestId(`rbac-save-${code}`)).toBeEnabled();
  expect(await getSet(api, groupId)).toEqual([]);

  await page.locator("#rbac-search").fill(extra);
  await page.getByLabel(`${code} ${extra}`, { exact: true }).click();
  const saved = page.waitForResponse(
    (res) =>
      res.request().method() === "PUT" && res.url().includes(`/permissions?roleGroupId=${groupId}`),
  );
  await page.getByTestId(`rbac-save-${code}`).click();
  expect((await saved).ok()).toBeTruthy();

  expect((await getSet(api, groupId)).sort()).toEqual([...financeSet, extra].sort());
  // No link to the template: FINANCE is unchanged.
  expect((await getSet(api, finance.id)).sort()).toEqual([...financeSet].sort());
});
