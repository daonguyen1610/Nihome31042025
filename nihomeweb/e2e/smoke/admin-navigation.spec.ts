import { test, expect, TEST_USERS } from "../fixtures/auth";
import { createDesignProject, createOwnCustomer } from "../fixtures/designProjects";

test("design navigation keeps the shared approvals and lists legacy completed dossiers", async ({
  api,
  page,
  loginAs,
  loginInBrowserAs,
}) => {
  await page.addInitScript(() => localStorage.setItem("nicon_lang", "en"));
  const headers = { Authorization: "Bearer " + (await loginAs(TEST_USERS.superAdmin)) };
  const name = "Legacy completed design " + Date.now();
  const customerId = await createOwnCustomer(api, headers, "Legacy design");
  const id = await createDesignProject(api, { headers, customerId, name });
  const dossier = await api.get("/api/design-projects/" + id, { headers });
  expect(dossier.ok()).toBeTruthy();
  const legacy = { ...(await dossier.json()), currentStage: "Completed" };

  await loginInBrowserAs(page, TEST_USERS.superAdmin);
  await page.route(
    (url) => url.pathname === "/api/design-projects" && url.searchParams.has("page"),
    async (route) => {
      const response = await route.fetch();
      const payload = await response.json();
      await route.fulfill({ response, json: { ...payload, items: [legacy], totalCount: 1 } });
    },
  );
  await page.goto("/admin/design-projects");
  await expect(page.getByRole("tab", { name: "Completed", exact: true })).toHaveCount(0);
  await expect(page.getByText(legacy.name, { exact: true })).toBeVisible();
  await expect(page.locator('aside a[href="/admin/design-approvals"]')).toHaveCount(0);
  await page.goto("/admin/design-approvals");
  await expect(page).toHaveURL(/\/admin\/design-approvals$/);
  await page.goto("/admin/my-work");
  await expect(page.locator("#my-work-approvals-title")).toBeVisible();
});

for (const width of [1440, 768, 390]) {
  test(`admin navigates from Roles without reloading at ${width}px`, async ({
    page,
    loginInBrowserAs,
  }) => {
    test.setTimeout(90_000);
    await page.setViewportSize({ width, height: 900 });
    const errors: string[] = [];
    page.on("pageerror", (error) => errors.push(error.message));
    page.on("console", (message) => {
      if (message.type() === "error") errors.push(message.text());
    });
    await page.addInitScript(() => {
      localStorage.setItem("nicon.admin.sidebar.collapsed", "1");
      localStorage.setItem("nicon_lang", "en");
    });
    await loginInBrowserAs(page, TEST_USERS.superAdmin);
    await page.goto("/admin/roles");
    await expect(page.getByTestId("rbac-role-editor")).toBeVisible();
    const documentId = await page.evaluate(() => {
      const id = crypto.randomUUID();
      Object.assign(window, { navigationDocumentId: id });
      return id;
    });
    for (const [path, heading] of [
      ["/admin/users", "User management"],
      ["/admin/customers", "Customer Management"],
      ["/admin/design-projects", "Design dossier management"],
      ["/admin/roles", "Roles & Permissions"],
      ["/admin/settings", "Settings"],
    ]) {
      const sidebar = page.locator("aside").first();
      if (width < 1024) {
        await page.locator("header button").first().click();
        const closedGroups = sidebar.locator('nav button[aria-expanded="false"]');
        while (await closedGroups.count()) {
          await closedGroups.first().click();
        }
      }
      await sidebar.locator(`a[href="${path}"]`).click();
      await expect(page).toHaveURL(new RegExp(`${path}$`));
      await expect(
        page.locator("main").getByRole("heading", { name: heading, exact: true }),
      ).toBeVisible();
      if (path === "/admin/customers") {
        const tabs = page.getByRole("tablist", { name: "Customer management" });
        await expect(tabs.getByRole("tab", { name: "Leads", exact: true })).toBeVisible();
        await expect(tabs.getByRole("tab", { name: "Opportunities" })).toBeVisible();
        await expect(sidebar.locator('a[href="/admin/customers"]')).toBeAttached();
        await expect(sidebar.locator('a[href="/admin/opportunities"]')).toHaveCount(0);
        await expect(sidebar.locator('a[href="/admin/leads"]')).toHaveCount(0);
      }
      if (path !== "/admin/roles") {
        await expect(page.getByTestId("rbac-role-editor")).toHaveCount(0);
      }
      expect(await page.evaluate(() => Reflect.get(window, "navigationDocumentId"))).toBe(
        documentId,
      );
      expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(
        width,
      );
    }
    await page.goBack();
    await expect(page.getByTestId("rbac-role-editor")).toBeVisible();
    await page.goForward();
    await expect(page).toHaveURL(/\/admin\/settings$/);
    await expect(page.getByTestId("rbac-role-editor")).toHaveCount(0);
    expect(errors).toEqual([]);
  });
}

test("role draft survives permission refetch and reset uses the latest server snapshot", async ({
  page,
  api,
  loginAs,
  loginInBrowserAs,
}) => {
  const headers = { Authorization: `Bearer ${await loginAs(TEST_USERS.superAdmin)}` };
  const code = `NICON_NAV_${Date.now()}`;
  const created = await api.post("/api/admin/rbac/roles", {
    headers,
    data: { code, name: "NICON navigation draft review", permissions: ["dashboard.view"] },
  });
  expect(created.status()).toBe(201);
  const roleId = (await created.json()).id as number;
  try {
    await page.addInitScript(() => localStorage.setItem("nicon_lang", "en"));
    await loginInBrowserAs(page, TEST_USERS.superAdmin);
    await page.goto(`/admin/roles/${roleId}`);
    await page.locator("#rbac-search").fill("dashboard.view");
    const permission = page.getByRole("checkbox", { name: `${code} dashboard.view`, exact: true });
    await expect(permission).toBeChecked();
    await permission.uncheck();
    await expect(page.getByTestId(`rbac-save-${code}`)).toBeEnabled();
    const updated = await api.put(`/api/admin/rbac/roles/${roleId}/permissions`, {
      headers,
      data: { permissions: ["dashboard.view", "crm.customers.view"] },
    });
    expect(updated.ok(), await updated.text()).toBeTruthy();
    const refreshed = page.waitForResponse(
      (response) =>
        response.url().endsWith(`/api/admin/rbac/roles/${roleId}/permissions`) &&
        response.request().method() === "GET",
    );
    await page.evaluate(() => window.dispatchEvent(new Event("visibilitychange")));
    await refreshed;
    await expect(permission).not.toBeChecked();
    await expect(page.getByTestId(`rbac-save-${code}`)).toBeEnabled();
    await page.getByRole("button", { name: "Reset", exact: true }).click();
    await expect(permission).toBeChecked();
    await page.locator("#rbac-search").fill("crm.customers.view");
    await expect(
      page.getByRole("checkbox", { name: `${code} crm.customers.view`, exact: true }),
    ).toBeChecked();
    await expect(page.getByTestId(`rbac-save-${code}`)).toBeDisabled();
  } finally {
    const deleted = await api.delete(`/api/admin/rbac/roles/${roleId}`, { headers });
    expect(deleted.ok(), await deleted.text()).toBeTruthy();
  }
});

const overviews = [
  ["sale", "crm", "CRM overview", /\/admin\/operational-projects\/\d+$/],
  ["designLead", "design", "Design overview", /\/admin\/operational-projects\/\d+$/],
  [
    "procurement",
    "procurement",
    "Procurement overview",
    /\/admin\/procurement-control\?projectId=/,
  ],
  [
    "accountant",
    "finance",
    "Finance overview",
    /\/admin\/(finance\/cash-flow\?project=|operational-projects\/)/,
  ],
  ["legalOfficer", "legal", "Legal overview", /\/admin\/permits\?operationalProjectId=/],
  ["siteCommander", "site", "Site overview", /\/admin\/construction\/bch\/operations\?projectId=/],
  ["cmHead", "cm", "CM overview", /\/admin\/construction\/cm\/schedule\?projectId=/],
] as const;

test("Supply navigation groups purchasing and catalogs under four entries", async ({
  page,
  loginInBrowserAs,
}) => {
  await page.addInitScript(() => localStorage.setItem("nicon_lang", "en"));
  await loginInBrowserAs(page, TEST_USERS.procurement);
  await page.goto("/admin/overview/procurement");
  const supply = page.locator("#admin-nav-group-procurement");
  await expect(supply.getByRole("link")).toHaveText([
    "Overview",
    "Procurement management",
    "Purchasing",
    "Resource management",
  ]);
  const main = page.getByRole("main");
  await expect(main.getByRole("link", { name: "My work", exact: true })).toHaveAttribute(
    "href",
    "/admin/my-work",
  );
  await expect(main.getByRole("link", { name: "Supply plan", exact: true })).toHaveAttribute(
    "href",
    /\/admin\/work-packages\/projects\?departmentId=\d+/,
  );
  await supply.getByRole("link", { name: "Purchasing", exact: true }).click();
  await expect(page).toHaveURL(/\/admin\/procurement-control\/rfqs(?:\?|$)/);
  await expect(page.getByRole("tablist", { name: "Purchasing" })).toBeVisible();
  await supply.getByRole("link", { name: "Resource management" }).click();
  await expect(page).toHaveURL(/\/admin\/vendors$/);
  const catalogs = page.getByRole("tablist", { name: "Resource management" });
  await expect(catalogs.getByRole("tab")).toHaveCount(2);
  await catalogs.getByRole("tab").last().click();
  await expect(page).toHaveURL(/\/admin\/equipment$/);
});

for (const [actor, destination] of [
  ["siteCommander", "/admin/equipment"],
  ["accountant", "/admin/vendors"],
] as const) {
  test(`${actor} opens the catalog they can view from Resource management`, async ({
    page,
    loginInBrowserAs,
  }) => {
    await page.addInitScript(() => localStorage.setItem("nicon_lang", "en"));
    await loginInBrowserAs(page, TEST_USERS[actor]);
    await page.goto("/admin/overview/procurement");
    const entry = page
      .locator("#admin-nav-group-procurement")
      .getByRole("link", { name: "Resource management", exact: true });
    await expect(entry).toHaveAttribute("href", destination);
    await entry.click();
    await expect(page).toHaveURL(new RegExp(`${destination}$`));
    await expect(page.getByRole("tablist", { name: "Resource management" })).toHaveCount(0);
  });
}

for (const width of [1440, 390]) {
  test(`Design Manager reaches RFQ through Purchasing at ${width}px`, async ({
    page,
    loginInBrowserAs,
  }) => {
    await page.setViewportSize({ width, height: 900 });
    await page.addInitScript(() => localStorage.setItem("nicon_lang", "en"));
    await loginInBrowserAs(page, TEST_USERS.designManager);
    await page.goto("/admin/procurement-control/purchasing");
    await expect(page).toHaveURL(/\/admin\/procurement-control\/rfqs(?:\?|$)/);
    const tabs = page.getByRole("tablist", { name: "Purchasing" });
    await expect(tabs.getByRole("tab")).toHaveCount(1);
    await expect(tabs.getByRole("tab", { name: "RFQs & bid comparison" })).toBeVisible();
  });
}

for (const [tab, title] of [
  ["resources", "Approved equipment and labour"],
  ["alerts", "Material alerts"],
  ["ifc", "Received IFC dossiers"],
] as const) {
  test(`Supply can still open the ${tab} register by its old link`, async ({
    page,
    loginInBrowserAs,
  }) => {
    await page.addInitScript(() => localStorage.setItem("nicon_lang", "en"));
    await loginInBrowserAs(page, TEST_USERS.procurement);
    const url = `/admin/procurement-control?tab=${tab}`;
    await page.goto(url);
    await expect(page).toHaveURL(new RegExp(`tab=${tab}`));
    const main = page.getByRole("main");
    await expect(main.getByRole("heading", { name: title, exact: true })).toBeVisible();
    await expect(main.getByRole("link", { name: "Overview", exact: true })).toBeVisible();
    await expect(main.getByRole("tablist", { name: "Procurement management" })).toHaveCount(0);
  });
}

for (const [actor, area, heading, rowHref] of overviews) {
  test(`the ${area} overview is first in its group for ${actor}`, async ({
    page,
    loginInBrowserAs,
  }) => {
    await page.addInitScript(() => localStorage.setItem("nicon_lang", "en"));
    await loginInBrowserAs(page, TEST_USERS[actor]);
    await page.goto(`/admin/overview/${area}`);
    const main = page.locator("main");
    await expect(main.getByRole("heading", { level: 1, name: heading })).toBeVisible();
    const link = page.locator("aside").first().locator(`a[href="/admin/overview/${area}"]`);
    await expect(link).toHaveAttribute("aria-current", "page");
    await expect(link.locator("xpath=..").locator("a").first()).toHaveAttribute(
      "href",
      `/admin/overview/${area}`,
    );
    const projects = main.getByRole("table", { name: "Projects" });
    // The list loads after the heading; wait for its answer before looking for rows.
    await expect(
      projects.or(main.getByText("There is no project in your scope yet.")),
    ).toBeVisible();
    if (await projects.count()) {
      await expect(projects.getByRole("link").first()).toHaveAttribute("href", rowHref);
    }
  });
}

test("the project form asks for the customer first", async ({ page, loginInBrowserAs }) => {
  await page.addInitScript(() => localStorage.setItem("nicon_lang", "en"));
  await loginInBrowserAs(page, TEST_USERS.sale);
  await page.goto("/admin/operational-projects");
  await page.getByRole("button", { name: "New project", exact: true }).click();
  await expect(page.getByRole("dialog").locator("label").first()).toHaveText("Customer *");
});
