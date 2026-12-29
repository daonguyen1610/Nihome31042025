import { test, expect, TEST_USERS } from "../fixtures/auth";

/**
 * Browser-side smoke for /admin/activity-log (NIH-229).
 *
 * Scope (per CLAUDE.md test-layering rules): only what integration tests
 * structurally cannot prove — the SPA actually mounts, fetches
 * /api/audit-logs + /config, and renders the filter, retention and table
 * shells without client-side errors. CRUD and authorization are covered by
 * nihomebackend.integration.tests/Controllers/AuditLogsControllerTests.cs and
 * nihomebackend.tests/Controllers/AuditLogsControllerTests.cs.
 */
test("activity log page renders shell + retention card for SUPER_ADMIN", async ({
  page,
  loginInBrowserAs,
}) => {
  const errors: string[] = [];
  const isIgnorable = (text: string) =>
    /WebSocket connection to .* failed/i.test(text) || /\[vite\]/i.test(text);
  page.on("pageerror", (err) => {
    if (!isIgnorable(err.message)) errors.push(err.message);
  });
  page.on("console", (msg) => {
    if (msg.type() !== "error") return;
    const text = msg.text();
    if (!isIgnorable(text)) errors.push(text);
  });

  page.on("response", (response) => {
    if (response.url().includes("/audit-logs") && response.status() >= 400)
      errors.push(String(response.status()));
  });
  await loginInBrowserAs(page, TEST_USERS.superAdmin);
  const res = await page.goto("/admin/activity-log");
  expect(res?.status(), "page responds 2xx").toBeLessThan(400);

  // Heading + table shell are part of every render path (loading / empty / data).
  await expect(page.getByRole("heading", { level: 1 })).toBeVisible({ timeout: 15_000 });
  await expect(page.getByTestId("audit-log-filter-card")).toBeVisible();
  await expect(page.getByTestId("audit-log-table")).toBeVisible();

  // Retention card is gated on SUPER_ADMIN; must be present for this user.
  await expect(page.getByTestId("audit-log-retention-card")).toBeVisible();

  for (const width of [1440, 390]) {
    await page.setViewportSize({ width, height: 844 });
    await expect(page.getByTestId("audit-log-retention-card")).toBeVisible();
    const panel = page.getByTestId("audit-log-filter-card");
    await expect(panel.getByRole("checkbox")).toHaveCount(0);
    const view = panel.locator('button[aria-label*=" · "]:visible').first();
    await expect(view).toBeVisible();
    // Rows show the translated name; the search box matches the stored code.
    const name = (await view.getAttribute("aria-label"))!.split(" · ").pop()!;
    await view.click();
    const code = page.getByRole("dialog").getByTestId("audit-code").first();
    const action = (await code.count()) ? await code.innerText() : name;
    await page.keyboard.press("Escape");
    await panel.locator("input[placeholder]:visible").first().fill(action);
    await page.waitForResponse(
      (response) => new URL(response.url()).searchParams.get("search") === action && response.ok(),
    );
    await view.click();
    await expect(page.getByRole("dialog")).toContainText(name);
    await page.keyboard.press("Escape");
    await panel.locator("input[placeholder]:visible").first().clear();
    await page.waitForResponse(
      (response) =>
        response.url().includes("/audit-logs?") &&
        !new URL(response.url()).searchParams.has("search") &&
        response.ok(),
    );

    await expect(page.getByRole("button", { name: /xóa|xoá|delete|clear logs/i })).toHaveCount(0);
  }

  expect(errors, "no console errors on /admin/activity-log").toEqual([]);
});

test("activity log page hides retention card for ADMIN (non super)", async ({
  page,
  loginInBrowserAs,
}) => {
  await loginInBrowserAs(page, TEST_USERS.admin);
  const res = await page.goto("/admin/activity-log");
  expect(res?.status(), "page responds 2xx").toBeLessThan(400);

  await expect(page.getByRole("heading", { level: 1 })).toBeVisible({ timeout: 15_000 });
  await expect(page.getByTestId("audit-log-table")).toBeVisible();
  // Retention config is SUPER_ADMIN-only — must not render for ADMIN.
  await expect(page.getByTestId("audit-log-retention-card")).toHaveCount(0);
});
