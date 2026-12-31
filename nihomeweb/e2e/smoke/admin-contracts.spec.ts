import type { Page } from "@playwright/test";
import { test, expect, TEST_USERS, actorId } from "../fixtures/auth";
import { approveVendor } from "../fixtures/vendors";

/** The filter fields sit behind one toolbar button; open it unless they already show. */
async function openFilters(page: Page) {
  const toggle = page.getByRole("button", { name: /^(Bộ lọc|Filters|筛选|絞り込み)( ?\d+)?$/ });
  if ((await toggle.getAttribute("aria-expanded")) !== "true") await toggle.click();
}

test("Finance primary-contract list is upstream-only and server-paginated", async ({
  page,
  loginInBrowserAs,
  baseURL,
}) => {
  await page.setViewportSize({ width: 768, height: 1024 });
  await loginInBrowserAs(page, TEST_USERS.accountant);
  const listResponse = page.waitForResponse((response) => {
    if (response.request().method() !== "GET") return false;
    const url = new URL(response.url());
    return (
      url.pathname.endsWith("/api/contracts") &&
      url.searchParams.get("direction") === "Upstream" &&
      url.searchParams.get("page") === "1" &&
      url.searchParams.get("pageSize") === "20"
    );
  });

  await page.goto(`${baseURL}/admin/finance/contracts`, { waitUntil: "domcontentloaded" });

  expect((await listResponse).ok()).toBe(true);
  await expect(
    page.getByRole("heading", {
      name: /Hợp đồng với khách hàng|Customer contracts|客户合同|顧客との契約/i,
    }),
  ).toBeVisible();
  await openFilters(page);
  await expect(page.locator("#c-owner")).toBeVisible();
  await expect(page.locator("#c-end-from")).toHaveAttribute(
    "aria-label",
    /Ngày kết thúc từ|End date from|结束日期起|終了日/,
  );
  await expect(page.locator("#c-end-to")).toHaveAttribute(
    "aria-label",
    /Ngày kết thúc đến|End date to|结束日期止|終了日/,
  );
  await expect(page.locator("#c-direction")).toHaveCount(0);
  await expect(page.locator("#c-vendor")).toHaveCount(0);
  await expect(page.locator("#c-sort-by")).toBeVisible();
  await expect(page.locator("#c-sort-direction")).toBeVisible();
  await expect
    .poll(() =>
      page.evaluate(
        () => document.documentElement.scrollWidth <= document.documentElement.clientWidth,
      ),
    )
    .toBe(true);
});

test("Finance receivables is a read-only projection of the contract registry", async ({
  page,
  loginInBrowserAs,
  baseURL,
}) => {
  await page.setViewportSize({ width: 1440, height: 900 });
  await loginInBrowserAs(page, TEST_USERS.superAdmin);
  await page.goto(`${baseURL}/admin/finance/contracts`, { waitUntil: "domcontentloaded" });

  await expect(
    page
      .locator("header")
      .getByRole("button", { name: /Thêm hợp đồng|New contract|新增合同|新規契約/i }),
  ).toHaveCount(0);
  await expect(
    page.getByText(/góc nhìn Tài chính|Finance view|财务视图|財務ビュー/i),
  ).toBeVisible();
  await expect(
    page.getByRole("link", {
      name: /Mở Sổ hợp đồng|Open Contract registry|打开合同台账|契約台帳を開く/i,
    }),
  ).toHaveAttribute("href", "/admin/contracts?direction=Upstream");
  await page.getByRole("button", { name: "CRM", exact: true }).click();
  await expect(page.locator('#admin-nav-group-crm a[href="/admin/contracts"]')).toHaveCount(1);
  await expect(
    page.locator('#admin-nav-group-finance a[href="/admin/finance/contracts"]'),
  ).toHaveCount(1);
  await expect(
    page.locator('#admin-nav-group-finance a[href="/admin/finance/input-contracts"]'),
  ).toHaveCount(0);

  const filteredResponse = page.waitForResponse((response) => {
    const url = new URL(response.url());
    return url.pathname.endsWith("/api/contracts") && url.searchParams.get("search") === "HD";
  });
  await page.locator("#c-search").fill("HD");
  expect((await filteredResponse).ok()).toBe(true);
  const endDateResponse = page.waitForResponse((response) => {
    const url = new URL(response.url());
    return (
      url.pathname.endsWith("/api/contracts") &&
      url.searchParams.get("endFrom")?.startsWith("2026-01-01")
    );
  });
  await openFilters(page);
  await page.locator("#c-end-from").fill("2026-01-01");
  expect((await endDateResponse).ok()).toBe(true);
  await expect(page).toHaveURL(/search=HD/);
  await expect(
    page.getByRole("columnheader", {
      name: /Còn phải thu theo hợp đồng|Still to collect by contract|合同应收余额|契約上の未回収額/i,
    }),
  ).toBeVisible();

  const row = page.locator('[data-testid^="contract-row-"]').first();
  await expect(row).toBeVisible();
  const contractId = (await row.getAttribute("data-testid"))?.replace("contract-row-", "");
  const detailResponse = page.waitForResponse((response) => {
    const url = new URL(response.url());
    return (
      response.request().method() === "GET" &&
      url.pathname.endsWith(`/api/contracts/${contractId}`) &&
      !url.searchParams.has("direction")
    );
  });
  await row.locator("td").nth(1).click();
  expect((await detailResponse).ok()).toBe(true);
  await expect(page).toHaveURL(new RegExp(`/admin/contracts/${contractId}\\?`));
  await expect(
    page.getByRole("tab", { name: /Lịch phải thu|Receivable schedule|应收计划|入金予定/i }),
  ).toBeVisible();
  await expect(page.getByRole("button", { name: /Sửa|Edit|编辑|編集/i }).first()).toBeVisible();
  const returnLink = page.locator('main a[href^="/admin/finance/contracts?"]').first();
  await expect(returnLink).toBeVisible();
  await returnLink.click();
  await expect(page).toHaveURL(/\/admin\/finance\/contracts\?search=HD.*endFrom=2026-01-01/);
  await expect(page.locator("#c-search")).toHaveValue("HD");
  await page.getByRole("tab", { name: /^(Phải trả|Payables|应付|買掛金)$/ }).click();
  await expect(page).toHaveURL(/\/admin\/finance\/input-contracts(\?|$)/);
});

test("Finance scope denies Sales and recovers from list API errors", async ({
  page,
  loginInBrowserAs,
  baseURL,
}) => {
  await loginInBrowserAs(page, TEST_USERS.sale);
  await page.goto(`${baseURL}/admin/finance/contracts`, { waitUntil: "domcontentloaded" });
  await expect(page.getByRole("heading", { name: "403" })).toBeVisible();

  await loginInBrowserAs(page, TEST_USERS.superAdmin);
  let attempts = 0;
  await page.route(/\/api\/(?:v1\/)?contracts\?.*$/, async (route) => {
    attempts += 1;
    if (attempts === 1) {
      await route.fulfill({
        status: 500,
        contentType: "application/json",
        body: JSON.stringify({ detail: "List unavailable" }),
      });
      return;
    }
    await route.fulfill({
      status: 200,
      contentType: "application/json",
      body: JSON.stringify({
        total: 0,
        page: 1,
        pageSize: 20,
        items: [],
        totalCurrentValue: 0,
        overdueContractCount: 0,
        dueSoonContractCount: 0,
      }),
    });
  });
  await page.goto(`${baseURL}/admin/finance/contracts`, { waitUntil: "domcontentloaded" });
  await expect(page.getByText("List unavailable")).toBeVisible();
  await page.getByRole("button", { name: /Thử lại|Retry|重试|再試行/i }).click();
  await expect(
    page.getByText(/Chưa có hợp đồng nào|No contracts yet|暂无合同|契約がありません/i),
  ).toBeVisible();
  await page.locator("#c-search").fill("NO-MATCH");
  await expect(
    page.getByText(
      /Không có hợp đồng nào khớp|No contracts match|没有符合|一致する契約はありません/i,
    ),
  ).toBeVisible();
});

test("Finance input-contract workspace keeps scope and edits only the financial schedule", async ({
  page,
  loginInBrowserAs,
  baseURL,
  api,
  loginAs,
}) => {
  const suffix = `${Date.now()}-${Math.random().toString(36).slice(2, 7)}`;
  const token = await loginAs(TEST_USERS.superAdmin);
  const headers = { Authorization: `Bearer ${token}` };
  const customerResponse = await api.post("/api/customers", {
    headers,
    data: {
      ownerUserId: actorId(headers),
      name: `Input contract customer ${suffix}`,
      type: "Individual",
      sourceCode: "referral",
      primaryContact: {
        fullName: "Project owner",
        phone: `09${Math.floor(10_000_000 + Math.random() * 89_999_999)}`,
        isPrimary: true,
      },
    },
  });
  expect(customerResponse.status(), await customerResponse.text()).toBe(201);
  const customerId = (await customerResponse.json()).id;
  const projectResponse = await api.post("/api/operational-projects", {
    headers,
    data: {
      projectManagerUserId: actorId(headers),
      name: `Input contract project ${suffix}`,
      customerId,
    },
  });
  expect(projectResponse.status(), await projectResponse.text()).toBe(201);
  const vendorResponse = await api.post("/api/vendors", {
    headers,
    data: {
      vendorCode: `IN-${suffix}`.slice(0, 50),
      companyName: `Input contract supplier ${suffix}`,
      vendorType: "Supplier",
      phone: `08${Math.floor(10_000_000 + Math.random() * 89_999_999)}`,
    },
  });
  expect(vendorResponse.status(), await vendorResponse.text()).toBe(201);
  const vendor = await approveVendor(api, await vendorResponse.json());
  const contractResponse = await api.post("/api/contracts", {
    headers,
    data: {
      ownerUserId: actorId(headers),
      customerId,
      operationalProjectId: (await projectResponse.json()).id,
      direction: "Downstream",
      type: "Supply",
      vendorId: vendor.id,
      value: 75_000_000,
      paymentMilestones: [
        {
          order: 1,
          name: "30% advance",
          percentValue: 30,
          dueDate: "2026-12-01T00:00:00Z",
          status: "Pending",
        },
        {
          order: 2,
          name: "70% on delivery",
          percentValue: 70,
          dueDate: "2027-01-15T00:00:00Z",
          status: "Pending",
        },
      ],
    },
  });
  expect(contractResponse.status(), await contractResponse.text()).toBe(201);
  const contract = await contractResponse.json();

  await page.setViewportSize({ width: 390, height: 844 });
  await loginInBrowserAs(page, TEST_USERS.accountant);
  const listResponse = page.waitForResponse((response) => {
    const url = new URL(response.url());
    return (
      response.request().method() === "GET" &&
      url.pathname.endsWith("/api/contracts") &&
      url.searchParams.get("direction") === "Downstream" &&
      url.searchParams.get("pageSize") === "20"
    );
  });
  await page.goto(`${baseURL}/admin/finance/input-contracts`, { waitUntil: "domcontentloaded" });
  expect((await listResponse).ok()).toBe(true);
  await expect(
    page.getByRole("heading", {
      name: /Hợp đồng với thầu phụ|Subcontractor and supplier contracts|分包商与供应商合同|下請・仕入先との契約/i,
    }),
  ).toBeVisible();
  await expect(page.locator("#c-direction")).toHaveCount(0);
  await openFilters(page);
  await expect(page.locator("#c-vendor")).toBeVisible();
  await expect(
    page
      .locator("header")
      .getByRole("button", { name: /Thêm hợp đồng|New contract|新增合同|新規契約/i }),
  ).toHaveCount(0);

  const filteredResponse = page.waitForResponse((response) => {
    const url = new URL(response.url());
    return (
      url.pathname.endsWith("/api/contracts") &&
      url.searchParams.get("direction") === "Downstream" &&
      url.searchParams.get("search") === contract.contractNumber
    );
  });
  await page.locator("#c-search").fill(contract.contractNumber);
  expect((await filteredResponse).ok()).toBe(true);
  const card = page.getByTestId(`contract-card-${contract.id}`);
  await expect(card).toContainText(vendor.companyName);
  const detailResponse = page.waitForResponse((response) => {
    const url = new URL(response.url());
    return (
      url.pathname.endsWith(`/api/contracts/${contract.id}`) && !url.searchParams.has("direction")
    );
  });
  await card.locator(":scope > a").click();
  expect((await detailResponse).ok()).toBe(true);
  await expect(page).toHaveURL(new RegExp(`/admin/contracts/${contract.id}\\?`));
  await expect(
    page.locator('main a[href^="/admin/finance/input-contracts?"]').first(),
  ).toBeVisible();
  await expect(page.getByRole("button", { name: /Sửa|Edit|编辑|編集/i })).toHaveCount(0);

  await page.getByRole("tab", { name: /Lịch phải (thu|trả)/ }).click();
  await page.getByTestId("contract-finance-schedule-edit").click();
  await expect(page.getByTestId("contract-finance-schedule-form")).toBeVisible();
  await expect
    .poll(() =>
      page.evaluate(
        () => document.documentElement.scrollWidth <= document.documentElement.clientWidth,
      ),
    )
    .toBe(true);
  await page.locator("#milestone-due-0").fill("2026-12-05");
  const scheduleResponse = page.waitForResponse(
    (response) =>
      response.request().method() === "PUT" &&
      new URL(response.url()).pathname.endsWith(`/api/contracts/${contract.id}/milestones`),
  );
  await page.getByTestId("contract-finance-schedule-save").click();
  expect((await scheduleResponse).ok()).toBe(true);
  await expect(page.getByTestId("contract-finance-schedule-form")).toHaveCount(0);

  await page.goto(`${baseURL}/admin/finance/input-contracts/${contract.id}`, {
    waitUntil: "domcontentloaded",
  });
  await expect(page).toHaveURL(
    new RegExp(`/admin/contracts/${contract.id}\\?returnTo=%2Fadmin%2Ffinance%2Finput-contracts`),
  );

  await loginInBrowserAs(page, TEST_USERS.superAdmin);
  await page.goto(`${baseURL}/admin/finance/input-contracts`, { waitUntil: "domcontentloaded" });
  await expect(
    page
      .locator("header")
      .getByRole("button", { name: /Thêm hợp đồng|New contract|新增合同|新規契約/i }),
  ).toHaveCount(0);
  await expect(
    page.getByRole("link", {
      name: /Mở Sổ hợp đồng|Open Contract registry|打开合同台账|契約台帳を開く/i,
    }),
  ).toHaveAttribute("href", "/admin/contracts?direction=Downstream");
});

test("Contract pagination and CSV export use every filtered API page", async ({
  page,
  loginInBrowserAs,
  baseURL,
}) => {
  await loginInBrowserAs(page, TEST_USERS.superAdmin);
  const exportRequests: string[] = [];
  const exportSearches: string[] = [];
  const exportPhases: string[] = [];
  await page.route(/\/api\/(?:v1\/)?contracts(?:\/export-data)?\?.*$/, async (route) => {
    const url = new URL(route.request().url());
    const requestedPage = Number(url.searchParams.get("page") ?? "1");
    const pageSize = Number(url.searchParams.get("pageSize") ?? "20");
    const isExport = url.pathname.endsWith("/export-data");
    const total = isExport ? 101 : 21;
    if (isExport) {
      exportRequests.push(url.pathname);
      exportSearches.push(url.searchParams.get("search") ?? "");
      exportPhases.push(url.searchParams.get("phase") ?? "");
    }
    const from = isExport ? 0 : (requestedPage - 1) * pageSize;
    const count = isExport ? total : Math.max(0, Math.min(pageSize, total - from));
    const items = Array.from({ length: count }, (_, index) => {
      const id = 700_000 + from + index + 1;
      const phaseFilter = url.searchParams.get("phase");
      const statusFilter = url.searchParams.get("status");
      const settled = !phaseFilter && !statusFilter && index >= 1 && index <= 3;
      return {
        id,
        contractNumber: `HD-PAGE-${String(id).padStart(6, "0")}`,
        customerId: 1,
        customerName: "Pagination customer",
        direction: settled && index === 2 ? "Downstream" : "Upstream",
        type: "DesignAndBuild",
        operationalProjectId: 1,
        operationalProjectCode: "PJ-PAGE",
        operationalProjectName: "Pagination project",
        ownerUserId: 1,
        ownerName: "Pagination owner",
        status:
          statusFilter ??
          (settled ? "Settled" : index === 0 || phaseFilter ? "InProgress" : "Draft"),
        phase:
          statusFilter === "Cancelled"
            ? null
            : settled
              ? "Completion"
              : index === 0 || phaseFilter
                ? "Execution"
                : "Negotiation",
        warrantyEndsOn: settled && index === 1 ? "2027-12-15" : null,
        signedDate: null,
        startDate: null,
        endDate: index === 0 ? "2020-01-01T00:00:00Z" : null,
        value: id,
        approvedVoTotal: index === 0 ? 45 : 0,
        currentValue: index === 0 ? id + 45 : id,
        nextPaymentDueDate: null,
        nextPaymentAmount: null,
        outstandingScheduledAmount: 0,
        overduePaymentMilestoneCount: 0,
        hasSignedScan: false,
        attachmentCount: 0,
        appendixCount: 0,
        createdAt: "2026-09-09T00:00:00Z",
        updatedAt: "2026-09-09T00:00:00Z",
        rowVersion: "AAAAAAAAB9M=",
        paymentMilestones: [],
      };
    });
    await route.fulfill({
      status: 200,
      contentType: "application/json",
      body: JSON.stringify({
        total,
        page: requestedPage,
        pageSize: isExport ? total : pageSize,
        statusCounts: { Cancelled: 1 },
        phaseCounts: { Execution: 21 },
        items,
      }),
    });
  });

  await page.addInitScript(() => localStorage.setItem("nicon_lang", "vi"));
  await page.goto(`${baseURL}/admin/contracts`, { waitUntil: "domcontentloaded" });
  await expect(page.getByTestId("contract-row-700001")).toBeVisible();
  await expect(page.getByTestId("contract-row-700001")).toContainText("700,046");
  await expect(page.getByTestId("contract-row-700001")).toContainText(
    /Đã quá hạn|Overdue|已逾期|期限超過/i,
  );
  await expect(page.getByTestId("contract-row-700001")).not.toContainText(
    /Sắp hết hạn|Ending soon|即将到期|終了間近/i,
  );
  await expect(page.getByTestId("contract-row-700002")).toContainText("Hoàn thành và bảo hành");
  await expect(page.getByTestId("contract-row-700002")).toContainText("15/12/2027");
  await expect(
    page.getByTestId("contract-row-700003").getByText("Hoàn thành", { exact: true }),
  ).toBeVisible();
  await expect(page.getByTestId("contract-row-700004")).toContainText("Chưa bắt đầu bảo hành");
  const phaseViews = page.getByRole("group", { name: "Giai đoạn" });
  await phaseViews.getByRole("button", { name: /Đã huỷ/ }).click();
  await expect(page).toHaveURL(/status=Cancelled/);
  await expect(page.getByTestId("contract-row-700001")).toContainText("Đã huỷ");
  await phaseViews.getByRole("button", { name: /Đang thực hiện/ }).click();
  await expect(page).toHaveURL(/phase=Execution/);
  const filteredListResponse = page.waitForResponse((response) => {
    const url = new URL(response.url());
    return (
      url.pathname.endsWith("/api/contracts") &&
      url.searchParams.get("search") === "HD-PAGE" &&
      url.searchParams.get("pageSize") === "20"
    );
  });
  await page.locator("#c-search").fill("HD-PAGE");
  await filteredListResponse;
  await page
    .getByRole("button", { name: /Sau|Next|下一个|次へ/i })
    .last()
    .click();
  await expect(page.getByTestId("contract-row-700021")).toBeVisible();

  const download = page.waitForEvent("download");
  await page
    .getByRole("button", { name: /Xuất Excel|Export Excel|导出 Excel|Excel エクスポート/i })
    .click();
  expect((await download).suggestedFilename()).toMatch(/^contracts-\d{4}-\d{2}-\d{2}\.csv$/);
  expect(exportRequests).toHaveLength(1);
  expect(exportRequests[0]).toMatch(/\/contracts\/export-data$/);
  expect(exportSearches).toEqual(["HD-PAGE"]);
  expect(exportPhases).toEqual(["Execution"]);
});

/**
 * SPA smoke for NIH-102 — /admin/contracts list page. Full API + RBAC
 * behaviour is covered by nihomebackend.integration.tests/ContractsControllerTests.
 * This spec verifies the SPA renders for SUPER_ADMIN with seeded sample rows
 * and the filter row is present.
 */
test("SPA renders /admin/contracts without console errors for SUPER_ADMIN", async ({
  page,
  loginInBrowserAs,
  baseURL,
  api,
  loginAs,
}) => {
  const suffix = `${Date.now()}-${Math.random().toString(36).slice(2, 7)}`;
  const token = await loginAs(TEST_USERS.superAdmin);
  const headers = { Authorization: `Bearer ${token}` };
  const customerResponse = await api.post("/api/customers", {
    headers,
    data: {
      ownerUserId: actorId(headers),
      name: `Contract editor customer ${suffix}`,
      type: "Individual",
      sourceCode: "marketing",
      primaryContact: {
        fullName: "Factory investor",
        phone: `09${Math.floor(10_000_000 + Math.random() * 89_999_999)}`,
        isPrimary: true,
      },
    },
  });
  expect(customerResponse.status(), await customerResponse.text()).toBe(201);
  const customerId = (await customerResponse.json()).id;
  const projectResponse = await api.post("/api/operational-projects", {
    headers,
    data: {
      projectManagerUserId: actorId(headers),
      name: `Contract editor project ${suffix}`,
      customerId,
    },
  });
  expect(projectResponse.status(), await projectResponse.text()).toBe(201);
  const contractResponse = await api.post("/api/contracts", {
    headers,
    data: {
      ownerUserId: actorId(headers),
      customerId,
      operationalProjectId: (await projectResponse.json()).id,
      direction: "Upstream",
      type: "DesignAndBuild",
      value: 1_000_000,
      scopeOfWork: "Editable draft for contract form regression",
    },
  });
  expect(contractResponse.status(), await contractResponse.text()).toBe(201);
  const editableContract = await contractResponse.json();
  const jsErrors: string[] = [];
  page.on("pageerror", (err) => jsErrors.push(err.message));

  await loginInBrowserAs(page, TEST_USERS.superAdmin);
  await page.goto(`${baseURL}/admin/contracts`, { waitUntil: "domcontentloaded" });

  await expect(
    page.getByRole("heading", { name: /Hợp đồng|Contracts|销售合同|販売契約/i }),
  ).toBeVisible();

  await expect(page.locator("#c-search")).toBeVisible();
  await expect(page.getByRole("group", { name: /Giai đoạn|Phase|阶段|フェーズ/ })).toBeVisible();
  await openFilters(page);
  const statusResponse = page.waitForResponse(
    (response) =>
      new URL(response.url()).pathname.endsWith("/api/contracts") &&
      new URL(response.url()).searchParams.get("status") === "Draft",
  );
  await page.locator("#c-status").click();
  await page.getByRole("option", { name: /^(Bản nháp|Draft|草稿|下書き)$/ }).click();
  await statusResponse;
  await expect(page.locator("#c-project")).toBeVisible();
  await expect(page.locator("#c-direction")).toBeVisible();
  await expect(page.locator("#c-type")).toBeVisible();
  await expect(page.locator("#c-vendor")).toBeVisible();

  await page.locator("#c-project").click();
  const projectOption = page.getByRole("option").filter({ hasText: /PJ-/ }).first();
  const filteredResponse = page.waitForResponse(
    (response) =>
      response.request().method() === "GET" &&
      response.url().includes("/api/contracts") &&
      /[?&]operationalProjectId=\d+/.test(response.url()),
  );
  await projectOption.click();
  expect((await filteredResponse).ok()).toBe(true);
  await page.locator("#c-project").click();
  await page
    .getByRole("option", {
      name: /Tất cả dự án|All operational projects|全部运营项目|すべての運用プロジェクト/i,
    })
    .click();

  await page
    .locator("header")
    .getByRole("button", { name: /Thêm hợp đồng|New contract|新增合同|新規契約/i })
    .click();
  await page.locator("#c-direction-form").click();
  await page
    .getByRole("option", {
      name: /Đầu vào - Đối tác|Mua vào|Downstream - Partner|Purchase – supplier\/subcontractor|下游 - 合作方|采购 – 供应商|下流 - パートナー|購入 – 仕入先/i,
    })
    .click();
  await expect(page.locator("#c-type-form")).toContainText(/Cung ứng|Supply|供应|供給/i);
  await expect(page.locator("#c-vendor-form")).toBeVisible();
  await page.locator("#c-direction-form").click();
  await page
    .getByRole("option", {
      name: /Đầu ra - Khách hàng|Bán ra|Upstream - Customer|Sale – owner\/customer|上游 - 客户|销售 – 业主|上流 - 顧客|販売 – 発注者/i,
    })
    .click();
  await expect(page.locator("#c-vendor-form")).toBeHidden();
  await page.getByRole("button", { name: /Huỷ|Hủy|Cancel|取消|キャンセル/i }).click();

  // Own the editable fixture: the newest shared row may be an immutable
  // RFQ-awarded contract created by another business pipeline.
  await page.locator("#c-search").fill(editableContract.contractNumber);
  const row = page.getByTestId(`contract-row-${editableContract.id}`);
  await expect(row).toBeVisible();
  const contractId = await row.getAttribute("data-testid");
  // A refetch can redraw the row under a resting pointer, which then sends no new hover event.
  await expect(async () => {
    await page.mouse.move(0, 0);
    await row.hover();
    await expect(row).toHaveAttribute("data-navigation-active", "true", { timeout: 1000 });
  }).toPass();
  await row
    .locator("[data-contract-actions]")
    .getByRole("button", { name: /Sửa|Edit|编辑|編集/i })
    .hover();
  await expect(row).toHaveAttribute("data-navigation-active", "false");
  const detailResponse = page.waitForResponse(
    (response) =>
      response.request().method() === "GET" &&
      new RegExp(`/api/(?:v1/)?contracts/${contractId?.replace("contract-row-", "")}$`).test(
        response.url(),
      ),
  );
  await row.locator("td").nth(1).click();
  expect((await detailResponse).ok()).toBe(true);

  await expect(page).toHaveURL(
    new RegExp(`/admin/contracts/${contractId?.replace("contract-row-", "")}\\?`),
  );

  const editButton = page.getByRole("button", { name: /Sửa|Edit|编辑|編集/i }).first();
  await expect(editButton).toBeVisible({ timeout: 15_000 });
  const contractNumber = await page.getByRole("heading", { level: 1 }).textContent();
  await editButton.click();
  const editForm = page.getByTestId("contract-inline-edit-form");
  await expect(editForm).toBeVisible();
  const numberInput = editForm.locator("#contract-detail-number");
  await numberInput.fill(`${contractNumber?.trim()}-cancelled`);
  await page.getByRole("button", { name: /Huỷ|Hủy|Cancel|取消|キャンセル/i }).click();
  await expect(editForm).toBeHidden();
  await expect(page.getByRole("heading", { level: 1 })).toContainText(contractNumber?.trim() ?? "");

  await editButton.click();
  await expect(editForm.locator("#contract-detail-project")).not.toHaveText(
    /Chọn dự án|Select operational project|选择运营项目|運用プロジェクトを選択/i,
  );
  const updateResponse = page.waitForResponse(
    (response) =>
      response.request().method() === "PUT" && /\/api\/contracts\/\d+$/.test(response.url()),
  );
  await page.getByRole("button", { name: /Lưu|Save|保存/i }).click();
  const response = await updateResponse;
  expect(
    response.ok(),
    `Contract update failed with ${response.status()}: ${await response.text()}`,
  ).toBe(true);
  await expect(editForm).toBeHidden();

  await page.getByRole("tab", { name: /Phụ lục|Variation orders|变更附录|変更契約/i }).click();
  await expect(
    page.getByText(/VO trong hệ thống|VO in the system|系统中的 VO|システム上のVO/i),
  ).toBeVisible();
  await expect(
    page.getByText(
      /Lưu trữ phụ lục đã duyệt sẽ loại khoản điều chỉnh|Archiving an approved appendix removes its adjustment|归档已批准的补充协议后|承認済みの契約付属書をアーカイブすると/i,
    ),
  ).toBeVisible();

  expect(jsErrors, `Unexpected JS errors: ${jsErrors.join("\n")}`).toHaveLength(0);
});

test("mobile contract card opens the complete contract detail", async ({
  page,
  loginInBrowserAs,
  baseURL,
}) => {
  await page.setViewportSize({ width: 390, height: 844 });
  await loginInBrowserAs(page, TEST_USERS.superAdmin);
  await page.goto(`${baseURL}/admin/contracts`, { waitUntil: "domcontentloaded" });

  const card = page.locator('[data-testid^="contract-card-"]').first();
  await expect(card).toBeVisible();
  const contractId = await card.getAttribute("data-testid");
  const cardLink = card.locator(":scope > a");
  // Compare the same layout frame: translations/sidebar reflow can occur
  // between two separate boundingBox protocol calls.
  await expect
    .poll(() =>
      card.evaluate((element) => {
        const link = element.querySelector(":scope > a");
        if (!link) return Number.POSITIVE_INFINITY;
        const cardBox = element.getBoundingClientRect();
        const linkBox = link.getBoundingClientRect();
        return Math.max(
          Math.abs(linkBox.width - cardBox.width),
          Math.abs(linkBox.height - cardBox.height),
        );
      }),
    )
    .toBeLessThanOrEqual(2);
  await card.getByRole("button", { name: /Sửa|Edit|编辑|編集/i }).hover();
  expect(await cardLink.evaluate((element) => element.matches(":hover"))).toBe(false);
  const detailResponse = page.waitForResponse(
    (response) =>
      response.request().method() === "GET" &&
      new RegExp(`/api/(?:v1/)?contracts/${contractId?.replace("contract-card-", "")}$`).test(
        response.url(),
      ),
  );
  await cardLink.click();
  expect((await detailResponse).ok()).toBe(true);

  await expect(page).toHaveURL(
    new RegExp(`/admin/contracts/${contractId?.replace("contract-card-", "")}\\?`),
  );
  // The detail's own way back; the closed phone sidebar is hidden from everyone.
  await expect(page.locator('main a[href^="/admin/contracts"]').first()).toBeVisible();
});

// A sale instalment is paid only by its receipts; a supplier instalment is still marked by hand.
test("paid supplier milestone date is suggested, customizable, and displayed", async ({
  page,
  loginInBrowserAs,
  baseURL,
}) => {
  const contractId = 455100;
  const jsErrors: string[] = [];
  page.on("pageerror", (error) => jsErrors.push(error.message));
  let actualPaymentDate: string | null = null;
  let status = "Pending";
  const contract = () => ({
    id: contractId,
    contractNumber: "HD-2026-4551",
    customerId: 1,
    customerName: "NICON",
    direction: "Downstream",
    type: "Supply",
    vendorId: 9,
    vendorCode: null,
    vendorName: null,
    operationalProjectId: null,
    opportunityId: null,
    opportunityTitle: null,
    quoteId: null,
    quoteCode: null,
    designProjectId: null,
    designProjectCode: null,
    designProjectName: null,
    designProjectCurrentStage: null,
    ownerUserId: 1,
    ownerName: "E2E Admin",
    status: "Signed",
    signedDate: "2026-08-01T00:00:00Z",
    startDate: null,
    endDate: null,
    value: 100_000_000,
    approvedVoTotal: 0,
    currentValue: 100_000_000,
    hasSignedScan: false,
    attachmentCount: 0,
    appendixCount: 0,
    scopeOfWork: null,
    note: null,
    createdAt: "2026-08-01T00:00:00Z",
    updatedAt: "2026-08-30T00:00:00Z",
    rowVersion: "AAAAAAAAB9M=",
    paymentMilestones: [
      {
        id: 1,
        order: 1,
        name: "Final payment",
        percentValue: 100,
        amount: 100_000_000,
        dueDate: "2026-08-20T00:00:00Z",
        actualPaymentDate,
        status,
        responsibleAccountantUserId: 77,
        responsibleAccountantName: "E2E Accountant",
        requestedAt: null,
        note: null,
        createdAt: "2026-08-01T00:00:00Z",
        updatedAt: "2026-08-30T00:00:00Z",
      },
    ],
  });

  await loginInBrowserAs(page, TEST_USERS.superAdmin);
  await page.route(/\/api\/(?:v1\/)?kpi\/eligible-users$/, (route) =>
    route.fulfill({
      status: 200,
      contentType: "application/json",
      body: JSON.stringify([
        { userId: 77, userName: "E2E Accountant", positionCode: "PROJECT_ACCOUNTING" },
      ]),
    }),
  );
  await page.route(new RegExp(`/api/(?:v1/)?contracts/${contractId}(?:/.*)?$`), async (route) => {
    const request = route.request();
    const path = new URL(request.url()).pathname;
    if (request.method() === "GET" && path.endsWith("/execution-progress")) {
      // The info tab loads this projection before the schedule tab is opened.
      // Returning the contract here breaks rendering because payment is required.
      await route.fulfill({
        json: {
          calculatedAt: "2026-08-30T00:00:00Z",
          work: null,
          qs: null,
          payment: {
            milestoneCount: 1,
            paidCount: status === "Paid" ? 1 : 0,
            requestedCount: status === "Requested" ? 1 : 0,
            scheduledAmount: 100_000_000,
            paidScheduledAmount: status === "Paid" ? 100_000_000 : 0,
          },
        },
      });
      return;
    }
    if (request.method() === "PATCH" && path.endsWith("/milestones/1/status")) {
      const payload = request.postDataJSON() as {
        status: string;
        actualPaymentDate: string | null;
        responsibleAccountantUserId: number;
      };
      status = payload.status;
      actualPaymentDate = payload.actualPaymentDate;
      expect(payload.responsibleAccountantUserId).toBe(77);
      await route.fulfill({
        status: 200,
        contentType: "application/json",
        body: JSON.stringify(contract()),
      });
      return;
    }
    if (request.method() === "GET" && path.endsWith("/appendices")) {
      await route.fulfill({ status: 200, contentType: "application/json", body: "[]" });
      return;
    }
    if (request.method() === "GET" && path.endsWith("/attachments")) {
      await route.fulfill({ status: 200, contentType: "application/json", body: "[]" });
      return;
    }
    if (request.method() === "GET" && path.endsWith("/timeline")) {
      await route.fulfill({ status: 200, contentType: "application/json", body: "[]" });
      return;
    }
    if (request.method() === "GET" && path.endsWith("/payment-demands")) {
      await route.fulfill({ status: 200, contentType: "application/json", body: "[]" });
      return;
    }
    await route.fulfill({
      status: 200,
      contentType: "application/json",
      body: JSON.stringify(contract()),
    });
  });

  await page.goto(`${baseURL}/admin/contracts/${contractId}?tab=progress`, {
    waitUntil: "domcontentloaded",
  });
  await expect(
    page.getByTestId("contract-execution-progress").locator('[aria-busy="false"]'),
  ).toBeVisible();
  await page
    .getByRole("tab", { name: /Lịch phải trả|Payable schedule|应付计划|支払予定/i })
    .click();
  await page
    .getByRole("button", { name: /Đánh dấu Đã thanh toán|Mark as Paid|标记为已付款|支払済にする/i })
    .click();

  const dateInput = page.locator("#contract-actual-payment-date");
  // The app suggests today in the configured time zone, not the browser's.
  const localToday = new Intl.DateTimeFormat("en-CA", { timeZone: "Asia/Ho_Chi_Minh" }).format(
    new Date(),
  );
  await expect(dateInput).toHaveValue(localToday);
  await dateInput.fill("2026-08-30");
  await page
    .getByRole("button", { name: /Xác nhận đã thanh toán|Confirm paid|确认已付款|支払済を確認/i })
    .click();

  await expect.poll(() => actualPaymentDate).toBe("2026-08-30T00:00:00.000Z");
  await expect(
    page.getByText(
      /Ngày thanh toán thực tế: 30\/0?8\/2026|Actual payment date: 30\/0?8\/2026|实际付款日期: 30\/0?8\/2026|実際の支払日: 30\/0?8\/2026/i,
    ),
  ).toBeVisible();

  await page.route(new RegExp("/api/(?:v1/)?users/me/permissions$"), (route) =>
    route.fulfill({
      status: 200,
      contentType: "application/json",
      body: JSON.stringify({
        role: "CONTRACT_VIEWER",
        roleId: null,
        permissions: ["crm.contracts.view"],
      }),
    }),
  );
  await page.reload({ waitUntil: "domcontentloaded" });
  await page
    .getByRole("tab", { name: /Lịch phải trả|Payable schedule|应付计划|支払予定/i })
    .click();
  await expect(
    page.getByRole("button", {
      name: /Sửa ngày thanh toán|Edit payment date|编辑付款日期|支払日を編集/i,
    }),
  ).toHaveCount(0);
  await expect(
    page.getByRole("button", {
      name: /Trả về Chưa yêu cầu|Revert to Pending|退回为待处理|未請求に戻す/i,
    }),
  ).toHaveCount(0);
  expect(jsErrors, `Unexpected JS errors: ${jsErrors.join("\n")}`).toEqual([]);
});

test("contract documents accept and upload multiple local files", async ({
  page,
  loginInBrowserAs,
  baseURL,
}) => {
  await loginInBrowserAs(page, TEST_USERS.superAdmin);
  await page.addInitScript(() => localStorage.setItem("nicon_lang", "vi"));
  await page.goto(`${baseURL}/admin/contracts`, { waitUntil: "domcontentloaded" });

  const row = page.locator('[data-testid^="contract-row-"]').first();
  await expect(row).toBeVisible();
  const rowTestId = await row.getAttribute("data-testid");
  const contractId = Number(rowTestId?.replace("contract-row-", ""));
  expect(contractId).toBeGreaterThan(0);

  const uploadedFiles: Array<Record<string, unknown>> = [];
  const attempts: { fileName: string; kind: string | undefined }[] = [];
  await page.route(`**/api/contracts/${contractId}/appendices`, (route) =>
    route.fulfill({
      json: [
        {
          id: 41,
          contractId,
          voNumber: 1,
          title: "First appendix",
          reason: "First change",
          status: "Draft",
          valueDelta: 10000,
        },
        {
          id: 42,
          contractId,
          voNumber: 2,
          title: "Second appendix",
          reason: "Approved change",
          status: "Approved",
          valueDelta: 20000,
        },
      ],
    }),
  );
  await page.route(`**/api/contracts/${contractId}/attachments`, async (route) => {
    const request = route.request();
    if (request.method() === "GET") {
      await route.fulfill({
        status: 200,
        contentType: "application/json",
        body: JSON.stringify(uploadedFiles),
      });
      return;
    }
    if (request.method() !== "POST") {
      await route.continue();
      return;
    }

    const multipartBody = request.postDataBuffer()?.toString("utf8") ?? "";
    const fileName = multipartBody.match(/filename="([^"]+)"/)?.[1] ?? "unknown.pdf";
    const kind = multipartBody.match(/name="kind"\r\n\r\n([^\r\n]+)/)?.[1];
    attempts.push({ fileName, kind });
    if (
      fileName === "contract-batch-two.pdf" &&
      attempts.filter((item) => item.fileName === fileName).length === 1
    ) {
      await route.fulfill({ status: 400, json: { message: "Upload failed once" } });
      return;
    }
    const attachment = {
      id: uploadedFiles.length + 1,
      contractId,
      kind,
      filePath: `/files/contracts/${fileName}`,
      originalFileName: fileName,
      fileSize: 32,
      contentType: "application/pdf",
      label: null,
      createdAt: new Date().toISOString(),
      uploadedByUserId: 1,
      uploadedByName: "E2E Admin",
    };
    uploadedFiles.push(attachment);
    await route.fulfill({
      status: 201,
      contentType: "application/json",
      body: JSON.stringify(attachment),
    });
  });

  await page.goto(`${baseURL}/admin/contracts/${contractId}`, { waitUntil: "domcontentloaded" });
  await page.getByRole("tab", { name: "Tài liệu", exact: true }).click();

  // The tab name gains a file count once something is saved.
  const documents = page.getByRole("tabpanel", { name: /^Tài liệu( \(\d+\))?$/ });
  const fileInput = documents.getByTestId("contract-attachment-files");
  await expect(fileInput).toHaveAttribute("multiple", "");
  await fileInput.setInputFiles({
    name: "invalid-contract.txt",
    mimeType: "text/plain",
    buffer: Buffer.from("unsupported"),
  });
  await expect(documents.getByRole("alert")).toContainText("invalid-contract.txt");
  expect(attempts).toHaveLength(0);
  await fileInput.setInputFiles([
    {
      name: "contract-batch-one.pdf",
      mimeType: "application/pdf",
      buffer: Buffer.from("%PDF-1.4\ncontract one\n%%EOF"),
    },
    {
      name: "contract-batch-two.pdf",
      mimeType: "application/pdf",
      buffer: Buffer.from("%PDF-1.4\ncontract two\n%%EOF"),
    },
  ]);

  await documents
    .getByRole("button", {
      name: /^(Upload file|Tải lên tài liệu|上传文件|ファイルをアップロード)$/i,
    })
    .click();

  const results = documents.getByTestId("contract-attachment-upload-results");
  const secondResult = results.getByRole("listitem").filter({
    has: page.getByText("contract-batch-two.pdf", { exact: true }),
  });
  const saved = documents.getByTestId("contract-attachment-saved-files");
  const firstSaved = saved.getByText("contract-batch-one.pdf", { exact: true });
  const secondSaved = saved.getByText("contract-batch-two.pdf", { exact: true });
  await expect(secondResult.getByText("Upload failed once", { exact: true })).toBeVisible();
  await expect(firstSaved).toBeVisible();
  await expect(secondSaved).toHaveCount(0);
  await documents.getByRole("combobox", { name: "Loại tài liệu", exact: true }).click();
  await page.getByRole("option", { name: "Bản scan hợp đồng đã ký", exact: true }).click();
  const retry = secondResult.getByRole("button", { name: "Thử lại", exact: true });
  await retry.click();
  await expect.poll(() => uploadedFiles.length).toBe(2);
  expect(attempts).toEqual([
    { fileName: "contract-batch-one.pdf", kind: "Supporting" },
    { fileName: "contract-batch-two.pdf", kind: "Supporting" },
    { fileName: "contract-batch-two.pdf", kind: "Supporting" },
  ]);
  await expect(secondSaved).toBeVisible();
  await expect(secondResult.getByText("Đã tải lên", { exact: true })).toBeVisible();
  await expect(retry).toHaveCount(0);

  const appendixLink = page.getByRole("link", { name: "#2 · Second appendix", exact: true });
  const appendix = documents.getByRole("listitem").filter({ has: appendixLink });
  await expect(appendix).toContainText(/Đã duyệt|Approved|已批准|承認済み/i);
  await appendix.getByRole("link").click();
  await expect(page).toHaveURL(/tab=appendices.*appendix=42/);
  const source = page.locator("#contract-appendix-42");
  await expect(source).toBeVisible();
  await expect(source).toBeFocused();
  await expect(source).toContainText("Second appendix");
});
