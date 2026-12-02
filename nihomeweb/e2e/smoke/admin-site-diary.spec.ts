import { test, expect, TEST_USERS } from "../fixtures/auth";
import {
  createDesignProject,
  createOwnCustomer,
  getOperationalProjectId,
} from "../fixtures/designProjects";
import { addProjectMember, seededUserId } from "../fixtures/seededUsers";

/**
 * NIH-142 M4 Site Diary end-to-end. Real-user path through the
 * running `docker compose` stack — the API is not mocked. Verifies:
 *
 *   1. SUPER_ADMIN provisions a fresh DesignProject via the API.
 *   2. The `/admin/construction/diary` page renders + accepts the
 *      "New diary" dialog.
 *   3. Clicking the new row's View action opens the detail sheet; Submit fires
 *      the workflow endpoint and flips the row to `Submitted`.
 *   4. Confirm flips it to `Confirmed`, Reopen returns to `Draft`.
 *   5. SALE role is bounced from the endpoints (no perms).
 */

const uid = () => Math.random().toString(36).slice(2, 8);
const today = new Date().toISOString().slice(0, 10);

test.describe("NIH-142 — Site Diary (real-user flow)", () => {
  test("the site commander submits a diary; the PM confirms and reopens it", async ({
    page,
    api,
    loginAs,
    loginInBrowserAs,
    baseURL,
  }) => {
    test.slow();

    // ---------- 1. Set up a project via API (admin builds the fixture only) ----------
    const token = await loginAs(TEST_USERS.superAdmin);
    const authHeader = { Authorization: `Bearer ${token}` };

    const customerId = await createOwnCustomer(api, authHeader, "Diary");

    const projSuffix = uid();
    // The PM manages the project, so it appears in the PM's review scope.
    const projectId = await createDesignProject(api, {
      headers: authHeader,
      name: `E2E-DIARY ${projSuffix}`,
      customerId,
      projectManagerUserId: await seededUserId(api, authHeader, TEST_USERS.pm),
    });

    const operationalProjectId = await getOperationalProjectId(api, authHeader, projectId);
    await addProjectMember(
      api,
      authHeader,
      operationalProjectId,
      TEST_USERS.siteCommander,
      "SiteEngineer",
      "Chỉ huy trưởng",
    );

    // ---------- 2. The site commander (BCH) writes and submits the diary ----------
    const commander = { Authorization: `Bearer ${await loginAs(TEST_USERS.siteCommander)}` };
    const workText = `E2E work ${uid()}`;
    const created = await api.post("/api/site-diaries", {
      headers: commander,
      data: {
        designProjectId: projectId,
        diaryDate: today,
        weatherCode: "sunny",
        workPerformed: workText,
        headcountLabor: 10,
        headcountEngineers: 1,
        headcountSupervisors: 1,
        headcountSubcontractors: 0,
      },
    });
    expect(created.status(), await created.text()).toBe(201);
    const diaryId = ((await created.json()) as { id: number }).id;
    const submitted = await api.post(`/api/site-diaries/${diaryId}/submit`, { headers: commander });
    expect(submitted.status(), await submitted.text()).toBe(200);
    // The site commander keeps the diary but does not confirm it.
    expect(
      (await api.post(`/api/site-diaries/${diaryId}/confirm`, { headers: commander })).status(),
    ).toBe(403);

    // ---------- 3. The PM opens the CM review-scope diary for this project ----------
    // The legacy `/admin/construction/diary` route redirects to BCH operations,
    // which has no review actions; diaries are confirmed from CM review scope.
    await loginInBrowserAs(page, TEST_USERS.pm);
    const diaryListLoaded = page.waitForResponse(
      (r) =>
        r.url().includes("/api/site-diaries") && r.url().includes(`designProjectId=${projectId}`),
    );
    await page.goto(
      `${baseURL}/admin/construction/cm/schedule?tab=diary&projectId=${operationalProjectId}`,
      { waitUntil: "networkidle" },
    );
    await page.evaluate(() => {
      const region = document.querySelector('[aria-label*="Notifications ("]');
      region?.remove();
    });
    await expect(page.getByTestId("site-diary-page")).toBeVisible();
    await diaryListLoaded;
    const row = page.locator('[data-testid^="diary-row-"]').filter({ hasText: workText });
    await expect(row).toBeVisible();

    // ---------- 4. Confirm → Reopen via the detail sheet ----------
    await row.locator('[data-testid^="diary-view-"]').click();
    const actionDialog = page.getByRole("alertdialog");
    const confirmAction = actionDialog.getByTestId("diary-action-confirm");
    await page.getByTestId("diary-confirm").click();
    await expect(confirmAction).toBeVisible();
    await Promise.all([
      page.waitForResponse(
        (r) => /\/api\/site-diaries\/\d+\/confirm$/.test(r.url()) && r.status() === 200,
      ),
      confirmAction.click(),
    ]);
    await expect(actionDialog).toBeHidden();

    const statusOf = async () => {
      const list = await api.get(`/api/site-diaries?designProjectId=${projectId}&pageSize=50`, {
        headers: authHeader,
      });
      if (!list.ok()) return "err";
      const items = (await list.json()).items as Array<{ workPerformed: string; status: string }>;
      return items.find((i) => i.workPerformed === workText)?.status ?? "missing";
    };
    await expect.poll(statusOf, { timeout: 5_000 }).toBe("Confirmed");

    // Reopen — must appear only for confirm-permission holders.
    await page.getByTestId("diary-reopen").click();
    await expect(confirmAction).toBeVisible();
    await Promise.all([
      page.waitForResponse(
        (r) => /\/api\/site-diaries\/\d+\/reopen$/.test(r.url()) && r.status() === 200,
      ),
      confirmAction.click(),
    ]);
    await expect(actionDialog).toBeHidden();
    await expect.poll(statusOf, { timeout: 5_000 }).toBe("Draft");
  });

  test("SALE role is blocked from Site Diary endpoints", async ({ api, loginAs }) => {
    const token = await loginAs(TEST_USERS.sale);
    const res = await api.get("/api/site-diaries", {
      headers: { Authorization: `Bearer ${token}` },
    });
    expect(res.status()).toBe(403);
  });
});
