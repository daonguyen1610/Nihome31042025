import { test, expect, TEST_USERS } from "../fixtures/auth";
import {
  createDesignProject,
  createOwnCustomer,
  getOperationalProjectId,
} from "../fixtures/designProjects";
import { addProjectMember, seededUserId, endAddedProjectMembers } from "../fixtures/seededUsers";

/**
 * NIH-146 M4 Punch list end-to-end. Real-user path through the running
 * `docker compose` stack — the API is not mocked. Verifies:
 *
 *   1. An administrator provisions a fresh DesignProject and its team (fixture only).
 *   2. The `/admin/construction/punchlist` page renders + accepts the
 *      "New punch" dialog.
 *   3. The site QA/QC engineer opens the item and walks Open → InProgress → Fixed;
 *      the PM verifies it, reopens it, then cancels and archives it.
 *   4. Reopen from Verified flips the row back to Open and bumps the
 *      reopen counter, then archiving with a reason moves it to the archived view.
 *   5. SALE is bounced from the endpoints.
 */

const uid = () => Math.random().toString(36).slice(2, 8);

test.describe("NIH-146 — Punch list (real-user flow)", () => {
  // Team membership grants design view rights; end it so later specs see the seeded roles.
  test.afterEach(endAddedProjectMembers);

  test("QA/QC raises and fixes a punch item; the PM verifies, reopens, cancels and archives it", async ({
    page,
    api,
    loginAs,
    loginInBrowserAs,
    baseURL,
  }) => {
    test.slow();

    // Fixture: an administrator provisions the project and its team.
    const adminHeader = { Authorization: `Bearer ${await loginAs(TEST_USERS.superAdmin)}` };
    const customerId = await createOwnCustomer(api, adminHeader, "Punch");

    const projSuffix = uid();
    const pmId = await seededUserId(api, adminHeader, TEST_USERS.pm);
    const projectId = await createDesignProject(api, {
      headers: adminHeader,
      name: `E2E-PUNCH ${projSuffix}`,
      customerId,
      projectManagerUserId: pmId,
    });

    // Open the page scoped to this project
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
    await loginInBrowserAs(page, TEST_USERS.siteQaQc);
    // The CM/BCH workspaces scope by operational project; deep-link into the
    // created scope instead of relying on which project the shell preselects.
    await Promise.all([
      page.waitForResponse(
        (r) =>
          r.url().includes("/api/punch-items") &&
          r.url().includes(`operationalProjectId=${operationalProjectId}`),
      ),
      page.goto(`${baseURL}/admin/construction/punchlist?projectId=${operationalProjectId}`, {
        waitUntil: "networkidle",
      }),
    ]);
    await page.evaluate(() => {
      const region = document.querySelector('[aria-label*="Notifications ("]');
      region?.remove();
    });
    await expect(page.getByTestId("punch-page")).toBeVisible();

    // Create a punch via the dialog. A forced click is dispatched while the
    // dialog is still animating in, so it can miss the moving button.
    await page.getByTestId("punch-new").click();
    await page.waitForSelector('[data-testid="punch-new-title"]');
    const titleText = `E2E punch ${uid()}`;
    await page.getByTestId("punch-new-title").fill(titleText);
    await Promise.all([
      page.waitForResponse(
        (r) =>
          r.url().endsWith("/api/punch-items") &&
          r.request().method() === "POST" &&
          r.status() === 201,
      ),
      page.getByTestId("punch-new-save").click(),
    ]);
    const row = page.locator('[data-testid^="punch-row-"]').filter({ hasText: titleText });
    await expect(row).toBeVisible();
    await expect(row.locator('[data-testid^="punch-view-"]')).toBeVisible();
    await expect(row.locator('[data-testid^="punch-edit-"]')).toBeVisible();

    // Open through the explicit View action, then walk the workflow via the detail sheet toolbar.
    await row.locator('[data-testid^="punch-view-"]').click();
    await expect(page.getByTestId("punch-detail-edit")).toBeVisible();
    await expect(page.getByTestId("punch-start")).toBeVisible();

    // Update through the explicit Edit mode before moving through workflow states.
    const updatedTitle = `${titleText} updated`;
    await page.getByTestId("punch-detail-edit").click();
    await page.getByTestId("punch-detail-title").fill(updatedTitle);
    await Promise.all([
      page.waitForResponse(
        (r) =>
          /\/api\/punch-items\/\d+$/.test(r.url()) &&
          r.request().method() === "PUT" &&
          r.status() === 200,
      ),
      page.getByTestId("punch-detail-save").click(),
    ]);
    await expect(page.getByTestId("punch-detail-title")).toHaveValue(updatedTitle);

    await Promise.all([
      page.waitForResponse(
        (r) => /\/api\/punch-items\/\d+\/status$/.test(r.url()) && r.status() === 200,
      ),
      page.getByTestId("punch-start").click(),
    ]);
    await expect(page.getByTestId("punch-fix")).toBeVisible();

    await Promise.all([
      page.waitForResponse(
        (r) => /\/api\/punch-items\/\d+\/status$/.test(r.url()) && r.status() === 200,
      ),
      page.getByTestId("punch-fix").click(),
    ]);
    // QA/QC does not verify its own fix; the PM does.
    await expect(page.getByTestId("punch-verify")).toHaveCount(0);
    await expect(page.getByTestId("punch-cancel")).toHaveCount(0);
    await loginInBrowserAs(page, TEST_USERS.pm);
    await page.goto(`${baseURL}/admin/construction/punchlist?projectId=${operationalProjectId}`, {
      waitUntil: "networkidle",
    });
    await page
      .locator('[data-testid^="punch-row-"]')
      .filter({ hasText: updatedTitle })
      .locator('[data-testid^="punch-view-"]')
      .click();
    await expect(page.getByTestId("punch-verify")).toBeVisible();

    await page.getByTestId("punch-verify").click();
    // The confirm action lives in the alert dialog that opens on top of the
    // detail sheet; click it through normal actionability (a forced click can
    // land while the dialog is still animating and drop the submit).
    const verifyDialog = page
      .getByRole("alertdialog")
      .filter({ has: page.getByTestId("punch-action-confirm") });
    await expect(verifyDialog).toBeVisible();
    await Promise.all([
      page.waitForResponse(
        (r) => /\/api\/punch-items\/\d+\/verify$/.test(r.url()) && r.status() === 200,
      ),
      verifyDialog.getByTestId("punch-action-confirm").click(),
    ]);

    // API sanity — Verified with reopenCount=0.
    await expect
      .poll(
        async () => {
          const list = await api.get(
            `/api/punch-items?operationalProjectId=${operationalProjectId}&pageSize=50`,
            {
              headers: authHeader,
            },
          );
          if (!list.ok()) return { status: "err" };
          const items = (await list.json()).items as Array<{
            title: string;
            status: string;
            reopenCount: number;
          }>;
          const match = items.find((i) => i.title === updatedTitle);
          return match ?? { status: "missing" };
        },
        { timeout: 5_000 },
      )
      .toMatchObject({ status: "Verified", reopenCount: 0 });

    // Reopen — from Verified back to Open, counter should bump.
    await page.getByTestId("punch-reopen").click();
    const reopenDialog = page.getByRole("alertdialog", { name: /Mở lại|Reopen|重新打开|再開/i });
    await expect(reopenDialog).toBeVisible();
    await Promise.all([
      page.waitForResponse(
        (r) => /\/api\/punch-items\/\d+\/status$/.test(r.url()) && r.status() === 200,
      ),
      reopenDialog.getByTestId("punch-action-confirm").click(),
    ]);

    await expect
      .poll(
        async () => {
          const list = await api.get(
            `/api/punch-items?operationalProjectId=${operationalProjectId}&pageSize=50`,
            {
              headers: authHeader,
            },
          );
          if (!list.ok()) return { status: "err" };
          const items = (await list.json()).items as Array<{
            title: string;
            status: string;
            reopenCount: number;
          }>;
          const match = items.find((i) => i.title === updatedTitle);
          return match ?? { status: "missing" };
        },
        { timeout: 5_000 },
      )
      .toMatchObject({ status: "Open", reopenCount: 1 });

    const cancelButton = page.getByTestId("punch-cancel");
    const [cancelled] = await Promise.all([
      page.waitForResponse(
        (r) => /\/api\/punch-items\/\d+\/cancel$/.test(r.url()) && r.status() === 200,
      ),
      cancelButton.click(),
    ]);
    expect(await cancelled.json()).toMatchObject({ status: "Cancelled" });
    await expect(cancelButton).toHaveCount(0);

    // Archiving completes the flow: the item leaves the list and stays in the archive.
    await page.getByTestId("record-archive").click();
    await page.locator("#record-archive-reason").fill("E2E: ghi nhầm lỗi");
    await Promise.all([
      page.waitForResponse(
        (r) =>
          /\/api\/punch-items\/\d+\/archive$/.test(r.url()) &&
          r.request().method() === "POST" &&
          r.status() === 200,
      ),
      page.getByTestId("record-archive-confirm").click(),
    ]);
    await expect(row).toHaveCount(0);
    await page.getByTestId("record-archived-view").click();
    await expect(
      page.locator('[data-testid^="punch-row-"]').filter({ hasText: updatedTitle }),
    ).toBeVisible();
    await expect
      .poll(
        async () => {
          const list = await api.get(
            `/api/punch-items?operationalProjectId=${operationalProjectId}&pageSize=50`,
            {
              headers: authHeader,
            },
          );
          if (!list.ok()) return false;
          const items = (await list.json()).items as Array<{ title: string }>;
          return items.some((item) => item.title === updatedTitle);
        },
        { timeout: 5_000 },
      )
      .toBe(false);

    // Only ADMIN holds purge: it removes the archived item after the typed confirmation.
    await loginInBrowserAs(page, TEST_USERS.admin);
    await page.goto(`${baseURL}/admin/construction/punchlist?projectId=${operationalProjectId}`, {
      waitUntil: "networkidle",
    });
    await page.getByTestId("record-archived-view").click();
    const archivedRow = page
      .locator('[data-testid^="punch-row-"]')
      .filter({ hasText: updatedTitle });
    await archivedRow.locator('[data-testid^="punch-view-"]').click();
    const purge = /Delete permanently|Xoá vĩnh viễn|永久删除|完全に削除/i;
    await page.getByRole("button", { name: purge }).click();
    const confirmation = page.getByRole("alertdialog");
    const code = confirmation.getByRole("textbox");
    await code.fill((await code.getAttribute("placeholder")) ?? "");
    await Promise.all([
      page.waitForResponse(
        (r) =>
          /\/api\/punch-items\/\d+$/.test(r.url()) && r.request().method() === "DELETE" && r.ok(),
      ),
      confirmation.getByRole("button", { name: purge }).click(),
    ]);
    await expect(archivedRow).toHaveCount(0);
  });

  test("SALE role is blocked from Punch List endpoints", async ({ api, loginAs }) => {
    const token = await loginAs(TEST_USERS.sale);
    const res = await api.get("/api/punch-items", {
      headers: { Authorization: `Bearer ${token}` },
    });
    expect(res.status()).toBe(403);
  });
});
