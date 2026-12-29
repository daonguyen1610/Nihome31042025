import { expect, test, TEST_USERS } from "../fixtures/auth";

const projectId = 710001;

const revisions = Array.from({ length: 12 }, (_, index) => {
  const revisionNumber = index + 1;
  return {
    id: 720000 + revisionNumber,
    operationalProjectId: projectId,
    upstreamContractId: 740001,
    upstreamContractNumber: "HD-CUSTOMER-001",
    revisionNumber,
    currency: "VND",
    status: revisionNumber % 2 === 0 ? "Approved" : "Draft",
    sourceTenderEstimateRevisionId: null,
    sourceContractAppendixId: null,
    costTotal: revisionNumber * 1_000_000,
    preparedByUserId: 1,
    preparedByName: `Preparer ${revisionNumber}`,
    submittedAt: null,
    approvedAt: revisionNumber % 2 === 0 ? "2026-09-01T00:00:00Z" : null,
    rejectedAt: null,
    decisionReason: null,
    isFinal: revisionNumber === 12,
    createdAt: `2026-08-${String(revisionNumber).padStart(2, "0")}T00:00:00Z`,
    updatedAt: `2026-09-${String(revisionNumber).padStart(2, "0")}T00:00:00Z`,
    rowVersion: `row-${revisionNumber}`,
    lines: [
      {
        id: 730000 + revisionNumber,
        itemCode: `MAT-${revisionNumber}`,
        description: `Material ${revisionNumber}`,
        unit: "m2",
        approvedQuantity: revisionNumber,
        budgetUnitPrice: 1_000_000,
        amount: revisionNumber * 1_000_000,
      },
    ],
  };
});

const project = {
  id: projectId,
  code: "PJ-BOQ-001",
  name: "BOQ Browser Project",
  customerId: 1,
  customerName: "NICON",
  projectManagerUserId: 1,
  projectManagerName: "Project Manager",
  status: "Active",
  startDate: null,
  endDate: null,
  opportunityCount: 0,
  quoteCount: 0,
  contractCount: 0,
  updatedAt: "2026-09-01T00:00:00Z",
};

// The execution BOQ hangs off the signed customer contract, so the project
// context carries one in-force upstream contract next to a downstream draft.
const upstreamContract = {
  id: 740001,
  contractNumber: "HD-CUSTOMER-001",
  direction: "Upstream",
  type: "DesignAndBuild",
  vendorId: null,
  vendorCode: null,
  vendorName: null,
  status: "InProgress",
  value: 20_000_000,
  approvedVoTotal: 0,
  currentValue: 20_000_000,
  paymentMilestoneCount: 0,
  paidMilestoneCount: 0,
  scheduledPaymentAmount: 0,
  paidPaymentAmount: 0,
  paymentProgressPercent: 0,
  signedDate: "2026-08-15T00:00:00Z",
  startDate: "2026-08-15",
  endDate: "2027-02-15",
};

const downstreamContract = {
  id: 740002,
  contractNumber: "PO-SUPPLIER-002",
  direction: "Downstream",
  type: "Supply",
  vendorId: 8,
  vendorCode: "V-008",
  vendorName: "Supplier Eight",
  status: "Draft",
  value: 8_000_000,
  approvedVoTotal: 0,
  currentValue: 8_000_000,
  paymentMilestoneCount: 0,
  paidMilestoneCount: 0,
  scheduledPaymentAmount: 0,
  paidPaymentAmount: 0,
  paymentProgressPercent: 0,
  signedDate: null,
  startDate: null,
  endDate: null,
};

const projectDetail = {
  ...project,
  contractCount: 2,
  note: null,
  designProjectId: null,
  designProjectCode: null,
  rowVersion: "project-row-version",
  createdAt: "2026-08-01T00:00:00Z",
  contractSummary: {
    activeContractCount: 2,
    upstreamContractCount: 1,
    upstreamCurrentValue: 20_000_000,
    downstreamContractCount: 1,
    downstreamCurrentValue: 8_000_000,
    scheduledPaymentAmount: 0,
    paidPaymentAmount: 0,
    paymentProgressPercent: 0,
  },
  opportunities: [],
  quotes: [],
  contracts: [upstreamContract, downstreamContract],
};

test("BOQ list filters, sorts, paginates, and exports within the selected project", async ({
  page,
  loginInBrowserAs,
  baseURL,
}) => {
  await loginInBrowserAs(page, TEST_USERS.superAdmin);
  await page.route(/\/api\/(?:v1\/)?operational-projects(?:\?.*)?$/, (route) =>
    route.fulfill({
      status: 200,
      contentType: "application/json",
      body: JSON.stringify({ total: 1, page: 1, pageSize: 200, items: [project] }),
    }),
  );
  await page.route(new RegExp(`/api/(?:v1/)?operational-projects/${projectId}/team$`), (route) =>
    route.fulfill({
      status: 200,
      contentType: "application/json",
      body: JSON.stringify({ operationalProjectId: projectId, members: [], assignments: [] }),
    }),
  );
  await page.route(
    new RegExp(`/api/(?:v1/)?operational-projects/${projectId}/procurement$`),
    (route) =>
      route.fulfill({
        status: 200,
        contentType: "application/json",
        body: JSON.stringify({
          boqRevisions: revisions,
          materialRequests: [],
          contractLines: [],
          receipts: [],
          issues: [],
          vendorRatings: [],
        }),
      }),
  );
  await page.route(/\/api\/(?:v1\/)?kpi\/eligible-users$/, (route) =>
    route.fulfill({ status: 200, contentType: "application/json", body: "[]" }),
  );
  await page.route(/\/api\/(?:v1\/)?contracts(?:\?.*)?$/, (route) =>
    route.fulfill({
      status: 200,
      contentType: "application/json",
      body: JSON.stringify({
        total: 2,
        page: 1,
        pageSize: 200,
        items: [upstreamContract, downstreamContract],
      }),
    }),
  );
  await page.route(
    new RegExp(
      `/api/(?:v1/)?operational-projects/${projectId}/procurement/boq-revisions/export(?:\\?.*)?$`,
    ),
    (route) =>
      route.fulfill({
        status: 200,
        contentType: "text/csv; charset=utf-8",
        headers: { "Content-Disposition": `attachment; filename="project-${projectId}-boq.csv"` },
        body: "Revision,Status,ItemCodes\r\n12,Approved,MAT-12\r\n",
      }),
  );
  await page.route(
    new RegExp(
      `/api/(?:v1/)?operational-projects/${projectId}/procurement/boq-revisions(?:\\?.*)?$`,
    ),
    (route) => {
      const url = new URL(route.request().url());
      const search = (url.searchParams.get("search") ?? "").toLowerCase();
      const status = url.searchParams.get("status");
      const sortDirection = url.searchParams.get("sortDirection") ?? "desc";
      const pageNumber = Number(url.searchParams.get("page") ?? 1);
      const pageSize = Number(url.searchParams.get("pageSize") ?? 10);
      let filtered = revisions.filter(
        (item) =>
          (!status || item.status === status) &&
          (!search ||
            `R${item.revisionNumber} ${item.preparedByName} ${item.lines[0].itemCode} ${item.lines[0].description}`
              .toLowerCase()
              .includes(search)),
      );
      filtered = [...filtered].sort((left, right) =>
        sortDirection === "asc"
          ? left.revisionNumber - right.revisionNumber
          : right.revisionNumber - left.revisionNumber,
      );
      const items = filtered
        .slice((pageNumber - 1) * pageSize, pageNumber * pageSize)
        .map((item) => ({
          ...item,
          lineCount: item.lines.length,
          itemCodes: item.lines.map((line) => line.itemCode),
          lines: undefined,
        }));
      return route.fulfill({
        status: 200,
        contentType: "application/json",
        body: JSON.stringify({ total: filtered.length, page: pageNumber, pageSize, items }),
      });
    },
  );

  const unrelatedLoads: string[] = [];
  page.on("request", (request) => {
    const path = new URL(request.url()).pathname;
    if (/\/procurement(?:\/(?:material-requests|warehouse-transactions|buyers))?$/.test(path))
      unrelatedLoads.push(path);
  });
  await page.goto(`${baseURL}/admin/procurement-control?projectId=${projectId}&tab=boq`, {
    waitUntil: "networkidle",
  });

  expect(unrelatedLoads).toEqual([]);
  const createButton = page.getByRole("button", {
    name: /Tạo phiên bản BOQ|Create BOQ revision|创建 BOQ 版本|BOQ改訂を作成/i,
  });
  await createButton.focus();
  await page.keyboard.press("Enter");
  await expect(page.getByRole("dialog")).toBeVisible();
  await page.keyboard.press("Escape");
  await expect(page.getByRole("dialog")).toBeHidden();
  await expect(createButton).toBeFocused();

  const table = page.getByRole("table");
  await expect(page.locator("#boq-search")).toBeVisible();
  await expect(page.getByText(/Trang 1\/2|Page 1\/2|第 1\/2 页|1\/2 ページ/i)).toBeVisible();
  await expect(table.getByRole("cell", { name: /^R12(?:\s|$)/ })).toBeVisible();
  await expect(table.getByText("R1", { exact: true })).toHaveCount(0);

  await page.getByRole("button", { name: /Sau|Next|下一页|次へ/i }).click();
  await expect(table.getByText("R1", { exact: true })).toBeVisible();

  const delayed = /boq-revisions\?.*search=MAT-11/;
  let release!: () => void;
  const gate = new Promise<void>((resolve) => {
    release = resolve;
  });
  await page.route(delayed, async (route) => {
    await gate;
    await route.fallback();
  });
  const oldRequest = page.waitForRequest(delayed);
  await page.locator("#boq-search").fill("MAT-11");
  await oldRequest;
  await page.locator("#boq-search").fill("MAT-12");
  await expect(table.getByRole("cell", { name: /^R12(?:\s|$)/ })).toBeVisible();
  const oldResponse = page.waitForResponse(delayed);
  release();
  await (await oldResponse).finished();
  await expect(table.getByRole("cell", { name: "R11", exact: true })).toHaveCount(0);

  await page.locator("#boq-search").fill("");
  await page.getByRole("button", { name: /^(Bộ lọc|Filters|筛选|絞り込み)/ }).click();
  await page.locator("#boq-status").click();
  await page.getByRole("option", { name: /^(Đã duyệt|Approved|已批准|承認済み)$/i }).click();
  await expect(table.locator("tbody tr")).toHaveCount(6);
  await expect(table.getByText(/Nháp|Draft|草稿|下書き/i)).toHaveCount(0);

  const download = page.waitForEvent("download");
  await page.getByRole("button", { name: /Xuất CSV|Export CSV|导出 CSV|CSVエクスポート/i }).click();
  await expect((await download).suggestedFilename()).toContain("project-");
});

test("BOQ detail keeps project context and safely edits a draft", async ({
  page,
  loginInBrowserAs,
  baseURL,
}) => {
  let currentRevision = { ...revisions[0], updatedAt: "2026-09-01T08:00:00Z" };
  let updatePayload: Record<string, unknown> | null = null;

  await loginInBrowserAs(page, TEST_USERS.superAdmin);
  await page.route(new RegExp(`/api/(?:v1/)?operational-projects/${projectId}$`), (route) =>
    route.fulfill({
      status: 200,
      contentType: "application/json",
      body: JSON.stringify(projectDetail),
    }),
  );
  await page.route(/\/api\/(?:v1\/)?contracts(?:\?.*)?$/, (route) =>
    route.fulfill({
      status: 200,
      contentType: "application/json",
      body: JSON.stringify({
        total: 2,
        page: 1,
        pageSize: 200,
        items: [upstreamContract, downstreamContract],
      }),
    }),
  );
  await page.route(
    new RegExp(
      `/api/(?:v1/)?operational-projects/${projectId}/procurement/boq-revisions/${currentRevision.id}$`,
    ),
    async (route) => {
      if (route.request().method() === "PUT") {
        updatePayload = route.request().postDataJSON() as Record<string, unknown>;
        expect(route.request().headers()["idempotency-key"]).toBeTruthy();
        expect(route.request().headers()["if-match"]).toContain(currentRevision.rowVersion);
        const lines = (updatePayload.lines as typeof currentRevision.lines).map((line, index) => ({
          ...line,
          id: currentRevision.lines[index]?.id ?? 739000 + index,
          amount: line.approvedQuantity * line.budgetUnitPrice,
        }));
        currentRevision = {
          ...currentRevision,
          currency: String(updatePayload.currency),
          lines,
          costTotal: lines.reduce((sum, line) => sum + line.amount, 0),
          rowVersion: "row-updated",
        };
      }
      await route.fulfill({
        status: 200,
        contentType: "application/json",
        body: JSON.stringify(currentRevision),
      });
    },
  );

  await page.goto(
    `${baseURL}/admin/procurement-control/projects/${projectId}/boq/${currentRevision.id}`,
    { waitUntil: "networkidle" },
  );

  await expect(
    page.getByRole("heading", { name: /Chi tiết BOQ R1|BOQ R1 details|BOQ R1 详情|BOQ R1 詳細/i }),
  ).toBeVisible();
  await expect(
    page.getByRole("navigation", { name: /Ngữ cảnh BOQ|BOQ context|BOQ 上下文|BOQコンテキスト/i }),
  ).toContainText("NICON");
  await expect(page.getByRole("link", { name: "HD-CUSTOMER-001" })).toBeVisible();
  await expect(page.getByRole("link", { name: "PO-SUPPLIER-002" })).toBeVisible();
  await expect(page.getByText("contracts.status.InProgress")).toHaveCount(0);
  await expect(page.getByText("contracts.status.Draft")).toHaveCount(0);
  await expect(page.getByRole("table")).toBeVisible();

  await page.getByRole("button", { name: /Sửa|Edit|编辑|編集/i }).click();
  await page.getByRole("button", { name: /Thêm dòng|Add line|添加明细|明細を追加/i }).click();
  await page.locator("#boq-edit-code-1").fill("mat-1");
  await page.getByRole("button", { name: /Lưu|Save|保存/i }).click();
  await expect(page.getByRole("alert")).toContainText(
    /Mã vật tư phải duy nhất|Item codes must be unique|物料编码必须唯一|品目コードは一意/i,
  );
  await expect(page.locator("#boq-edit-code-1")).toHaveValue("mat-1");

  await page.locator("#boq-edit-code-1").fill("MAT-NEW");
  await page.locator("#boq-edit-description-1").fill("New material");
  await page.locator("#boq-edit-unit-1").fill("item");
  await page.locator("#boq-edit-quantity-1").fill("2");
  await page.locator("#boq-edit-price-1").fill("500000");
  await page.getByRole("button", { name: /Lưu|Save|保存/i }).click();

  await expect.poll(() => updatePayload).not.toBeNull();
  await expect(page.locator("#boq-edit-code-1")).toHaveCount(0);
  await expect(page.getByRole("cell", { name: "MAT-NEW" })).toBeVisible();
  const total = page.getByTestId("boq-revision-total");
  const beforeFilter = await total.innerText();
  const added = page.getByRole("row").filter({ hasText: "MAT-NEW" });
  const share = added.getByTestId("boq-budget-share");
  await expect(share).toContainText("50%");
  const originalShare = await share.innerText();
  await page.getByTestId("boq-line-search").fill("MAT-NEW");
  await expect(page.getByRole("cell", { name: "MAT-1", exact: true })).toHaveCount(0);
  await expect(total).toHaveText(beforeFilter);
  expect(await share.innerText()).toBe(originalShare);
  await page.getByTestId("boq-line-search").clear();

  await page.route(/\/api\/(?:v1\/)?users\/me\/permissions$/, (route) =>
    route.fulfill({
      status: 200,
      contentType: "application/json",
      body: JSON.stringify({
        role: "PROCUREMENT_VIEWER",
        roleId: null,
        permissions: ["proc.boq.view"],
      }),
    }),
  );
  await page.route(new RegExp(`/api/(?:v1/)?operational-projects/${projectId}$`), (route) =>
    route.fulfill({ json: { ...projectDetail, contracts: [] } }),
  );
  await page.reload({ waitUntil: "networkidle" });
  await expect(
    page.getByRole("heading", { name: /Hợp đồng của dự án \(2\)|Project contracts \(2\)/ }),
  ).toBeVisible();
  await expect(
    page.getByText(/2 hợp đồng ngoài phạm vi xem|2 contracts are outside your viewing scope/),
  ).toBeVisible();
  await expect(page.getByText("HD-CUSTOMER-001", { exact: true })).toHaveCount(0);
  await expect(page.getByRole("button", { name: /Sửa|Edit|编辑|編集/i })).toHaveCount(0);
  await expect(page.getByRole("button", { name: /Trình duyệt|Submit|提交|提出/i })).toHaveCount(0);

  for (const viewport of [
    { width: 768, height: 1024 },
    { width: 390, height: 844 },
  ]) {
    await page.setViewportSize(viewport);
    await page.reload({ waitUntil: "networkidle" });
    await expect(
      page.getByRole("heading", {
        name: /Chi tiết BOQ R1|BOQ R1 details|BOQ R1 详情|BOQ R1 詳細/i,
      }),
    ).toBeVisible();
    await expect(
      page.getByRole("navigation", {
        name: /Ngữ cảnh BOQ|BOQ context|BOQ 上下文|BOQコンテキスト/i,
      }),
    ).toBeVisible();
    await expect(page.locator('[data-testid^="boq-line-card-"]').first()).toBeVisible();
    // The lines stack into blocks on a phone, so the column headings go.
    await expect(page.getByRole("columnheader").first()).toBeVisible({
      visible: viewport.width >= 768,
    });
    expect(
      await page.evaluate(
        () => document.documentElement.scrollWidth <= document.documentElement.clientWidth,
      ),
    ).toBe(true);
  }
});

test("BOQ register browses all projects and sends filters and pagination to the server", async ({
  page,
  loginInBrowserAs,
}) => {
  await loginInBrowserAs(page, TEST_USERS.superAdmin);
  const requests: URLSearchParams[] = [];
  await page.route(/\/api\/(?:v1\/)?procurement\/registers\/boq\?/, async (route) => {
    const query = new URL(route.request().url()).searchParams;
    requests.push(query);
    const pageNumber = Number(query.get("page"));
    await route.fulfill({
      json: {
        items: [
          {
            id: 720001,
            projectId,
            projectCode: "PJ-BOQ-001",
            projectName: "BOQ Project",
            code: pageNumber === 2 ? "R2" : "R1",
            status: "Approved",
            updatedAt: "2026-09-01T00:00:00Z",
          },
        ],
        total: 21,
        page: pageNumber,
        pageSize: 20,
        statusOptions: ["Approved"],
      },
    });
  });

  await page.goto("/admin/procurement-control?tab=boq");
  const project = page.getByTestId("procurement-project-filter");
  await expect(project).toContainText(/Tất cả dự án|All projects|所有项目|すべてのプロジェクト/i);
  await expect(
    page.getByTestId("procurement-register").getByRole("link", { name: "R1" }),
  ).toHaveAttribute("href", `/admin/procurement-control/projects/${projectId}/boq/720001`);
  const headers = page.getByTestId("procurement-register").getByRole("columnheader");
  await expect(headers).toHaveCount(4);
  await expect(headers.first()).toHaveText(/Mã BOQ|BOQ code/i);
  await expect(headers.nth(1)).toHaveText(/Dự án vận hành|Operational project/i);
  expect(requests[0].has("projectId")).toBe(false);
  await page.getByTestId("pagination-next").click();
  await expect(
    page.getByTestId("procurement-register").getByRole("link", { name: "R2" }),
  ).toBeVisible();
  await page.getByRole("searchbox").fill("R1");
  await expect.poll(() => requests.at(-1)?.get("search")).toBe("R1");
  await expect(
    page.getByTestId("procurement-register").getByRole("link", { name: "R1" }),
  ).toBeVisible();
  const searched = requests.filter((request) => request.get("search") === "R1");
  expect(searched.length).toBeGreaterThan(0);
  expect(searched.every((request) => request.get("page") === "1")).toBe(true);
});
