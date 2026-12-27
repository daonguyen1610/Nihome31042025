import { test, expect, TEST_USERS } from "../fixtures/auth";
import {
  createDesignProject,
  createOwnCustomer,
  getOperationalProjectId,
} from "../fixtures/designProjects";
import { addProjectMember, seededUserId, endAddedProjectMembers } from "../fixtures/seededUsers";

/**
 * NIH-143 M4 Partial Acceptance — real-user path through the running
 * docker stack. Verifies:
 *
 *   1. An administrator provisions the project and its team (fixture only).
 *   2. The site QA/QC engineer opens /admin/construction/acceptance, creates,
 *      edits and submits the record (NICON approval matrix: Lập = KS QA/QC).
 *   3. QA/QC cannot approve; the head of Thi công (Phòng CM) approves via /approve,
 *      and the PM, who manages the project, deletes it.
 *   4. Reject + Revise increments the revision counter.
 *   5. SALE is blocked from the API.
 */

const uid = () => Math.random().toString(36).slice(2, 8);
const escapeRegExp = (value: string) => value.replace(/[.*+?^${}()|[\]\\]/g, "\\$&");

test.describe("NIH-143 — Partial acceptance (real-user flow)", () => {
  // Team membership grants design view rights; end it so later specs see the seeded roles.
  test.afterEach(endAddedProjectMembers);

  test("QA/QC drafts and submits an acceptance record; the head of Thi công approves it", async ({
    page,
    api,
    loginAs,
    loginInBrowserAs,
    baseURL,
  }) => {
    test.slow();

    // Fixture: an administrator provisions the project, its team and a construction task.
    const adminHeader = { Authorization: `Bearer ${await loginAs(TEST_USERS.superAdmin)}` };
    const customerId = await createOwnCustomer(api, adminHeader, "Acc");

    const projSuffix = uid();
    const pmId = await seededUserId(api, adminHeader, TEST_USERS.pm);
    const qaqcId = await seededUserId(api, adminHeader, TEST_USERS.siteQaQc);
    const projectId = await createDesignProject(api, {
      headers: adminHeader,
      name: `E2E-ACC ${projSuffix}`,
      customerId,
      projectManagerUserId: pmId,
    });
    const operationalProjectId = await getOperationalProjectId(api, adminHeader, projectId);
    await addProjectMember(
      api,
      adminHeader,
      operationalProjectId,
      TEST_USERS.siteQaQc,
      "SiteEngineer",
      "KS QA/QC",
    );
    const authHeader = { Authorization: `Bearer ${await loginAs(TEST_USERS.pm)}` };
    const taskName = `Acceptance task ${uid()}`;
    const taskResponse = await api.post("/api/construction-tasks", {
      headers: authHeader,
      data: {
        designProjectId: projectId,
        name: taskName,
        ownerUserId: qaqcId,
        plannedStart: "2026-08-01",
        plannedEnd: "2026-08-31",
      },
    });
    expect(taskResponse.ok(), await taskResponse.text()).toBeTruthy();
    await loginInBrowserAs(page, TEST_USERS.siteQaQc);
    // The CM/BCH workspaces scope by operational project; deep-link into the
    // created scope instead of relying on which project the shell preselects.
    await Promise.all([
      page.waitForResponse(
        (r) =>
          r.url().includes("/api/acceptance-records") &&
          r.url().includes(`operationalProjectId=${operationalProjectId}`),
      ),
      page.goto(`${baseURL}/admin/construction/acceptance?projectId=${operationalProjectId}`, {
        waitUntil: "networkidle",
      }),
    ]);
    await page.evaluate(() => {
      const region = document.querySelector('[aria-label*="Notifications ("]');
      region?.remove();
    });
    await expect(page.getByTestId("acceptance-page")).toBeVisible();

    await page.getByTestId("acceptance-new").click();
    await page.waitForSelector('[data-testid="acceptance-form-title"]');
    const titleText = `E2E acceptance ${uid()}`;
    await page.getByTestId("acceptance-form-title").fill(titleText);
    await page.getByTestId("acceptance-form-task").getByRole("combobox").click();
    await page.getByRole("option", { name: new RegExp(taskName) }).click();
    await page.getByTestId("acceptance-document-upload").setInputFiles([
      {
        name: "acceptance-report.pdf",
        mimeType: "application/pdf",
        buffer: Buffer.from("%PDF-1.4 acceptance report"),
      },
      {
        name: "acceptance-evidence.pdf",
        mimeType: "application/pdf",
        buffer: Buffer.from("%PDF-1.4 acceptance evidence"),
      },
    ]);
    await expect(page.getByTestId("acceptance-form-documents")).toHaveValue(
      /\/files\/business-documents\/acceptance\/[^\n]+\.pdf\n\/files\/business-documents\/acceptance\/[^\n]+\.pdf/,
    );
    const [documentPath] = (await page.getByTestId("acceptance-form-documents").inputValue()).split(
      "\n",
    );
    const documentFileName = documentPath.split("/").pop()!;
    await expect(
      page.getByTestId(`acceptance-form-document-preview-${documentFileName}`),
    ).toHaveCount(0);
    await Promise.all([
      page.waitForResponse(
        (r) =>
          r.url().endsWith("/api/acceptance-records") &&
          r.request().method() === "POST" &&
          r.status() === 201,
      ),
      page.waitForResponse(
        (r) => r.url().includes("/api/acceptance-records?") && r.request().method() === "GET",
      ),
      page.getByTestId("acceptance-form-save").click(),
    ]);

    const row = page.locator('[data-testid^="acceptance-row-"]').filter({ hasText: titleText });
    await expect(row).toBeVisible();
    await expect(row.locator('[data-testid^="acceptance-row-view-"]')).toBeVisible();
    await expect(row.locator('[data-testid^="acceptance-row-edit-"]')).toBeVisible();
    await expect(row.locator('[data-testid^="acceptance-row-archive-"]')).toBeVisible();
    await row.locator('[data-testid^="acceptance-row-view-"]').click();
    await expect(page.getByText(taskName, { exact: true })).toBeVisible();
    await page.getByTestId("acceptance-document-preview-0").click();
    const blobUrlPattern = new RegExp(`^${escapeRegExp(`blob:${new URL(page.url()).origin}/`)}`);
    const preview = page.getByTestId("acceptance-document-preview-0-pdf");
    await expect(preview).toBeVisible();
    await expect
      .poll(() => preview.evaluate((canvas: HTMLCanvasElement) => canvas.width))
      .toBeGreaterThan(0);
    await expect(
      page
        .getByTestId("acceptance-document-preview-0-dialog")
        .getByRole("link", { name: /tab|thẻ/i }),
    ).toHaveAttribute("href", blobUrlPattern);
    await page.getByTestId("acceptance-document-preview-0-close").click();
    await expect(page.getByTestId("acceptance-document-preview-0-dialog")).toHaveCount(0);

    const updatedTitle = `${titleText} updated`;
    await page.getByTestId("acceptance-edit").click();
    await expect(
      page.getByTestId(`acceptance-form-document-preview-${documentFileName}`),
    ).toBeVisible();
    await page.getByTestId("acceptance-form-title").fill(updatedTitle);
    await Promise.all([
      page.waitForResponse(
        (r) =>
          /\/api\/acceptance-records\/\d+$/.test(r.url()) &&
          r.request().method() === "PUT" &&
          r.status() === 200,
      ),
      page.getByTestId("acceptance-form-save").click(),
    ]);

    // Draft -> Submitted
    await page.getByTestId("acceptance-submit").click();
    await Promise.all([
      page.waitForResponse(
        (r) => /\/api\/acceptance-records\/\d+\/status$/.test(r.url()) && r.status() === 200,
      ),
      page.getByRole("alertdialog").getByTestId("acceptance-action-confirm").click(),
    ]);
    // QA/QC may not approve its own record; the head of Thi công (Phòng CM) does.
    await expect(page.getByTestId("acceptance-approve")).toHaveCount(0);
    await loginInBrowserAs(page, TEST_USERS.cmHead);
    // Approve and reject live in the CM review scope, not on the BCH page.
    await page.goto(
      `${baseURL}/admin/construction/cm/quality?projectId=${operationalProjectId}&tab=acceptance`,
      { waitUntil: "networkidle" },
    );
    await page
      .locator('[data-testid^="acceptance-row-"]')
      .filter({ hasText: updatedTitle })
      .locator('[data-testid^="acceptance-row-view-"]')
      .click();

    // Submitted -> Approved via /approve
    await page.getByTestId("acceptance-approve").click();
    await Promise.all([
      page.waitForResponse(
        (r) => /\/api\/acceptance-records\/\d+\/approve$/.test(r.url()) && r.status() === 200,
      ),
      page.getByRole("alertdialog").getByTestId("acceptance-action-confirm").click(),
    ]);

    await expect
      .poll(
        async () => {
          const list = await api.get(
            `/api/acceptance-records?operationalProjectId=${operationalProjectId}&pageSize=50`,
            { headers: authHeader },
          );
          if (!list.ok()) return { status: "err" };
          const items = (await list.json()).items as Array<{
            title: string;
            status: string;
            revisionCount: number;
          }>;
          const match = items.find((i) => i.title === updatedTitle);
          return match ?? { status: "missing" };
        },
        { timeout: 5_000 },
      )
      .toMatchObject({ status: "Approved" });

    // An approved record is evidence: no plain delete, only the archive with a reason.
    await loginInBrowserAs(page, TEST_USERS.pm);
    await page.goto(`${baseURL}/admin/construction/acceptance?projectId=${operationalProjectId}`, {
      waitUntil: "networkidle",
    });
    const approvedRow = page
      .locator('[data-testid^="acceptance-row-"]')
      .filter({ hasText: updatedTitle });
    await approvedRow.locator('[data-testid^="acceptance-row-view-"]').first().waitFor();
    const approvedId = Number(
      (await approvedRow.first().getAttribute("data-testid"))?.replace("acceptance-row-", ""),
    );
    const refused = await api.delete(`/api/acceptance-records/${approvedId}`, {
      headers: authHeader,
    });
    expect(refused.status()).toBe(403);
    await approvedRow.locator('[data-testid^="acceptance-row-archive-"]').click();
    await page.locator("#record-archive-reason").fill("Lập nhầm đợt nghiệm thu");
    await page.getByTestId("record-archive-confirm").click();
    await expect(approvedRow).toHaveCount(0);
    await page.getByTestId("record-archived-view").click();
    await expect(approvedRow).toContainText("Lập nhầm đợt nghiệm thu");
    await expect(approvedRow.getByText("Đã lưu trữ", { exact: true })).toHaveCount(1);
    await approvedRow.locator('[data-testid^="acceptance-row-view-"]').click();
    await expect(page.getByRole("dialog").getByText("Đã lưu trữ", { exact: true })).toHaveCount(1);
    await page.getByTestId("record-restore").click();
    await page.getByTestId("record-restore-confirm").click();
    await expect(approvedRow).toHaveCount(0);
    await page.getByTestId("record-active-view").click();
    await expect(approvedRow).toBeVisible();
  });

  test("Reject then revise bumps revisionCount", async ({ api, loginAs }) => {
    const adminHeader = { Authorization: `Bearer ${await loginAs(TEST_USERS.superAdmin)}` };
    const customerId = await createOwnCustomer(api, adminHeader, "AC");
    const pmId = await seededUserId(api, adminHeader, TEST_USERS.pm);
    const qaqcId = await seededUserId(api, adminHeader, TEST_USERS.siteQaQc);
    const projectId = await createDesignProject(api, {
      headers: adminHeader,
      name: `E2E-ACC-REV ${uid()}`,
      customerId,
      projectManagerUserId: pmId,
    });
    const operationalProjectId = await getOperationalProjectId(api, adminHeader, projectId);
    await addProjectMember(
      api,
      adminHeader,
      operationalProjectId,
      TEST_USERS.siteQaQc,
      "SiteEngineer",
      "KS QA/QC",
    );
    // QA/QC acts on acceptance for the work it owns: the PM creates the task for it.
    const pm = { Authorization: `Bearer ${await loginAs(TEST_USERS.pm)}` };
    const task = await api.post("/api/construction-tasks", {
      headers: pm,
      data: {
        designProjectId: projectId,
        name: `Task ${uid()}`,
        ownerUserId: qaqcId,
        plannedStart: "2026-08-01",
        plannedEnd: "2026-08-31",
      },
    });
    expect(task.status(), await task.text()).toBe(201);
    const taskId = (await task.json()).id as number;
    const qaqc = { Authorization: `Bearer ${await loginAs(TEST_USERS.siteQaQc)}` };
    const cmHead = { Authorization: `Bearer ${await loginAs(TEST_USERS.cmHead)}` };

    // QA/QC drafts and submits; the head of Thi công rejects with a reason; QA/QC revises.
    const create = await api.post("/api/acceptance-records", {
      headers: qaqc,
      data: {
        designProjectId: projectId,
        constructionTaskId: taskId,
        title: `Rev ${uid()}`,
        acceptanceDate: "2026-06-15",
      },
    });
    expect(create.status(), await create.text()).toBe(201);
    const id = (await create.json()).id as number;

    const submitted = await api.post(`/api/acceptance-records/${id}/status`, {
      headers: qaqc,
      data: { status: "Submitted" },
    });
    expect(submitted.status(), await submitted.text()).toBe(200);
    const rejected = await api.post(`/api/acceptance-records/${id}/reject`, {
      headers: cmHead,
      data: { status: "Rejected", resolutionNote: "fix" },
    });
    expect(rejected.status(), await rejected.text()).toBe(200);
    expect((await rejected.json()).status).toBe("Rejected");
    const revised = await api.post(`/api/acceptance-records/${id}/status`, {
      headers: qaqc,
      data: { status: "Draft" },
    });
    expect(revised.ok()).toBeTruthy();
    expect((await revised.json()).revisionCount).toBe(1);
  });

  test("SALE role is blocked from acceptance endpoints", async ({ api, loginAs }) => {
    const token = await loginAs(TEST_USERS.sale);
    const res = await api.get("/api/acceptance-records", {
      headers: { Authorization: `Bearer ${token}` },
    });
    expect(res.status()).toBe(403);
  });
});
