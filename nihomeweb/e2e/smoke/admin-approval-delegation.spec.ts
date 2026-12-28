import { expect, loginToken, test, TEST_USERS } from "../fixtures/auth";
import { seedMaterialRequestSiteManager, setProcurementLimit } from "../fixtures/resourceApproval";
import { execSql } from "../fixtures/db";

// The PM decides the request, so each test sets limit A above it and puts the old value back.
let previousLimit: number | null | undefined;
test.afterEach(async ({ api }) => {
  if (previousLimit !== undefined) await setProcurementLimit(api, previousLimit);
  previousLimit = undefined;
});

test("complaint handlers are selectable when no candidate can approve", async ({
  page,
  loginInBrowserAs,
}) => {
  await page.addInitScript(() => localStorage.setItem("nicon_lang", "vi"));
  await loginInBrowserAs(page, TEST_USERS.pm);
  await page.route("**/approval-delegations/candidates*", (route) =>
    route.fulfill({
      json: [{ id: 42, name: "Ngô Văn Hải", canApprove: false, canHandleComplaints: true }],
    }),
  );
  await page.goto("/admin/approval-delegations");
  await expect(page.getByRole("checkbox", { name: "Tất cả loại phiếu" })).not.toBeChecked();
  await page.getByRole("checkbox", { name: "Xử lý phiếu khiếu nại, bảo hành" }).check();
  await page.getByTestId("delegation-delegate").click();
  await expect(page.getByRole("option", { name: /Ngô Văn Hải/ })).toBeVisible();
});

// Ủy quyền duyệt: the project PM hands approvals to a second PM for today, Cung ứng sends a material
// request, and the second PM approves it. The page and the history then read "duyệt thay".
test("a delegate approves a material request for the away PM and the history says duyệt thay", async ({
  page,
  api,
  loginInBrowserAs,
}) => {
  const auth = (token: string) => ({ Authorization: `Bearer ${token}` });
  const pmToken = await loginToken(api, TEST_USERS.pm);

  // Revoke what an earlier run left running, so today's new delegation does not overlap.
  const listed = await (
    await api.get("/api/approval-delegations", { headers: auth(pmToken) })
  ).json();
  for (const item of listed.items as { id: number; canRevoke: boolean; delegatorName: string }[]) {
    if (item.canRevoke)
      await api.post(`/api/approval-delegations/${item.id}/revoke`, { headers: auth(pmToken) });
  }

  // A project of this PM with an approved BOQ line, where the Cung ứng account is a member.
  const [projectId, lineId, procurementId] = execSql(
    `SET NOCOUNT ON;
     SELECT TOP 1 CONCAT(p.Id, ',', l.Id, ',', u.Id)
     FROM operational_projects p
     JOIN project_boq_revisions r ON r.OperationalProjectId = p.Id AND r.Status = N'Approved'
     JOIN project_boq_lines l ON l.ProjectBoqRevisionId = r.Id
     JOIN operational_project_members m ON m.OperationalProjectId = p.Id AND m.EndedAt IS NULL
     JOIN users u ON u.Id = m.UserId AND u.PhoneNumber = N'${TEST_USERS.procurement.phoneNumber}'
     WHERE p.ProjectManagerUserId = (SELECT Id FROM users WHERE PhoneNumber = N'${TEST_USERS.pm.phoneNumber}')
     ORDER BY l.ApprovedQuantity DESC`,
  )
    .trim()
    .split(",")
    .map(Number);
  expect(projectId, "a seeded project of the PM with an approved BOQ").toBeGreaterThan(0);

  const [pmId, siteManagerId] = execSql(
    `SET NOCOUNT ON;
     SELECT CONCAT(p.ProjectManagerUserId, ',', u.Id)
     FROM operational_projects p CROSS JOIN users u
     WHERE p.Id = ${projectId} AND u.PhoneNumber = N'${TEST_USERS.siteCommander.phoneNumber}';`,
  )
    .trim()
    .split(",")
    .map(Number);
  seedMaterialRequestSiteManager(projectId, siteManagerId, pmId);

  await page.addInitScript(() => localStorage.setItem("nicon_lang", "vi"));
  await loginInBrowserAs(page, TEST_USERS.pm);
  await page.goto("/admin/approval-delegations");
  await page.getByTestId("delegation-delegate").click();
  await page.getByRole("option", { name: /Trương Đức Minh/ }).click();
  const reason = `Nghỉ phép một ngày ${Date.now()}`;
  await page.getByLabel("Lý do").fill(reason);
  await page.getByRole("button", { name: "Tạo ủy quyền" }).click();
  const delegation = page.getByRole("listitem").filter({ hasText: reason });
  await expect(delegation.getByText("Trương Đức Minh duyệt thay Ngô Tuấn Kiệt")).toBeVisible();

  previousLimit = await setProcurementLimit(api, 1_000_000_000);
  const procurementToken = await loginToken(api, TEST_USERS.procurement);
  const base = `/api/operational-projects/${projectId}/procurement/material-requests`;
  const created = await api.post(base, {
    headers: { ...auth(procurementToken), "Idempotency-Key": crypto.randomUUID() },
    data: {
      responsibleSiteUserId: procurementId,
      assignedProcurementUserId: procurementId,
      requiredAt: new Date(Date.now() + 14 * 86_400_000).toISOString(),
      lines: [{ projectBoqLineId: lineId, requestedQuantity: 0.01 }],
    },
  });
  expect(created.status(), await created.text()).toBe(201);
  const draft = await created.json();
  const submitted = await api.post(`${base}/${draft.id}/submit`, {
    headers: { ...auth(procurementToken), "Idempotency-Key": crypto.randomUUID() },
    data: { rowVersion: draft.rowVersion, approverUserIds: [siteManagerId, pmId] },
  });
  expect(submitted.status(), await submitted.text()).toBe(200);
  const pending = await submitted.json();
  expect(pending.status).toBe("PendingSiteCheck");
  const checker = await loginToken(api, TEST_USERS.siteCommander);
  const checkedAtSite = await api.post(`${base}/${draft.id}/site-check`, {
    headers: { ...auth(checker), "Idempotency-Key": crypto.randomUUID() },
    data: { approved: true, rowVersion: pending.rowVersion },
  });
  expect(checkedAtSite.status(), await checkedAtSite.text()).toBe(200);
  expect((await checkedAtSite.json()).status).toBe("Submitted");

  await page.context().clearCookies();
  await loginInBrowserAs(page, TEST_USERS.pm2);
  await page.goto(`/admin/procurement-control/projects/${projectId}/material-requests/${draft.id}`);
  await expect(page.getByText("Duyệt thay Ngô Tuấn Kiệt")).toBeVisible();
  await page.getByRole("button", { name: "Phê duyệt" }).first().click();
  await page.getByRole("dialog").getByRole("button", { name: "Phê duyệt" }).click();
  await expect(
    page
      .getByRole("region", { name: "Duyệt thay", exact: true })
      .getByText("Trương Đức Minh duyệt thay Ngô Tuấn Kiệt"),
  ).toBeVisible();
});
