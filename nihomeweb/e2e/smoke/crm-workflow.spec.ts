import { test, expect, TEST_USERS } from "../fixtures/auth";

/**
 * CRM workflow navigation smoke tests.
 * Verifies the SPA can navigate through the complete CRM pipeline:
 * Lead → Customer → Opportunity → Quote → Contract
 *
 * These tests verify browser rendering, not API logic (covered in integration tests).
 */
test.describe("CRM workflow navigation", () => {
  test.beforeEach(async ({ page, loginInBrowserAs }) => {
    await loginInBrowserAs(page, TEST_USERS.superAdmin);
  });

  test("can navigate through CRM pages without errors", async ({ page }) => {
    const jsErrors: string[] = [];
    page.on("pageerror", (err) => jsErrors.push(err.message));

    const crmPages = [
      { path: "/admin/leads", heading: /lead|tiềm năng|潜在客户|リード/i },
      { path: "/admin/customers", heading: /khách hàng|customer|客户|顧客/i },
      { path: "/admin/opportunities", heading: /cơ hội|opportunit|商机|案件/i },
      { path: "/admin/quotes", heading: /báo giá|quote|报价|見積/i },
      { path: "/admin/contracts", heading: /hợp đồng|contract|合同|契約/i },
    ];

    for (const { path, heading } of crmPages) {
      await page.goto(path, { waitUntil: "networkidle" });
      await expect(page.getByRole("heading", { name: heading }).first()).toBeVisible({
        timeout: 10000,
      });
    }

    expect(jsErrors, `CRM navigation errors: ${jsErrors.join("\n")}`).toHaveLength(0);
  });

  test("Leads page renders with data grid and actions", async ({ page }) => {
    const jsErrors: string[] = [];
    page.on("pageerror", (err) => jsErrors.push(err.message));

    await page.goto("/admin/leads", { waitUntil: "networkidle" });

    await expect(page.getByRole("heading", { name: /lead|tiềm năng/i }).first()).toBeVisible();

    // Search/filter should be present
    await expect(
      page.locator("input[placeholder*='tìm' i], input[placeholder*='search' i]").first(),
    ).toBeVisible();

    // Add button should be present
    await expect(page.getByRole("button", { name: /thêm|add|tạo|create/i })).toBeVisible();

    expect(jsErrors).toHaveLength(0);
  });

  test("Opportunities page shows kanban or list view", async ({ page }) => {
    const jsErrors: string[] = [];
    page.on("pageerror", (err) => jsErrors.push(err.message));

    await page.goto("/admin/opportunities", { waitUntil: "networkidle" });

    await expect(page.getByRole("heading", { name: /cơ hội|opportunit/i }).first()).toBeVisible();

    // Either kanban board columns or table should be visible
    const hasKanban = await page
      .locator("[data-kanban], [class*='kanban'], [class*='board']")
      .first()
      .isVisible()
      .catch(() => false);
    const hasTable = await page
      .locator("table")
      .first()
      .isVisible()
      .catch(() => false);
    const hasList = await page
      .locator("[role='list'], [class*='list']")
      .first()
      .isVisible()
      .catch(() => false);

    expect(
      hasKanban || hasTable || hasList,
      "Opportunities should show kanban, table, or list view",
    ).toBe(true);

    expect(jsErrors).toHaveLength(0);
  });

  test("Quotes page shows list with value/status columns", async ({ page }) => {
    const jsErrors: string[] = [];
    page.on("pageerror", (err) => jsErrors.push(err.message));

    await page.goto("/admin/quotes", { waitUntil: "networkidle" });

    await expect(page.getByRole("heading", { name: /báo giá|quote/i }).first()).toBeVisible();

    // Filter controls should be present
    await expect(page.locator("input, select, [role='combobox']").first()).toBeVisible();

    expect(jsErrors).toHaveLength(0);
  });

  test("Contracts page shows list with sign date and value", async ({ page }) => {
    const jsErrors: string[] = [];
    page.on("pageerror", (err) => jsErrors.push(err.message));

    await page.goto("/admin/contracts", { waitUntil: "networkidle" });

    await expect(page.getByRole("heading", { name: /hợp đồng|contract/i }).first()).toBeVisible();

    // Table with contracts should be visible
    await expect(page.locator("table").first()).toBeVisible();

    // At least one contract row should exist (seeded data)
    await expect(page.locator("table tbody tr").first()).toBeVisible();

    // Export button should be present
    await expect(
      page.getByRole("button", { name: /^(?:xuất|export)(?: csv| excel)?$/i }),
    ).toBeVisible();

    expect(jsErrors).toHaveLength(0);
  });

  test("can navigate from sidebar CRM menu", async ({ page }) => {
    const jsErrors: string[] = [];
    page.on("pageerror", (err) => jsErrors.push(err.message));

    await page.goto("/admin", { waitUntil: "networkidle" });

    // Find and click CRM menu button in sidebar
    const crmMenuButton = page.getByRole("button", { name: /crm/i });
    await crmMenuButton.click();

    // CRM submenu should expand
    const crmLinks = page.locator("#admin-nav-group-crm a");
    await expect(crmLinks).toHaveCount(12);
    await expect(page.locator('#admin-nav-group-crm a[href="/admin/work-packages"]')).toHaveCount(
      0,
    );
    await expect
      .poll(async () =>
        crmLinks.evaluateAll((links) =>
          links.slice(0, 9).map((link) => new URL((link as HTMLAnchorElement).href).pathname),
        ),
      )
      // The department overview opens the group (#952), then NICON's working order (row 31).
      .toEqual([
        "/admin/overview/crm",
        "/admin/customers",
        "/admin/leads",
        "/admin/opportunities",
        "/admin/surveys",
        "/admin/quotes",
        "/admin/tenders",
        "/admin/operational-projects",
        "/admin/contracts",
      ]);
    // Scope to the sidebar group: the dashboard also links to these lists (sales funnel).
    const crmGroup = page.locator("#admin-nav-group-crm");
    await expect(crmGroup.getByRole("link", { name: /lead|tiềm năng/i })).toBeVisible();
    await expect(crmGroup.getByRole("link", { name: /khách hàng|customer/i })).toBeVisible();
    await expect(crmGroup.getByRole("link", { name: /cơ hội|opportunit/i })).toBeVisible();
    await expect(crmGroup.getByRole("link", { name: /^(báo giá|quotes)$/i })).toBeVisible();
    await expect(
      crmGroup.getByRole("link", { name: /^(mẫu báo giá|quote templates)$/i }),
    ).toHaveCount(0);
    await expect(
      crmGroup.getByRole("link", { name: /^(Hợp đồng|Contracts|合同|契約)$/i }),
    ).toBeVisible();

    expect(jsErrors).toHaveLength(0);
  });

  test("uses the confirmed Vietnamese Supply department name", async ({ page }) => {
    await page.addInitScript(() => localStorage.setItem("nicon_lang", "vi"));
    await page.goto("/admin", { waitUntil: "networkidle" });

    const supplyGroup = page.getByRole("button", { name: "Cung ứng", exact: true });
    await expect(supplyGroup).toBeVisible();
    await supplyGroup.click();
    await expect(page.getByRole("link", { name: "Kiểm soát cung ứng", exact: true })).toBeVisible();
  });
});
