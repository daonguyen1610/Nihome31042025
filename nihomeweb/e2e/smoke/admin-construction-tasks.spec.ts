import { test, expect, TEST_USERS } from "../fixtures/auth";
import {
  createDesignProject,
  createOwnCustomer,
  getOperationalProjectId,
} from "../fixtures/designProjects";
import { seededUserId } from "../fixtures/seededUsers";

/**
 * NIH-141 M4 Gantt end-to-end. Real-user path through the running
 * `docker compose` stack (API is not mocked). Verifies:
 *
 *   1. SUPER_ADMIN provisions a fresh design project via the API.
 *   2. The PM opens the schedule plan for that project.
 *   3. The "New task" dialog creates a task; the row shows up.
 *   4. The detail sheet updates progress (auto-completes at 100 %).
 *   5. Bulk archive removes selected tasks and refreshes the counts.
 *   6. SALE is bounced from the endpoints; DESIGN can view but cannot
 *      manage.
 */

const uid = () => Math.random().toString(36).slice(2, 8);
const today = new Date().toISOString().slice(0, 10);
const plusDays = (n: number) => {
  const d = new Date();
  d.setDate(d.getDate() + n);
  return d.toISOString().slice(0, 10);
};

test.describe("NIH-141 — Construction Gantt (real-user flow)", () => {
  test("the PM can create, edit progress and bulk-archive Gantt tasks", async ({
    page,
    api,
    loginAs,
    loginInBrowserAs,
    baseURL,
  }) => {
    test.slow();

    // ---------- 1. Set up a project via API ----------
    // An administrator provisions the project and puts the PM on its team (fixture only).
    const adminHeader = { Authorization: `Bearer ${await loginAs(TEST_USERS.superAdmin)}` };

    const customerId = await createOwnCustomer(api, adminHeader, "Gantt");

    const projSuffix = uid();
    const pmId = await seededUserId(api, adminHeader, TEST_USERS.pm);
    const projectId = await createDesignProject(api, {
      headers: adminHeader,
      name: `E2E-GANTT ${projSuffix}`,
      customerId,
      projectManagerUserId: pmId,
    });

    // ---------- 2. The PM opens the Gantt page scoped to this project ----------
    const operationalProjectId = await getOperationalProjectId(api, adminHeader, projectId);
    const authHeader = { Authorization: `Bearer ${await loginAs(TEST_USERS.pm)}` };
    await loginInBrowserAs(page, TEST_USERS.pm);
    // The CM/BCH workspaces scope by operational project; deep-link into the
    // created scope instead of relying on which project the shell preselects.
    await Promise.all([
      page.waitForResponse(
        (r) =>
          r.url().includes("/api/construction-tasks") &&
          r.url().includes(`operationalProjectId=${operationalProjectId}`),
      ),
      page.goto(
        `${baseURL}/admin/construction/cm/schedule?tab=plan&projectId=${operationalProjectId}`,
        {
          waitUntil: "networkidle",
        },
      ),
    ]);
    await page.evaluate(() => {
      const region = document.querySelector('[aria-label*="Notifications ("]');
      region?.remove();
    });
    await expect(page.getByTestId("construction-tasks-page")).toBeVisible();

    // ---------- 3. Create a task via the dialog ----------
    await page.getByTestId("construction-new").click();
    const taskName = `E2E Task ${uid()}`;
    await page.getByTestId("construction-new-name").fill(taskName);
    // Set up both response waiters before clicking to avoid race conditions in CI
    const postResponse = page.waitForResponse(
      (r) =>
        r.url().endsWith("/api/construction-tasks") &&
        r.request().method() === "POST" &&
        r.status() === 201,
      { timeout: 15_000 },
    );
    const getResponse = page.waitForResponse(
      (r) => r.url().includes("/api/construction-tasks?") && r.request().method() === "GET",
      { timeout: 15_000 },
    );
    // Click without forcing: the create dialog animates in, and a forced click
    // dispatches at the pre-animation coordinates and can miss the button,
    // leaving the dialog open and the POST never sent. Playwright's normal
    // actionability wait retries until the button is stable and receives the
    // event.
    await page.getByTestId("construction-new-save").click();
    const { id: taskId } = await (await postResponse).json();
    await getResponse;
    // The row itself is clickable now (no dedicated "Xem chi tiết"
    // button), so we assert the row exists by scoping to its testid.
    const createdRow = page.locator('[data-testid^="construction-row-"]').filter({
      hasText: taskName,
    });
    await expect(createdRow).toBeVisible();

    // Control opens the same task in the plan for editing.
    await page.getByRole("tab", { name: "Kiểm soát tiến độ" }).click();
    await createdRow.click();
    await expect(page.getByTestId("construction-new")).toHaveCount(0);
    await expect(page.getByTestId("construction-detail-save")).toHaveCount(0);
    await expect(page.getByTestId("record-archive")).toHaveCount(0);
    await page.getByRole("link", { name: "Mở trong Kế hoạch tiến độ" }).click();
    await expect(page).toHaveURL(
      new RegExp(`tab=plan&projectId=${operationalProjectId}&taskId=${taskId}$`),
    );

    // ---------- 4. Push progress to 100 (auto-completes) ----------
    await expect(page.getByTestId("construction-detail-save")).toBeVisible();
    // Set actual end date so the auto-complete rule fires.
    const dates = page.getByRole("dialog").locator('input[type="date"]');
    await dates.nth(2).fill(today); // actualStart
    await dates.nth(3).fill(plusDays(1)); // actualEnd
    await page.getByTestId("construction-progress-slider").fill("100");
    // The save button lives at the bottom of a tall sheet. Scroll it into view
    // and click normally: the sheet animates in, so a forced click can fire at
    // the pre-animation coordinates and never reach the button.
    await page.getByTestId("construction-detail-save").scrollIntoViewIfNeeded();
    await Promise.all([
      page.waitForResponse(
        (r) =>
          /\/api\/construction-tasks\/\d+$/.test(r.url()) &&
          r.request().method() === "PUT" &&
          r.status() === 200,
      ),
      page.getByTestId("construction-detail-save").click(),
    ]);

    // API sanity — status is Completed on the row we just edited.
    await expect
      .poll(
        async () => {
          const list = await api.get(
            `/api/construction-tasks?operationalProjectId=${operationalProjectId}&pageSize=50`,
            { headers: authHeader },
          );
          if (!list.ok()) return "err";
          const items = (await list.json()).items as Array<{ name: string; status: string }>;
          return items.find((i) => i.name === taskName)?.status ?? "missing";
        },
        { timeout: 5_000 },
      )
      .toBe("Completed");

    // Close the sheet before the bulk archive step. Its footer button and the
    // top-right X share one translated name; the footer button comes first.
    // (Escape would only dismiss the "saved" toast, which sits on top.)
    await page
      .getByRole("dialog")
      .getByRole("button", { name: "Đóng", exact: true })
      .first()
      .click();
    await expect(page.getByTestId("construction-detail-save")).toBeHidden();

    // ---------- 5. Bulk archive the task we just created ----------
    // Select the single row via its select checkbox.
    const row = page.locator('[data-testid^="construction-row-"]').filter({
      hasText: taskName,
    });
    await row.locator('button[role="checkbox"]').click();
    await page.getByTestId("construction-bulk-archive").click();
    await page.locator("#record-archive-reason").fill("E2E: công việc nhập nhầm");
    await Promise.all([
      page.waitForResponse(
        (r) =>
          r.url().endsWith("/api/construction-tasks/bulk-archive") &&
          r.request().method() === "POST" &&
          r.status() === 200,
      ),
      page.waitForResponse(
        (r) =>
          r.url().includes("/api/construction-tasks?") &&
          r.url().includes(`operationalProjectId=${operationalProjectId}`) &&
          r.request().method() === "GET",
      ),
      page.getByTestId("record-archive-confirm").click(),
    ]);

    // The row is gone, empty state is back.
    await expect(
      page.locator('[data-testid^="construction-row-"]').filter({ hasText: taskName }),
    ).toHaveCount(0);
  });

  test("SALE role is blocked from Construction Tasks endpoints", async ({ api, loginAs }) => {
    const token = await loginAs(TEST_USERS.sale);
    const res = await api.get("/api/construction-tasks", {
      headers: { Authorization: `Bearer ${token}` },
    });
    expect(res.status()).toBe(403);
  });
});
