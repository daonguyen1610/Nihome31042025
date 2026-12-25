import { test, expect, TEST_USERS } from "../fixtures/auth";
import {
  createDesignProject,
  createOwnCustomer,
  getOperationalProjectId,
} from "../fixtures/designProjects";
import { addProjectMember, seededUserId, endAddedProjectMembers } from "../fixtures/seededUsers";
import { attachSiteHandover } from "../fixtures/siteHandover";

/**
 * NIH-142 M4 Site Diary end-to-end. Real-user path through the
 * running `docker compose` stack — the API is not mocked. Verifies:
 *
 *   1. An administrator provisions the project, with the PM as its manager and the
 *      site commander on its team (fixture only).
 *   2. The site commander opens the BCH diary page, creates a diary in the
 *      "New diary" dialog and submits it from the detail sheet. The BCH page has
 *      no review actions and the commander cannot confirm through the API.
 *   3. The PM confirms it, archives and restores it, then reopens it to Draft.
 *   4. SALE role is blocked from the endpoints.
 */

const uid = () => Math.random().toString(36).slice(2, 8);

test.describe("NIH-142 — Site Diary (real-user flow)", () => {
  // Team membership grants design view rights; end it so later specs see the seeded roles.
  test.afterEach(endAddedProjectMembers);

  test("the PM confirms, archives, restores and reopens a submitted diary", async ({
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
    // The diary opens once BB-04 is attached to the start conditions.
    await attachSiteHandover(api, authHeader, operationalProjectId);
    await addProjectMember(
      api,
      authHeader,
      operationalProjectId,
      TEST_USERS.siteCommander,
      "SiteEngineer",
      "Chỉ huy trưởng",
    );

    // ---------- 2. The site commander (BCH) writes and submits the diary in the browser ----------
    await page.addInitScript(() => localStorage.setItem("nicon_lang", "vi"));
    await loginInBrowserAs(page, TEST_USERS.siteCommander);
    await page.goto(
      `${baseURL}/admin/construction/bch/operations?tab=diary&projectId=${operationalProjectId}`,
      { waitUntil: "networkidle" },
    );
    await page.evaluate(() => {
      const region = document.querySelector('[aria-label*="Notifications ("]');
      region?.remove();
    });
    await expect(page.getByTestId("site-diary-page")).toBeVisible();
    await page.getByTestId("diary-new").click();
    await page.waitForSelector('[data-testid="diary-new-work"]');
    const workText = `E2E work ${uid()}`;
    await page.getByTestId("diary-new-work").fill(workText);
    const [createdResponse] = await Promise.all([
      page.waitForResponse(
        (r) =>
          r.url().endsWith("/api/site-diaries") &&
          r.request().method() === "POST" &&
          r.status() === 201,
      ),
      // Not forced: the dialog animates in, so a forced click can fire at the
      // pre-animation coordinates, miss the button and time the POST out.
      page.getByTestId("diary-new-save").click(),
    ]);
    const diaryId = ((await createdResponse.json()) as { id: number }).id;
    const commanderRow = page.locator('[data-testid^="diary-row-"]').filter({ hasText: workText });
    await expect(commanderRow).toBeVisible();
    await commanderRow.locator('[data-testid^="diary-view-"]').click();
    await page.getByTestId("diary-submit").click();
    await Promise.all([
      page.waitForResponse(
        (r) => /\/api\/site-diaries\/\d+\/submit$/.test(r.url()) && r.status() === 200,
      ),
      page.getByRole("alertdialog").getByTestId("diary-action-confirm").click(),
    ]);
    // The BCH page has no review actions.
    await expect(page.getByTestId("diary-confirm")).toHaveCount(0);
    await expect(page.getByText("cần thêm quyền xác nhận nhật ký")).toBeVisible();
    await expect(page.getByTestId("diary-detail-archive")).toHaveCount(0);
    const commander = { Authorization: `Bearer ${await loginAs(TEST_USERS.siteCommander)}` };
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
        r.url().includes("/api/site-diaries") &&
        r.url().includes(`operationalProjectId=${operationalProjectId}`),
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

    // Confirm from the detail sheet.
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
      const list = await api.get(
        `/api/site-diaries?operationalProjectId=${operationalProjectId}&pageSize=50`,
        {
          headers: authHeader,
        },
      );
      if (!list.ok()) return "err";
      const items = (await list.json()).items as Array<{ workPerformed: string; status: string }>;
      return items.find((i) => i.workPerformed === workText)?.status ?? "missing";
    };
    await expect.poll(statusOf, { timeout: 5_000 }).toBe("Confirmed");

    // Archive the confirmed diary and check the read-only archived view.
    await page.getByTestId("diary-detail-archive").click();
    const archiveDialog = page.getByRole("dialog").filter({
      has: page.getByTestId("diary-archive-confirm"),
    });
    const archiveConfirm = archiveDialog.getByTestId("diary-archive-confirm");
    await expect(archiveConfirm).toBeDisabled();
    const reason = "E2E archive and restore";
    await archiveDialog.locator("#diary-archive-reason").fill(reason);
    await archiveConfirm.click();
    await expect(archiveDialog).toBeHidden();
    await expect(row).toHaveCount(0);

    await page.getByTestId("diary-archived-view").click();
    await expect(row).toContainText(reason);
    await row.getByTestId(`diary-view-${diaryId}`).click();
    await expect(page.getByTestId("diary-reopen")).toHaveCount(0);
    await page.getByTestId("diary-restore").click();
    await confirmAction.click();
    await expect(row).toHaveCount(0);
    await expect.poll(statusOf, { timeout: 5_000 }).toBe("Confirmed");

    // Reopen the restored diary to Draft.
    await page.getByTestId("diary-active-view").click();
    await row.getByTestId(`diary-view-${diaryId}`).click();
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

    // A search that matches nothing says so instead of showing a bare table.
    await page.getByTestId("diary-search").fill(`no-match-${Date.now()}`);
    await expect(page.getByTestId("diary-empty")).toBeVisible();
  });

  test("SALE role is blocked from Site Diary endpoints", async ({ api, loginAs }) => {
    const token = await loginAs(TEST_USERS.sale);
    const res = await api.get("/api/site-diaries", {
      headers: { Authorization: `Bearer ${token}` },
    });
    expect(res.status()).toBe(403);
  });
});
