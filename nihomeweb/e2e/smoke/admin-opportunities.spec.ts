import { test, expect, TEST_USERS, actorId } from "../fixtures/auth";
import { pickFirstPerson } from "../fixtures/people";
import type { APIRequestContext } from "@playwright/test";
import { hardDeleteBusinessRoot } from "../fixtures/hardDelete";
import { passGate1, pendGate1 } from "../fixtures/opportunityGate";
import { fillProjectSite } from "../fixtures/projectSite";

// These browser journeys create and permanently delete related business roots.
// Keep their cleanup transactions from contending with each other in SQL Server.
test.describe.configure({ mode: "default" });

/**
 * End-to-end smoke coverage for NIH-83 Opportunity module against the live
 * docker stack. Verifies the deployed HTTP surface (JWT auth, RBAC scoping,
 * stage transition rules, Kanban pipeline) plus the SPA route renders the
 * page without JS errors for a role that has access.
 */

function authed(api: APIRequestContext, token: string) {
  const auth = { Authorization: `Bearer ${token}` };
  return {
    get: (path: string) => api.get(path, { headers: auth }),
    me: actorId(auth),
    post: (path: string, data: unknown) => api.post(path, { headers: auth, data }),
    put: (path: string, data: unknown) => api.put(path, { headers: auth, data }),
    patch: (path: string, data: unknown) => api.patch(path, { headers: auth, data }),
    del: (path: string, data?: unknown) => api.delete(path, { headers: auth, data }),
  };
}

async function deleteOpportunity(api: APIRequestContext, token: string, opportunityId: number) {
  const client = authed(api, token);
  const [impactResponse, detailResponse] = await Promise.all([
    client.get(`/api/opportunities/${opportunityId}/deletion-impact`),
    client.get(`/api/opportunities/${opportunityId}`),
  ]);
  expect(impactResponse.status(), `preview opportunity ${opportunityId}`).toBe(200);
  expect(detailResponse.status(), `read opportunity ${opportunityId}`).toBe(200);
  const impact = (await impactResponse.json()) as {
    planToken: string;
    requiredConfirmation: string;
  };
  const detail = (await detailResponse.json()) as { rowVersion: string };
  return client.del(`/api/opportunities/${opportunityId}`, {
    planToken: impact.planToken,
    confirmation: impact.requiredConfirmation,
    rowVersion: detail.rowVersion,
  });
}

async function createCustomer(api: APIRequestContext, token: string): Promise<number> {
  const c = authed(api, token);
  const suffix = Math.random().toString(36).slice(2, 8);
  const res = await c.post("/api/customers", {
    ownerUserId: c.me,
    type: "Individual",
    name: `[E2E-OPP] Customer ${suffix}`,
    sourceCode: "marketing",
    primaryContact: {
      fullName: `E2E Contact ${suffix}`,
      phone: `0987${Math.floor(1_000_000 + Math.random() * 8_000_000)}`,
      email: `opp-${suffix}@test.example`,
      isPrimary: true,
    },
  });
  expect(res.status(), "create customer for opp e2e").toBe(201);
  const body = await res.json();
  return body.id as number;
}

async function createOpportunity(
  api: APIRequestContext,
  token: string,
  customerId: number,
  overrides: Record<string, unknown> = {},
): Promise<number> {
  const c = authed(api, token);
  const res = await c.post("/api/opportunities", {
    ownerUserId: c.me,
    name: `[E2E-OPP] Deal ${Math.random().toString(36).slice(2, 8)}`,
    customerId,
    estimatedValue: 1_000_000,
    winProbability: 25,
    ...overrides,
  });
  expect(res.status(), "create opportunity e2e").toBe(201);
  const body = await res.json();
  return body.id as number;
}

test("SALE can CRUD only their own opportunities", async ({ api, loginAs }) => {
  const saleToken = await loginAs(TEST_USERS.sale);
  const managerToken = await loginAs(TEST_USERS.salesManager);

  // Manager creates an opportunity that SALE does not own.
  const foreignCustomer = await createCustomer(api, managerToken);
  const foreignOp = await createOpportunity(api, managerToken, foreignCustomer);

  // SALE list must not include the manager-owned row.
  const saleList = await authed(api, saleToken).get("/api/opportunities?pageSize=100");
  expect(saleList.status()).toBe(200);
  const list = await saleList.json();
  expect((list.items as Array<{ id: number }>).some((o) => o.id === foreignOp)).toBeFalsy();

  // Direct GET should 404 to hide the resource entirely.
  const direct = await authed(api, saleToken).get(`/api/opportunities/${foreignOp}`);
  expect(direct.status()).toBe(404);

  // DELETE 404 as well — regression guard for the CRM cross-owner leak fixed in NIH-78.
  const del = await authed(api, saleToken).del(`/api/opportunities/${foreignOp}`, {
    planToken: "a".repeat(64),
    confirmation: `OPPORTUNITY-${foreignOp}`,
    rowVersion: "AAAAAAAAAAA=",
  });
  expect(del.status()).toBe(404);

  // Manager still sees the row afterwards.
  const stillThere = await authed(api, managerToken).get(`/api/opportunities/${foreignOp}`);
  expect(stillThere.status()).toBe(200);
  expect((await deleteOpportunity(api, managerToken, foreignOp)).status()).toBe(204);
});

test("Stage transition deployment smoke — next stage succeeds and Lost requires reason + note", async ({
  api,
  loginAs,
}) => {
  const token = await loginAs(TEST_USERS.salesManager);
  const customerId = await createCustomer(api, token);
  const c = authed(api, token);

  // Path 1 — forward transition Prospecting → Qualification succeeds and appends a StageChange activity.
  const opA = await createOpportunity(api, token, customerId);
  const fwd = await c.patch(`/api/opportunities/${opA}/stage`, { targetStage: "Qualification" });
  expect(fwd.status()).toBe(200);
  const detailA = await c.get(`/api/opportunities/${opA}`);
  const bodyA = await detailA.json();
  expect(bodyA.stage).toBe("Qualification");
  expect(
    (bodyA.activities as Array<{ type: string }>).some((a) => a.type === "StageChange"),
  ).toBeTruthy();

  // Path 2 — Lost requires reason + note.
  const opB = await createOpportunity(api, token, customerId);
  const missingReason = await c.patch(`/api/opportunities/${opB}/stage`, { targetStage: "Lost" });
  expect(missingReason.status()).toBe(400);
  const invalidReason = await c.patch(`/api/opportunities/${opB}/stage`, {
    targetStage: "Lost",
    lostReasonCode: "invented-reason",
    lostNote: "n/a",
  });
  expect(invalidReason.status()).toBe(400);
  const okLost = await c.patch(`/api/opportunities/${opB}/stage`, {
    targetStage: "Lost",
    lostReasonCode: "price",
    lostNote: "E2E: khách hỏi giá cao.",
  });
  expect(okLost.status()).toBe(200);

  // Path 3 — skipping directly to Won is blocked because the sequential stages
  // and a linked signed contract are required.
  const opC = await createOpportunity(api, token, customerId);
  const skipped = await c.patch(`/api/opportunities/${opC}/stage`, { targetStage: "Won" });
  expect(skipped.status()).toBe(400);

  // Clean up.
  expect((await deleteOpportunity(api, token, opA)).status()).toBe(204);
  expect((await deleteOpportunity(api, token, opB)).status()).toBe(204);
  expect((await deleteOpportunity(api, token, opC)).status()).toBe(204);
});

test("Pipeline endpoint returns six columns with totals aggregated server-side", async ({
  api,
  loginAs,
}) => {
  const token = await loginAs(TEST_USERS.salesManager);
  const c = authed(api, token);

  const res = await c.get("/api/opportunities/pipeline");
  expect(res.status()).toBe(200);
  const body = await res.json();
  const columns = body.columns as Array<{ stage: string; count: number; totalValue: number }>;
  expect(columns).toHaveLength(6);
  expect(columns.map((c) => c.stage)).toEqual([
    "Prospecting",
    "Qualification",
    "Proposal",
    "Negotiation",
    "Won",
    "Lost",
  ]);
  // Each column has a numeric count + totalValue (server-side aggregation, not client-side).
  for (const col of columns) {
    expect(typeof col.count).toBe("number");
    expect(typeof col.totalValue).toBe("number");
  }
});

test("Roles without crm.opportunities.view get 403 on the endpoint", async ({ api, loginAs }) => {
  for (const role of [TEST_USERS.warehouse, TEST_USERS.design, TEST_USERS.qs] as const) {
    const token = await loginAs(role);
    const res = await authed(api, token).get("/api/opportunities");
    expect(res.status(), `${role.role} must not access opportunities`).toBe(403);
  }
});

test("SPA renders /admin/opportunities without console errors for the head of Kinh doanh", async ({
  page,
  loginInBrowserAs,
  baseURL,
}) => {
  const jsErrors: string[] = [];
  page.on("pageerror", (err) => jsErrors.push(err.message));

  await loginInBrowserAs(page, TEST_USERS.salesManager);
  await page.goto(`${baseURL}/admin/opportunities`, { waitUntil: "networkidle" });

  await expect(page.getByRole("heading", { name: /Cơ hội|Opportunit/i })).toBeVisible();
  // Table view button exists (default view). Pipeline toggle available.
  await expect(page.getByRole("button", { name: /^Bảng$|Table/ })).toBeVisible();
  await expect(page.getByRole("button", { name: /^Pipeline$/ })).toBeVisible();

  expect(jsErrors, `Unexpected JS errors: ${jsErrors.join("\n")}`).toHaveLength(0);
});

test("Sales starts Concept from Opportunity before a contract", async ({
  api,
  page,
  loginAs,
  loginInBrowserAs,
  baseURL,
}) => {
  const token = await loginAs(TEST_USERS.salesManager);
  const customerId = await createCustomer(api, token);
  const client = authed(api, token);
  const projectResponse = await client.post("/api/operational-projects", {
    projectManagerUserId: client.me,
    name: `[E2E-OPP] Design first ${Math.random().toString(36).slice(2, 8)}`,
    customerId,
  });
  expect(projectResponse.status()).toBe(201);
  const projectId = ((await projectResponse.json()) as { id: number }).id;
  const opportunityId = await createOpportunity(api, token, customerId);

  await loginInBrowserAs(page, TEST_USERS.salesManager);
  await page.goto(`${baseURL}/admin/opportunities/${opportunityId}`, { waitUntil: "networkidle" });
  const dialog = page.getByTestId("opportunity-detail-dialog");
  const createQuote = dialog.getByTestId("opportunity-create-quote");
  const createDesign = dialog.getByTestId("opportunity-create-design-project");
  await expect(createQuote).toBeVisible();
  await expect(createDesign).toBeVisible();

  await createDesign.click();
  await expect(page).toHaveURL(
    new RegExp(`/admin/opportunities/${opportunityId}/design-project/new$`),
  );
  const form = page.getByTestId("opportunity-design-form");
  await expect(form).toBeVisible();
  await expect(form.getByRole("alert")).toHaveCount(0);
  await form.getByTestId("opportunity-design-submit").click();
  await expect(form.getByRole("alert")).toContainText(/Dự án|operational project/i);
  await form.getByRole("combobox", { name: /Dự án|Operational project/i }).click();
  await page.getByRole("option", { name: new RegExp(`Design first`) }).click();

  const startResponse = page.waitForResponse(
    (response) =>
      response.request().method() === "POST" &&
      new URL(response.url()).pathname === `/api/opportunities/${opportunityId}/design-project`,
  );
  await form.getByTestId("opportunity-design-submit").click();
  const response = await startResponse;
  expect(response.status()).toBe(200);
  const result = (await response.json()) as {
    created: boolean;
    designProject: { id: number; currentStage: string; contractId: number | null };
  };
  expect(result.created).toBe(true);
  expect(result.designProject).toMatchObject({ currentStage: "Concept", contractId: null });
  await expect(page).toHaveURL(new RegExp(`/admin/opportunities/${opportunityId}$`));
  await expect(
    page.getByTestId("opportunity-detail-dialog").getByTestId("opportunity-create-design-project"),
  ).toHaveCount(0);
  await expect(
    page.getByTestId("opportunity-detail-dialog").getByTestId("opportunity-open-design-project"),
  ).toBeVisible();
  await expect(
    page.getByTestId("opportunity-detail-dialog").getByTestId("opportunity-open-design-project"),
  ).toBeDisabled();

  const linkedOpportunity = await client.get(`/api/opportunities/${opportunityId}`);
  expect(
    ((await linkedOpportunity.json()) as { operationalProjectId: number }).operationalProjectId,
  ).toBe(projectId);

  // The state survives a reload and remains usable on a narrow phone-sized viewport.
  await page.setViewportSize({ width: 390, height: 844 });
  await page.reload({ waitUntil: "networkidle" });
  await expect(page.getByTestId("opportunity-open-design-project")).toBeVisible();
  expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(390);

  const managerHeaders = { Authorization: `Bearer ${token}` };
  await hardDeleteBusinessRoot(api, managerHeaders, `/api/opportunities/${opportunityId}`);
  await hardDeleteBusinessRoot(api, managerHeaders, `/api/operational-projects/${projectId}`);
  await hardDeleteBusinessRoot(api, managerHeaders, `/api/customers/${customerId}`);
});

test("Sales can create the missing operational project and return to the design form", async ({
  api,
  page,
  loginAs,
  loginInBrowserAs,
  baseURL,
}) => {
  const token = await loginAs(TEST_USERS.salesManager);
  const customerId = await createCustomer(api, token);
  const opportunityId = await createOpportunity(api, token, customerId);
  await loginInBrowserAs(page, TEST_USERS.salesManager);
  await page.goto(`${baseURL}/admin/opportunities/${opportunityId}`, { waitUntil: "networkidle" });
  await page.getByTestId("opportunity-create-design-project").click();
  const form = page.getByTestId("opportunity-design-form");
  await form.getByRole("link", { name: /Tạo Dự án mới|Create an operational project/i }).click();
  await expect(page).toHaveURL(/\/admin\/operational-projects\?create=1/);
  const projectDialog = page.getByRole("dialog");
  await expect(projectDialog).toBeVisible();
  const codeInput = projectDialog.getByTestId("operational-project-code");
  await expect(codeInput).toHaveValue(/^PJ-\d{4}-\d{4}$/);
  await expect(projectDialog).toContainText(
    /Sau khi tạo dự án, mã này không thể thay đổi|cannot be changed after/i,
  );
  const customProjectCode = `DB-E2E-${Date.now().toString().slice(-8)}`;
  await codeInput.fill(customProjectCode.toLowerCase());
  await projectDialog.getByLabel(/Tên dự án|Project name/i).fill("Project from design handoff");
  await fillProjectSite(page, projectDialog);
  const projectCreateResponsePromise = page.waitForResponse(
    (response) =>
      response.request().method() === "POST" &&
      new URL(response.url()).pathname === "/api/operational-projects",
  );
  await projectDialog.getByRole("button", { name: /Lưu|Save/i }).click();
  const projectCreateResponse = await projectCreateResponsePromise;
  expect(projectCreateResponse.status()).toBe(201);
  const createdProject = (await projectCreateResponse.json()) as { id: number; code: string };
  expect(createdProject.code).toBe(customProjectCode);
  await expect(page).toHaveURL(
    new RegExp(`/admin/opportunities/${opportunityId}/design-project/new\\?projectId=\\d+`),
  );
  await expect(form.getByRole("combobox", { name: /Dự án|Operational project/i })).toContainText(
    "Project from design handoff",
  );
  await page.setViewportSize({ width: 390, height: 844 });
  expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(390);
  await page.setViewportSize({ width: 768, height: 1024 });
  expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(768);
  const responsePromise = page.waitForResponse(
    (response) =>
      response.request().method() === "POST" &&
      new URL(response.url()).pathname === `/api/opportunities/${opportunityId}/design-project`,
  );
  await form.getByTestId("opportunity-design-submit").click();
  const designResponse = await responsePromise;
  expect(designResponse.status()).toBe(200);
  const design = (await designResponse.json()) as {
    designProject: { id: number; operationalProjectId: number; contractId: number | null };
  };
  expect(design.designProject.contractId).toBeNull();
  await page.goto(`${baseURL}/admin/operational-projects/${createdProject.id}`, {
    waitUntil: "networkidle",
  });
  await expect(page.getByRole("heading", { name: new RegExp(customProjectCode) })).toBeVisible();
  await page.getByRole("button", { name: /^(Sửa|Edit)$/i }).click();
  await expect(page.getByRole("dialog").getByTestId("operational-project-code")).toHaveCount(0);
  const managerHeaders = { Authorization: `Bearer ${token}` };
  await hardDeleteBusinessRoot(api, managerHeaders, `/api/opportunities/${opportunityId}`);
  await hardDeleteBusinessRoot(
    api,
    managerHeaders,
    `/api/operational-projects/${design.designProject.operationalProjectId}`,
  );
  await hardDeleteBusinessRoot(api, managerHeaders, `/api/customers/${customerId}`);
});

test("Opportunity create and edit forms expose customer-scoped project linking", async ({
  api,
  page,
  loginAs,
  loginInBrowserAs,
  baseURL,
}) => {
  test.slow();
  const token = await loginAs(TEST_USERS.salesManager);
  const customerId = await createCustomer(api, token);
  const client = authed(api, token);
  const projectName = `Project picker ${Math.random().toString(36).slice(2, 8)}`;
  const projectResponse = await client.post("/api/operational-projects", {
    projectManagerUserId: client.me,
    name: projectName,
    customerId,
  });
  expect(projectResponse.status()).toBe(201);
  const projectId = ((await projectResponse.json()) as { id: number }).id;
  const opportunityId = await createOpportunity(api, token, customerId);
  await loginInBrowserAs(page, TEST_USERS.salesManager);
  await page.goto(`${baseURL}/admin/opportunities`, { waitUntil: "networkidle" });

  await page
    .getByRole("button", { name: /Tạo cơ hội|New opportunity/i })
    .first()
    .click();
  const createDialog = page.getByRole("dialog");
  await createDialog.getByRole("combobox").first().click();
  const customerResponse = await client.get(`/api/customers/${customerId}`);
  const customerName = ((await customerResponse.json()) as { name: string }).name;
  await page.getByRole("option", { name: customerName }).click();
  await createDialog.getByRole("combobox", { name: /Dự án|Operational project/i }).click();
  await page.getByRole("option", { name: new RegExp(projectName) }).click();
  await createDialog.getByRole("button", { name: /Huỷ|Hủy|Cancel/i }).click();

  await page.goto(`${baseURL}/admin/opportunities/${opportunityId}`, { waitUntil: "networkidle" });
  const editDialog = page.getByTestId("opportunity-detail-dialog");
  await expect(editDialog.getByTestId("opportunity-link-project")).toBeVisible();
  await expect(editDialog.getByTestId("opportunity-create-operational-project")).toBeVisible();
  await editDialog.getByTestId("opportunity-link-project").click();
  await editDialog.getByRole("combobox", { name: /Dự án|Operational project/i }).click();
  await page.getByRole("option", { name: new RegExp(projectName) }).click();
  const updateResponse = page.waitForResponse(
    (response) =>
      response.request().method() === "PUT" &&
      new URL(response.url()).pathname === `/api/opportunities/${opportunityId}`,
  );
  await editDialog.getByRole("button", { name: /Lưu|Save/i }).click();
  expect((await updateResponse).status()).toBe(200);
  await expect(editDialog).toContainText(projectName);
  const linked = (await (await client.get(`/api/opportunities/${opportunityId}`)).json()) as {
    operationalProjectId: number;
  };
  expect(linked.operationalProjectId).toBe(projectId);

  const headers = { Authorization: `Bearer ${token}` };
  await hardDeleteBusinessRoot(api, headers, `/api/opportunities/${opportunityId}`);
  await hardDeleteBusinessRoot(api, headers, `/api/operational-projects/${projectId}`);
  await hardDeleteBusinessRoot(api, headers, `/api/customers/${customerId}`);
});

test("Sales creates an operational project from Opportunity detail and confirms its link", async ({
  api,
  page,
  loginAs,
  loginInBrowserAs,
  baseURL,
}) => {
  test.slow();
  const token = await loginAs(TEST_USERS.salesManager);
  const customerId = await createCustomer(api, token);
  const opportunityId = await createOpportunity(api, token, customerId);
  const projectName = `Project from opportunity ${Math.random().toString(36).slice(2, 8)}`;
  await loginInBrowserAs(page, TEST_USERS.salesManager);
  await page.goto(`${baseURL}/admin/opportunities/${opportunityId}`, { waitUntil: "networkidle" });
  const detail = page.getByTestId("opportunity-detail-dialog");
  await detail.getByTestId("opportunity-create-operational-project").click();
  await expect(page).toHaveURL(/\/admin\/operational-projects\?create=1/);
  const projectDialog = page.getByRole("dialog");
  await expect(projectDialog).toBeVisible();
  await projectDialog.getByLabel(/Tên dự án|Project name/i).fill(projectName);
  await fillProjectSite(page, projectDialog);
  await expect(projectDialog.getByTestId("operational-project-code")).toHaveValue(
    /^[A-Za-z0-9][A-Za-z0-9_-]{1,39}$/,
  );
  await projectDialog.getByRole("button", { name: /Lưu|Save/i }).click();
  // The create form saves the project and then routes back through the
  // opportunity, so allow for the server round trip on a loaded runner.
  await expect(page).toHaveURL(
    new RegExp(`/admin/opportunities/${opportunityId}\\?edit=1&projectId=\\d+`),
    { timeout: 15_000 },
  );
  await expect(detail.getByRole("combobox", { name: /Dự án|Operational project/i })).toContainText(
    projectName,
  );
  await page.setViewportSize({ width: 390, height: 844 });
  expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(390);
  const responsePromise = page.waitForResponse(
    (response) =>
      response.request().method() === "PUT" &&
      new URL(response.url()).pathname === `/api/opportunities/${opportunityId}`,
  );
  await detail.getByRole("button", { name: /Lưu|Save/i }).click();
  expect((await responsePromise).status()).toBe(200);
  await expect(page).toHaveURL(new RegExp(`/admin/opportunities/${opportunityId}$`));
  await expect(detail).toContainText(projectName);
  const client = authed(api, token);
  const linked = (await (await client.get(`/api/opportunities/${opportunityId}`)).json()) as {
    operationalProjectId: number;
  };
  expect(linked.operationalProjectId).toBeGreaterThan(0);
  const project = (await (
    await client.get(`/api/operational-projects/${linked.operationalProjectId}`)
  ).json()) as {
    customerId: number;
  };
  expect(project.customerId).toBe(customerId);
  const headers = { Authorization: `Bearer ${token}` };
  await hardDeleteBusinessRoot(api, headers, `/api/opportunities/${opportunityId}`);
  await hardDeleteBusinessRoot(
    api,
    headers,
    `/api/operational-projects/${linked.operationalProjectId}`,
  );
  await hardDeleteBusinessRoot(api, headers, `/api/customers/${customerId}`);
});

test("Opportunity actions follow the sequential and terminal UI contract", async ({
  api,
  page,
  loginAs,
  loginInBrowserAs,
  baseURL,
}) => {
  const token = await loginAs(TEST_USERS.salesManager);
  const customerId = await createCustomer(api, token);
  const opportunityId = await createOpportunity(api, token, customerId);
  const client = authed(api, token);
  const contractSignedAction = page.getByRole("button", {
    name: /Xác nhận ký hợp đồng|Confirm contract signed/i,
  });

  await loginInBrowserAs(page, TEST_USERS.salesManager);
  await page.goto(`${baseURL}/admin/opportunities/${opportunityId}`, { waitUntil: "networkidle" });
  await expect(contractSignedAction).toHaveCount(0);

  passGate1(opportunityId);
  for (const targetStage of ["Qualification", "Proposal", "Negotiation"]) {
    const response = await client.patch(`/api/opportunities/${opportunityId}/stage`, {
      targetStage,
    });
    expect(response.status(), `move opportunity to ${targetStage}`).toBe(200);
  }
  await page.reload({ waitUntil: "networkidle" });
  await expect(contractSignedAction).toBeVisible();
  await expect(page.getByTestId("opportunity-create-contract")).toBeVisible();

  const lost = await client.patch(`/api/opportunities/${opportunityId}/stage`, {
    targetStage: "Lost",
    lostReasonCode: "price",
    lostNote: "E2E: kết thúc cơ hội để xác minh chế độ chỉ đọc.",
  });
  expect(lost.status()).toBe(200);
  const terminalDetail = await client.get(`/api/opportunities/${opportunityId}`);
  const opportunityName = ((await terminalDetail.json()) as { name: string }).name;

  await page.goto(`${baseURL}/admin/opportunities`, { waitUntil: "networkidle" });
  await page.getByLabel(/Tìm kiếm|Search/i).fill(opportunityName);
  const desktopRow = page.getByRole("row").filter({ hasText: opportunityName });
  await expect(desktopRow).toBeVisible();
  await expect(desktopRow.getByRole("button", { name: /^Sửa$|^Edit$/i })).toHaveCount(0);
  await page.goto(`${baseURL}/admin/opportunities/${opportunityId}`, { waitUntil: "networkidle" });
  const closedDetail = page.getByTestId("opportunity-detail-dialog");
  await expect(closedDetail.getByTestId("opportunity-link-project")).toHaveCount(0);
  await expect(closedDetail.getByTestId("opportunity-create-operational-project")).toHaveCount(0);

  await page.setViewportSize({ width: 390, height: 844 });
  await page.goto(`${baseURL}/admin/opportunities`, { waitUntil: "networkidle" });
  await page.reload({ waitUntil: "networkidle" });
  await page.getByLabel(/Tìm kiếm|Search/i).fill(opportunityName);
  const mobileCard = page.getByTestId(`opportunity-card-${opportunityId}`);
  await expect(mobileCard).toBeVisible({ timeout: 10_000 });
  await expect(mobileCard).toContainText(opportunityName);
  await expect(mobileCard.getByRole("button", { name: /^Sửa$|^Edit$/i })).toHaveCount(0);
  await page.goto(`${baseURL}/admin/opportunities/${opportunityId}/design-project/new`, {
    waitUntil: "networkidle",
  });
  await expect(page.getByTestId("opportunity-design-form").getByRole("alert")).toContainText(
    /Cơ hội đã đánh dấu Thua|lost opportunity/i,
  );
  await expect(page.getByTestId("opportunity-design-submit")).toBeDisabled();

  const headers = { Authorization: `Bearer ${token}` };
  await hardDeleteBusinessRoot(api, headers, `/api/opportunities/${opportunityId}`);
  await hardDeleteBusinessRoot(api, headers, `/api/customers/${customerId}`);
});

/**
 * Saving an incomplete opportunity names each missing required field under the
 * field itself and moves focus there, instead of one sentence that also listed
 * fields with defaults (value, probability).
 */
test("opportunity form points at each missing field and saves once they are filled", async ({
  page,
  api,
  loginAs,
  loginInBrowserAs,
}) => {
  const headers = { Authorization: `Bearer ${await loginAs(TEST_USERS.salesManager)}` };
  const unique = Date.now().toString();
  const taxId = `08${unique.slice(-8)}`;
  const customer = await api.post("/api/customers", {
    headers,
    data: {
      ownerUserId: actorId(headers),
      type: "Company",
      name: `Công ty Thép Phú Mỹ ${unique}`,
      taxId,
      sourceCode: "marketing",
      primaryContact: { fullName: "Anh Quân", phone: `09${unique.slice(-8)}`, isPrimary: true },
    },
  });
  expect(customer.status(), await customer.text()).toBe(201);
  const customerId = (await customer.json()).id as number;
  let opportunityId = 0;
  try {
    await loginInBrowserAs(page, TEST_USERS.salesManager);
    await page.goto("/admin/opportunities", { waitUntil: "networkidle" });
    await page.getByRole("button", { name: /Tạo Cơ hội mới|New opportunity/i }).click();
    const dialog = page.getByRole("dialog");
    let posts = 0;
    page.on("request", (request) => {
      if (request.method() === "POST" && new URL(request.url()).pathname === "/api/opportunities")
        posts++;
    });

    await dialog.getByRole("button", { name: /Tạo Cơ hội mới|New opportunity/i }).click();
    const name = dialog.locator("#opportunity-create-name");
    await expect(name).toBeFocused();
    await expect(name).toHaveAttribute("aria-invalid", "true");
    await expect(dialog.getByText(/Nhập tên cơ hội/)).toBeVisible();
    await expect(dialog.getByText(/Chọn khách hàng của cơ hội/)).toBeVisible();
    // Value and probability have defaults and are not reported as missing.
    await expect(dialog.getByText(/giá trị và xác suất/)).toHaveCount(0);
    expect(posts).toBe(0);

    await name.fill(`Nhà xưởng thép Phú Mỹ ${unique}`);
    await pickFirstPerson(page, dialog.getByRole("combobox", { name: /Sales phụ trách/ }));
    await expect(dialog.getByText(/Nhập tên cơ hội/)).toHaveCount(0);
    await dialog
      .getByRole("combobox")
      .filter({ hasText: /Chọn khách hàng/ })
      .click();
    await page.locator("[cmdk-input]").fill(taxId);
    await page.getByRole("option").filter({ hasText: taxId }).click();
    await expect(dialog.getByText(/Chọn khách hàng của cơ hội/)).toHaveCount(0);

    const created = page.waitForResponse(
      (response) =>
        response.request().method() === "POST" &&
        new URL(response.url()).pathname === "/api/opportunities",
    );
    await dialog.getByRole("button", { name: /Tạo Cơ hội mới|New opportunity/i }).click();
    const response = await created;
    expect(response.status(), await response.text()).toBe(201);
    opportunityId = (await response.json()).id as number;
  } finally {
    if (opportunityId)
      await hardDeleteBusinessRoot(api, headers, `/api/opportunities/${opportunityId}`);
    await hardDeleteBusinessRoot(api, headers, `/api/customers/${customerId}`);
  }
});

test("lead form names exactly the required fields still empty", async ({
  page,
  loginInBrowserAs,
}) => {
  await loginInBrowserAs(page, TEST_USERS.salesManager);
  await page.goto("/admin/leads", { waitUntil: "networkidle" });
  await page
    .getByRole("button", { name: /Tạo Lead mới|New lead/i })
    .first()
    .click();
  const dialog = page.getByRole("dialog");
  await dialog
    .getByRole("button", { name: /Lưu|Save|Tạo/i })
    .last()
    .click();
  // Segment has a default, so only the name and source are listed.
  await expect(dialog.getByRole("alert")).toHaveText(/Còn thiếu: Tên liên hệ, Nguồn\./);
});

test("approving Cổng 1 asks for confirmation with the approve label, never Delete", async ({
  api,
  page,
  loginAs,
  loginInBrowserAs,
  baseURL,
}) => {
  const saleToken = await loginAs(TEST_USERS.sale);
  const customerId = await createCustomer(api, saleToken);
  const opportunityId = await createOpportunity(api, saleToken, customerId);
  await loginInBrowserAs(page, TEST_USERS.salesManager);
  if (page.url() === "about:blank")
    await page.goto(`${baseURL}/`, { waitUntil: "domcontentloaded" });
  await page.evaluate(() => localStorage.setItem("nicon_lang", "en"));

  const confirmLabel = async (chain: string[]) => {
    pendGate1(opportunityId, chain);
    await page.goto(`${baseURL}/admin/opportunities/${opportunityId}`, {
      waitUntil: "networkidle",
    });
    await page.getByRole("tab", { name: /Assessment \(gate 1\)/ }).click();
    await page.getByTestId("opportunity-assessment-approve").click();
    const dialog = page.getByRole("alertdialog");
    await expect(dialog.getByRole("button", { name: /Delete/ })).toHaveCount(0);
    return dialog;
  };

  const middle = await confirmLabel([
    TEST_USERS.salesManager.phoneNumber,
    TEST_USERS.bgd.phoneNumber,
  ]);
  await expect(middle.getByRole("button", { name: "Approve", exact: true })).toBeVisible();
  await middle.getByRole("button", { name: /Cancel/ }).click();

  const last = await confirmLabel([TEST_USERS.salesManager.phoneNumber]);
  await expect(last.getByRole("button", { name: "Go ahead", exact: true })).toBeVisible();
  await last.getByRole("button", { name: /Cancel/ }).click();

  await deleteOpportunity(api, saleToken, opportunityId);
});
