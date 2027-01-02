import { test, expect, TEST_USERS } from "../fixtures/auth";

for (const width of [390, 768, 1440]) {
  test(`contract execution measures render from real sources at ${width}px`, async ({
    page,
    api,
    loginAs,
    loginInBrowserAs,
  }, testInfo) => {
    const token = await loginAs(TEST_USERS.superAdmin);
    const headers = { Authorization: `Bearer ${token}` };
    const list = await api.get("/api/contracts?pageSize=100", { headers });
    expect(list.ok()).toBe(true);
    const contract = (await list.json()).items.find(
      (item) => item.direction === "Upstream" && item.operationalProjectId != null,
    );
    expect(contract).toBeTruthy();
    const result = await api.get(`/api/contracts/${contract.id}/execution-progress`, { headers });
    expect(result.ok()).toBe(true);
    const report = await result.json();
    await page.setViewportSize({ width, height: 1000 });
    await loginInBrowserAs(page, TEST_USERS.superAdmin);
    await page.addInitScript(() => localStorage.setItem("nicon_lang", "en"));
    const errors: string[] = [];
    page.on("pageerror", (error) => errors.push(error.message));
    await page.goto(`/admin/contracts/${contract.id}?tab=progress`);
    const panel = page.getByTestId("contract-execution-progress");
    await expect(panel.getByRole("heading", { name: "Contract execution progress" })).toBeVisible();
    await panel.getByRole("button", { name: "Show explanation" }).first().hover();
    await expect(page.getByText("No combined completion percentage.")).toBeVisible();
    await expect(
      panel.getByText("Payment milestones", { exact: true }).locator(".."),
    ).toContainText(String(report.payment.milestoneCount));
    await expect(panel.getByRole("button", { name: "View payment schedule" })).toBeVisible();
    await panel.scrollIntoViewIfNeeded();
    await page.screenshot({
      path: testInfo.outputPath(`execution-progress-${width}.png`),
      fullPage: true,
    });
    expect(
      await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth),
    ).toBe(true);
    await panel.getByRole("button", { name: "Refresh execution progress" }).click();
    await expect(panel.getByRole("button", { name: "Refresh execution progress" })).toBeEnabled();
    await panel.getByRole("button", { name: "View payment schedule" }).click();
    await expect(page).toHaveURL(/tab=schedule/);
    await expect(page.getByRole("tab", { name: /schedule/i })).toHaveAttribute(
      "aria-selected",
      "true",
    );
    expect(errors).toEqual([]);
  });
}

test("execution panel handles restricted, empty, retry and translated source previews", async ({
  page,
  api,
  loginAs,
  loginInBrowserAs,
}) => {
  const token = await loginAs(TEST_USERS.superAdmin);
  const headers = { Authorization: `Bearer ${token}` };
  const contract = (
    await (await api.get("/api/contracts?pageSize=100", { headers })).json()
  ).items.find((item) => item.operationalProjectId != null);
  let mode = "error";
  await loginInBrowserAs(page, TEST_USERS.superAdmin);
  await page.addInitScript(() => {
    if (!localStorage.getItem("nicon_lang")) localStorage.setItem("nicon_lang", "en");
  });
  await page.route(`**/api/contracts/${contract.id}/execution-progress`, (route) => {
    if (mode === "error")
      return route.fulfill({ status: 503, json: { message: "Progress temporarily unavailable" } });
    return route.fulfill({
      json: {
        calculatedAt: "2026-10-17T12:00:00Z",
        work:
          mode === "restricted"
            ? null
            : {
                packageCount: mode === "empty" ? 0 : 12,
                cancelledPackageCount: 1,
                taskCount: 5,
                completedTaskCount: 1,
                verifiedTaskCount: 2,
                cancelledTaskCount: 1,
                sources:
                  mode === "empty"
                    ? []
                    : [
                        {
                          id: 91,
                          code: "WP-CONSTRUCTION-01",
                          name: "Chuẩn bị hồ sơ thi công nhà máy",
                          status: "Active",
                        },
                      ],
              },
        qs:
          mode === "restricted"
            ? null
            : {
                dossierCount: mode === "empty" ? 0 : 2,
                activeApprovedCount: 1,
                pendingReviewCount: 1,
                sources:
                  mode === "empty"
                    ? []
                    : [
                        {
                          id: 92,
                          code: "QS-STRUCTURE-01",
                          name: "Nghiệm thu kết cấu tầng một",
                          status: "CmApproved",
                        },
                      ],
              },
        payment: {
          milestoneCount: 3,
          paidCount: 1,
          requestedCount: 1,
          scheduledAmount: 1000000000,
          paidScheduledAmount: 200000000,
        },
      },
    });
  });
  await page.goto(`/admin/contracts/${contract.id}?tab=progress`);
  const panel = page.getByTestId("contract-execution-progress");
  await expect(panel.getByRole("alert")).toContainText(
    "An error occurred. Please try again later.",
  );
  mode = "restricted";
  await panel.getByRole("button", { name: /retry/i }).click();
  await expect(
    panel.getByText("Source access or a valid project is unavailable; figures are not disclosed."),
  ).toHaveCount(2);
  mode = "empty";
  await panel.getByRole("button", { name: "Refresh execution progress" }).click();
  await expect(panel).toContainText("No directly linked work packages within your viewing scope.");
  await expect(panel).toContainText("No QS dossiers directly linked to this contract.");
  mode = "populated";
  await panel.getByRole("button", { name: "Refresh execution progress" }).click();
  await expect(panel.getByRole("link", { name: /WP-CONSTRUCTION-01/ })).toHaveAttribute(
    "href",
    "/admin/work-packages/91",
  );
  await expect(panel.getByRole("link", { name: /QS-STRUCTURE-01/ })).toHaveAttribute(
    "href",
    `/admin/construction/bch/qs?projectId=${contract.operationalProjectId}&contractId=${contract.id}#qs-92`,
  );
  const projectA = contract.operationalProjectId;
  const projectB = projectA + 100000;
  const projects = [
    { id: projectA, code: "PJ-FACTORY", name: "Factory construction" },
    { id: projectB, code: "PJ-WAREHOUSE", name: "Warehouse construction" },
  ];
  let releaseProjects!: () => void;
  const projectsReady = new Promise<void>((resolve) => {
    releaseProjects = resolve;
  });
  await page.route(/\/api\/(?:v1\/)?operational-projects(?:\?|$)/, async (route) => {
    await projectsReady;
    await route.fulfill({
      json: {
        items: projects,
        total: 2,
        page: 1,
        pageSize: 20,
      },
    });
  });
  await page.route(/\/api\/(?:v1\/)?operational-projects\/\d+$/, (route) =>
    route.fulfill({
      json: {
        ...projects.find((project) => route.request().url().endsWith(`/${project.id}`)),
        designProjectId: null,
        designProjects: [],
      },
    }),
  );
  await page.route("**/construction/qs-references", (route) =>
    route.fulfill({ json: { contracts: [], approvedBoqRevisions: [] } }),
  );
  await page.route(/\/construction\/qs-batches(?:\?.*)?$/, (route) => {
    const first = route.request().url().includes(`/operational-projects/${projectA}/`);
    return route.fulfill({
      headers: { "X-Total-Count": "1" },
      json: [
        {
          id: first ? 92 : 93,
          code: first ? "QS-STRUCTURE-01" : "QS-WAREHOUSE-01",
          contractId: first ? contract.id : contract.id + 1,
          direction: "Upstream",
          status: "CmApproved",
          wbsCode: "02.01",
          certifiedAmount: 200000000,
          periodFrom: "2026-10-01",
          periodTo: "2026-10-15",
          description: "Structural acceptance",
          lines: [],
        },
      ],
    });
  });
  await page.route(/\/construction\/registers\/qs\?/, (route) => {
    const projectId = Number(new URL(route.request().url()).searchParams.get("projectId"));
    expect(projectId).toBe(projectB);
    return route.fulfill({
      json: {
        items: [
          {
            id: 93,
            projectId: projectB,
            projectCode: "PJ-WAREHOUSE",
            projectName: "Warehouse construction",
            code: "QS-WAREHOUSE-01",
            status: "CmApproved",
            updatedAt: "2026-10-15T00:00:00Z",
          },
        ],
        total: 1,
        page: 1,
        pageSize: 20,
        statusOptions: ["CmApproved"],
      },
    });
  });
  await page.evaluate(() => {
    const original = Element.prototype.scrollIntoView;
    Element.prototype.scrollIntoView = function (options) {
      this.setAttribute("data-scrolled-to-source", "true");
      original.call(this, options);
    };
  });
  const qsLoaded = page.waitForResponse((response) =>
    response.url().includes(`/operational-projects/${projectA}/construction/qs-batches`),
  );
  await panel.getByRole("link", { name: /QS-STRUCTURE-01/ }).click();
  releaseProjects();
  const sourceQuery = new URL((await qsLoaded).url()).searchParams;
  expect(sourceQuery.get("contractId")).toBe(String(contract.id));
  await expect(page.getByTestId("qs-row-92")).toHaveAttribute("data-scrolled-to-source", "true");
  await expect(page.getByTestId("qs-row-92")).toBeInViewport();
  await expect(page.getByTestId("qs-page-project")).toContainText("PJ-FACTORY");
  await page.getByTestId("qs-page-project").click();
  await page.getByRole("option", { name: /PJ-WAREHOUSE/ }).click();
  const warehouse = page.getByTestId("construction-register-qs").getByRole("link", {
    name: "QS-WAREHOUSE-01",
  });
  await expect(warehouse).toBeVisible();
  await page.goBack();
  await expect(page).toHaveURL(
    new RegExp(`projectId=${projectA}&contractId=${contract.id}&tab=qs#qs-92`),
  );
  await expect(page.getByTestId("qs-row-92")).toBeInViewport();
  await expect(warehouse).toHaveCount(0);
  await page.goForward();
  await expect(warehouse).toBeVisible();
  await page.goBack();
  await page.getByRole("button", { name: "Reset filters", exact: true }).click();
  await expect(page).not.toHaveURL(/contractId=/);
  await page.goto(`/admin/contracts/${contract.id}?tab=progress`);
  for (const [lang, title] of [
    ["vi", "Tiến độ thực hiện hợp đồng"],
    ["zh", "合同履约进度"],
    ["ja", "契約履行の進捗"],
  ]) {
    await page.evaluate((value) => localStorage.setItem("nicon_lang", value), lang);
    await page.reload();
    await expect(panel.getByRole("heading", { name: title })).toBeVisible();
    await expect(panel).not.toContainText("contracts.progress.");
  }
});

test("receipt retry sends the same idempotency key after a lost response", async ({
  page,
  api,
  loginAs,
  loginInBrowserAs,
}) => {
  const token = await loginAs(TEST_USERS.superAdmin);
  const contracts = await api.get("/api/contracts?pageSize=100", {
    headers: { Authorization: `Bearer ${token}` },
  });
  expect(contracts.ok()).toBe(true);
  const source = (await contracts.json()).items.find((item) => item.direction === "Upstream");
  expect(source).toBeTruthy();
  const keys: string[] = [];
  await loginInBrowserAs(page, TEST_USERS.superAdmin);
  await page.addInitScript(() => localStorage.setItem("nicon_lang", "en"));
  await page.route(new RegExp(`/api/(?:v1/)?contracts/${source.id}$`), (route) =>
    route.fulfill({
      json: {
        ...source,
        status: "Signed",
        currency: "VND",
        paymentMilestones: [
          {
            id: 1,
            order: 1,
            name: "Deposit",
            status: "Pending",
            percentValue: 100,
            amount: 150,
            receivedAmount: 0,
            remainingAmount: 150,
          },
        ],
      },
    }),
  );
  await page.route(new RegExp(`/api/(?:v1/)?contracts/${source.id}/receipts$`), async (route) => {
    if (route.request().method() === "GET") return route.fulfill({ json: [] });
    keys.push((await route.request().headerValue("idempotency-key")) ?? "");
    if (keys.length === 1) return route.abort();
    return route.fulfill({ json: {} });
  });
  await page.goto(`/admin/contracts/${source.id}?tab=schedule`);
  await page.getByTestId("record-receipt-1").click();
  const dialog = page.getByRole("dialog");
  await dialog.locator("#receipt-reference").fill("PT-RETRY");
  const save = dialog.locator('button[type="submit"]');
  await save.click();
  await expect(dialog.getByRole("alert")).toBeVisible();
  await save.click();
  await expect(dialog).not.toBeVisible();
  expect(keys).toHaveLength(2);
  expect(keys[0]).not.toBe("");
  expect(keys[1]).toBe(keys[0]);
});
