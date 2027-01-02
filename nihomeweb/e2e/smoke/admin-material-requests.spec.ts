import { expect, test, TEST_USERS } from "../fixtures/auth";
import { personOption } from "../fixtures/people";

const projectId = 180001;
const request = {
  id: 180101,
  operationalProjectId: projectId,
  code: "MR-0180",
  status: "Submitted",
  siteRequesterUserId: 11,
  siteRequesterName: "Site Requester",
  responsibleSiteUserId: 12,
  responsibleSiteUserName: "Site Engineer",
  assignedProcurementUserId: 13,
  assignedProcurementUserName: "Procurement Owner",
  requiredAt: "2026-09-15T08:00:00Z",
  note: "Cement for foundation",
  submittedAt: "2026-09-07T08:00:00Z",
  approvedAt: null,
  fulfilledAt: null,
  decisionReason: null,
  rowVersion: "AAAAAAAAB9M=",
  lines: [
    {
      id: 180201,
      projectBoqLineId: 180301,
      itemCode: "MAT-CEMENT",
      description: "Portland cement",
      unit: "kg",
      requestedQuantity: 40,
      receivedQuantity: 15,
      boqApprovedQuantity: 100,
      boqRemainingQuantity: 60,
      boqUsageLevel: "Orange",
    },
  ],
};

test("material request list filters and exports within the selected project on mobile", async ({
  page,
  loginInBrowserAs,
  baseURL,
}) => {
  const appUrl = baseURL ?? "http://localhost:5043";
  const listQueries: URL[] = [];
  let workspaceRequests = 0;
  let listFails = false;
  let createPayload: Record<string, unknown> | null = null;
  const errors: string[] = [];
  const warnings: string[] = [];
  page.on("pageerror", (error) => errors.push(error.message));
  page.on("console", (message) => {
    const text = message.text();
    if (
      message.type() === "error" &&
      !text.includes("WebSocket") &&
      !text.includes("status of 404")
    )
      errors.push(text);
    if (message.type() === "warning" && text.includes("uncontrolled to controlled"))
      warnings.push(text);
  });
  await page.setViewportSize({ width: 390, height: 844 });
  await loginInBrowserAs(page, TEST_USERS.superAdmin);
  if (page.url() === "about:blank") await page.goto(appUrl, { waitUntil: "domcontentloaded" });
  await page.evaluate(() => localStorage.setItem("nicon_lang", "en"));

  await page.route(/\/api\/(?:v1\/)?operational-projects\?.*/, (route) => {
    const requestedPage = Number(new URL(route.request().url()).searchParams.get("page") ?? 1);
    return route.fulfill({
      status: 200,
      contentType: "application/json",
      body: JSON.stringify({
        total: 101,
        page: requestedPage,
        pageSize: 100,
        items:
          requestedPage === 1
            ? [{ id: projectId, code: "PJ-0180", name: "Foundation Project" }]
            : [{ id: 180002, code: "PJ-0181", name: "Second Page Project" }],
      }),
    });
  });
  await page.route(
    new RegExp(`/api/(?:v1/)?operational-projects/${projectId}/procurement/buyers$`),
    (route) =>
      route.fulfill({
        status: 200,
        contentType: "application/json",
        // The buyer picker lists only this endpoint: holders of the buyer permission.
        body: JSON.stringify([
          {
            userId: request.assignedProcurementUserId,
            userName: request.assignedProcurementUserName,
          },
        ]),
      }),
  );
  // The mocked project does not exist on the server, so its cost plan is mocked too.
  await page.route(
    new RegExp(`/api/(?:v1/)?operational-projects/${projectId}/procurement/cost-plan$`),
    (route) =>
      route.fulfill({
        status: 200,
        contentType: "application/json",
        body: JSON.stringify({
          state: "NoContract",
          projectCode: "PJ-0180",
          projectName: "Foundation Project",
          originalAmount: null,
          currentAmount: null,
          unconfirmedAmount: null,
          projectedAmount: null,
          usdVndRate: 25000,
          staleMrBoq: false,
          lines: [],
          unallocated: [],
        }),
      }),
  );
  await page.route(
    new RegExp(`/api/(?:v1/)?operational-projects/${projectId}/procurement$`),
    (route) => {
      workspaceRequests += 1;
      return route.fulfill({
        status: 200,
        contentType: "application/json",
        body: JSON.stringify({
          boqRevisions: [
            {
              id: 180401,
              operationalProjectId: projectId,
              revisionNumber: 1,
              currency: "VND",
              status: "Approved",
              costTotal: 1000,
              preparedByUserId: 11,
              preparedByName: "Site Requester",
              isFinal: true,
              createdAt: "2026-09-01T08:00:00Z",
              rowVersion: "AAAAAAAAB9M=",
              lines: request.lines.map((line) => ({
                id: line.projectBoqLineId,
                itemCode: line.itemCode,
                description: line.description,
                unit: line.unit,
                approvedQuantity: line.boqApprovedQuantity,
                budgetUnitPrice: 10,
                amount: 1000,
              })),
            },
          ],
          materialRequests: [],
          contractLines: [],
          receipts: [],
          issues: [],
          vendorRatings: [],
        }),
      });
    },
  );
  await page.route(
    new RegExp(
      `/api/(?:v1/)?operational-projects/${projectId}/procurement/boq-revisions(?:\\?.*)?$`,
    ),
    (route) =>
      route.fulfill({
        status: 200,
        contentType: "application/json",
        body: JSON.stringify({ total: 0, page: 1, pageSize: 10, items: [] }),
      }),
  );
  await page.route(
    new RegExp(
      `/api/(?:v1/)?operational-projects/${projectId}/procurement/warehouse-transactions(?:\\?.*)?$`,
    ),
    (route) =>
      route.fulfill({
        status: 200,
        contentType: "application/json",
        body: JSON.stringify({ total: 0, page: 1, pageSize: 20, items: [], stock: [] }),
      }),
  );
  await page.route(new RegExp(`/api/(?:v1/)?operational-projects/${projectId}/team$`), (route) =>
    route.fulfill({
      status: 200,
      contentType: "application/json",
      body: JSON.stringify({
        operationalProjectId: projectId,
        canManage: false,
        roleDefinitions: [],
        moduleOptions: [],
        disciplineOptions: [],
        members: [
          {
            id: 180501,
            userId: request.assignedProcurementUserId,
            userName: request.assignedProcurementUserName,
            email: "procurement@example.com",
            position: "Procurement",
            startedAt: "2026-09-01T08:00:00Z",
            isActive: true,
            source: "Manual",
            roles: [],
            rowVersion: "AAAAAAAAB9M=",
          },
        ],
        assignments: [],
      }),
    }),
  );
  await page.route(/\/api\/(?:v1\/)?kpi\/eligible-users$/, (route) =>
    route.fulfill({
      status: 200,
      contentType: "application/json",
      body: JSON.stringify([
        {
          userId: request.assignedProcurementUserId,
          userName: request.assignedProcurementUserName,
        },
      ]),
    }),
  );
  await page.route(
    new RegExp(`/api/(?:v1/)?operational-projects/${projectId}/procurement/material-requests.*`),
    (route) => {
      if (route.request().method() === "POST") {
        createPayload = route.request().postDataJSON() as Record<string, unknown>;
        return route.fulfill({
          status: 201,
          contentType: "application/json",
          body: JSON.stringify({
            ...request,
            id: 180103,
            code: "MR-0181",
            status: "Draft",
            siteRequesterUserId: 1,
            siteRequesterName: "Super Admin",
            responsibleSiteUserId: 1,
            responsibleSiteUserName: "Super Admin",
            requestedAt: null,
            createdAt: "2026-09-08T08:00:00Z",
            updatedAt: "2026-09-08T08:00:00Z",
            rowVersion: "create-row",
          }),
        });
      }
      listQueries.push(new URL(route.request().url()));
      if (listFails)
        return route.fulfill({
          status: 500,
          contentType: "application/json",
          body: JSON.stringify({ message: "Material request list unavailable" }),
        });
      return route.fulfill({
        status: 200,
        contentType: "application/json",
        body: JSON.stringify({
          total: 21,
          page: Number(new URL(route.request().url()).searchParams.get("page") ?? 1),
          pageSize: 20,
          items: [request],
          currentApprovedBoq: {
            revisionId: 180401,
            revisionNumber: 1,
            lines: [
              {
                id: request.lines[0].projectBoqLineId,
                itemCode: request.lines[0].itemCode,
                description: request.lines[0].description,
                unit: request.lines[0].unit,
                approvedQuantity: request.lines[0].boqApprovedQuantity,
                remainingQuantity: request.lines[0].boqRemainingQuantity,
                boqUsageLevel: "Orange",
              },
            ],
          },
        }),
      });
    },
  );

  await page.goto(`${appUrl}/admin/procurement-control?projectId=${projectId}`, {
    waitUntil: "networkidle",
  });
  await page.getByRole("tab", { name: /Material requests/ }).click();
  expect(new URL(page.url()).searchParams.get("projectId")).toBe(String(projectId));
  expect(new URL(page.url()).searchParams.get("tab")).toBe("requests");

  expect(errors).toEqual([]);
  expect(warnings).toEqual([]);
  await expect(page.getByTestId("material-request-list-toolbar")).toBeVisible();
  await page.getByRole("button", { name: /^Filters/ }).click();
  await expect(page.getByText("Required from", { exact: true })).toBeVisible();
  await expect(page.getByText("Required to", { exact: true })).toBeVisible();
  await expect(page.getByRole("button", { name: "Toggle required-date order" })).toContainText(
    "Required at",
  );
  const requestCard = page.locator("article").filter({ hasText: "MR-0180" });
  await expect(requestCard.getByRole("heading", { name: "MR-0180" })).toBeVisible();
  await expect(requestCard.getByText(/Received quantity: 15.*BOQ remaining: 60/)).toBeVisible();
  await expect(requestCard.getByText(/95% used including pending/)).toBeVisible();
  await expect(requestCard.getByRole("link", { name: "View details" })).toHaveAttribute(
    "href",
    `/admin/procurement-control/projects/${projectId}/material-requests/${request.id}`,
  );
  await expect(requestCard.getByRole("button", { name: "Submit" })).toHaveCount(0);
  await page.getByRole("button", { name: "Create request" }).click();
  await page.getByRole("dialog").getByRole("combobox", { name: "BOQ item" }).click();
  await expect(
    page.getByRole("option", { name: /MAT-CEMENT.*60 remaining.*95% used including pending/ }),
  ).toBeVisible();
  await page.getByRole("option", { name: /MAT-CEMENT.*60 remaining/ }).click();
  const sitePicker = page.locator("#request-site-user");
  await sitePicker.click();
  await personOption(page, "Super Admin").click();
  await expect(sitePicker).toBeFocused();
  const buyerPicker = page.getByRole("dialog").getByRole("combobox", { name: "Procurement owner" });
  await buyerPicker.click();
  await expect(buyerPicker).toHaveAttribute("aria-expanded", "true");
  await expect(personOption(page, "Super Admin")).toHaveCount(0);
  await personOption(page, "Procurement Owner").click();
  const requiredAt = page.locator("#request-required-at");
  expect(new Date(await requiredAt.inputValue()).getTime()).toBeGreaterThan(Date.now());
  const createQuantity = page.getByRole("dialog").getByRole("textbox", { name: "Quantity" });
  const overLimit = page
    .getByRole("dialog")
    .getByText(/wait for an approved variation order|chờ phát sinh \(VO\) được duyệt/i);
  await createQuantity.fill("60");
  await expect(overLimit).toBeHidden();
  // Over the BOQ: warned, and the draft still saves. The split is confirmed at submit.
  await createQuantity.fill("61");
  await expect(overLimit).toBeVisible();
  await page.getByRole("button", { name: "Create draft" }).click();
  await expect.poll(() => createPayload).not.toBeNull();
  expect(createPayload).toMatchObject({
    responsibleSiteUserId: 1,
    assignedProcurementUserId: request.assignedProcurementUserId,
    lines: [{ projectBoqLineId: request.lines[0].projectBoqLineId, requestedQuantity: 61 }],
  });
  await expect(page.getByRole("dialog", { name: "Create material request" })).toBeHidden();
  expect(warnings).toEqual([]);
  await page.getByPlaceholder("Search code, note, user, or BOQ item...").fill("cement");
  await page.getByRole("combobox", { name: "Status" }).click();
  await expect(page.getByRole("option", { name: "Awaiting site check" })).toBeVisible();
  await expect(page.getByRole("option", { name: "Returned for revision" })).toBeVisible();
  await page.getByRole("option", { name: "Submitted" }).click();
  const ownerFilter = page.getByRole("combobox", { name: "Procurement owner" });
  await ownerFilter.click();
  await personOption(page, "Procurement Owner").click();
  await expect(ownerFilter.getByText("Procurement Owner", { exact: true })).toBeVisible();
  await expect
    .poll(() => listQueries.at(-1)?.searchParams.get("assignedProcurementUserId"))
    .toBe(String(request.assignedProcurementUserId));
  await page.getByLabel("Required from").fill("2026-09-10");
  await page.getByLabel("Required to").fill("2026-09-20");
  await expect
    .poll(() => Object.fromEntries(listQueries.at(-1)?.searchParams ?? []))
    .toMatchObject({
      search: "cement",
      status: "Submitted",
      assignedProcurementUserId: String(request.assignedProcurementUserId),
      requiredFrom: "2026-09-10",
      requiredTo: "2026-09-20",
    });

  await page
    .getByTestId("material-request-list-toolbar")
    .getByRole("button", { name: "Next" })
    .click();
  await expect.poll(() => listQueries.at(-1)?.searchParams.get("page")).toBe("2");

  const downloadPromise = page.waitForEvent("download");
  await page.getByRole("button", { name: /Export/i }).click();
  const download = await downloadPromise;
  expect(download.suggestedFilename()).toContain(`material-requests-project-${projectId}`);

  const requestsBeforeRefresh = listQueries.length;
  await page.getByRole("button", { name: "Refresh data" }).click();
  await expect.poll(() => listQueries.length).toBeGreaterThan(requestsBeforeRefresh);
  expect(workspaceRequests).toBe(0);
  expect(Object.fromEntries(listQueries.at(-1)?.searchParams ?? [])).toMatchObject({
    search: "cement",
    status: "Submitted",
    assignedProcurementUserId: String(request.assignedProcurementUserId),
    requiredFrom: "2026-09-10",
    requiredTo: "2026-09-20",
    page: "2",
  });

  listFails = true;
  await page.getByRole("button", { name: "Refresh data" }).click();
  await expect(page.getByRole("button", { name: "Retry" })).toBeVisible();
  listFails = false;
  await page.getByRole("button", { name: "Retry" }).click();
  await expect(requestCard.getByRole("heading", { name: "MR-0180" })).toBeVisible();

  const overflow = await page.evaluate(
    () => document.documentElement.scrollWidth > document.documentElement.clientWidth,
  );
  expect(overflow).toBe(false);
  await page.setViewportSize({ width: 768, height: 1024 });
  const tabletOverflow = await page.evaluate(
    () => document.documentElement.scrollWidth > document.documentElement.clientWidth,
  );
  expect(tabletOverflow).toBe(false);
  await expect(page.getByText("Required from", { exact: true })).toBeVisible();
  await expect(page.getByText("Required to", { exact: true })).toBeVisible();
});

test("MR-only user creates from limited BOQ context without BOQ access", async ({
  page,
  loginInBrowserAs,
  baseURL,
}) => {
  const appUrl = baseURL ?? "http://localhost:5043";
  let boqEndpointRequests = 0;
  await loginInBrowserAs(page, TEST_USERS.superAdmin);
  await page.route(/\/api\/(?:v1\/)?users\/me\/permissions$/, (route) =>
    route.fulfill({
      status: 200,
      contentType: "application/json",
      body: JSON.stringify({
        role: "MR_ONLY",
        roleId: 901,
        permissions: ["proc.material-requests.view", "proc.material-requests.manage"],
      }),
    }),
  );
  await page.route(/\/api\/(?:v1\/)?operational-projects\?.*/, (route) =>
    route.fulfill({
      status: 200,
      contentType: "application/json",
      body: JSON.stringify({
        total: 1,
        page: 1,
        pageSize: 100,
        items: [{ id: projectId, code: "PJ-0180", name: "Foundation Project" }],
      }),
    }),
  );
  await page.route(
    new RegExp(`/api/(?:v1/)?operational-projects/${projectId}/procurement/boq-revisions`),
    (route) => {
      boqEndpointRequests += 1;
      return route.fulfill({
        status: 403,
        contentType: "application/json",
        body: JSON.stringify({ message: "Forbidden" }),
      });
    },
  );
  await page.route(new RegExp(`/api/(?:v1/)?operational-projects/${projectId}/team$`), (route) =>
    route.fulfill({
      status: 200,
      contentType: "application/json",
      body: JSON.stringify({
        operationalProjectId: projectId,
        canManage: false,
        roleDefinitions: [],
        moduleOptions: [],
        disciplineOptions: [],
        members: [],
        assignments: [],
      }),
    }),
  );
  await page.route(/\/api\/(?:v1\/)?kpi\/eligible-users$/, (route) =>
    route.fulfill({ status: 200, contentType: "application/json", body: "[]" }),
  );
  await page.route(/\/api\/(?:v1\/)?contracts(?:\?.*)?$/, (route) =>
    route.fulfill({ status: 403, contentType: "application/json", body: "{}" }),
  );
  await page.route(
    new RegExp(`/api/(?:v1/)?operational-projects/${projectId}/procurement/material-requests.*`),
    (route) =>
      route.fulfill({
        status: 200,
        contentType: "application/json",
        body: JSON.stringify({
          total: 0,
          page: 1,
          pageSize: 20,
          items: [],
          currentApprovedBoq: {
            revisionId: 180401,
            revisionNumber: 1,
            lines: [
              {
                id: 180301,
                itemCode: "MAT-CEMENT",
                description: "Portland cement",
                unit: "kg",
                approvedQuantity: 100,
                remainingQuantity: 60,
              },
            ],
          },
        }),
      }),
  );

  await page.goto(`${appUrl}/admin/procurement-control?projectId=${projectId}&tab=requests`, {
    waitUntil: "networkidle",
  });

  await expect(
    page.getByRole("tab", { name: /Yêu cầu vật tư|Material requests|材料申请|資材依頼/i }),
  ).toHaveAttribute("data-state", "active");
  await expect(page.getByRole("tab", { name: /Dự chi|Cost plan|支出计划|支出計画/i })).toHaveCount(
    0,
  );
  await page
    .getByRole("button", { name: /Tạo yêu cầu|Create request|创建申请|依頼を作成/i })
    .click();
  await page
    .getByText(/Hạng mục BOQ|BOQ item|BOQ 项目|BOQ品目/i, { exact: true })
    .locator("..")
    .getByRole("combobox")
    .click();
  await expect(
    page.getByRole("option", { name: /MAT-CEMENT.*(?:Còn 60|60 remaining|剩余 60|残り 60)/i }),
  ).toBeVisible();
  expect(boqEndpointRequests).toBe(0);
});

test("material request detail edits safely and completes its workflow", async ({
  page,
  loginInBrowserAs,
  baseURL,
}) => {
  const requestId = 180102;
  let failUpdate = true;
  const excess = { boqLineId: 180301, itemCode: "MAT-CEMENT", unit: "kg", requested: 61 };
  let excessRows = [{ ...excess, sent: 60, waiting: 1 }];
  let firstSubmitKey: string | undefined;
  let detail = {
    ...request,
    id: requestId,
    code: "MR-DETAIL-0180",
    status: "Draft",
    siteRequesterUserId: 1,
    siteRequesterName: "Super Admin",
    canDecide: false,
    requestedAmount: 150_000_000,
    approvalLimit: 100_000_000,
    requiresBoardApproval: false,
    requiredAt: "2099-09-20T08:00:00Z",
    submittedAt: null as string | null,
    submittedByUserId: null as number | null,
    submittedByName: null as string | null,
    approvedAt: null as string | null,
    approvedByUserId: null as number | null,
    approvedByName: null as string | null,
    rejectedAt: null as string | null,
    rejectedByUserId: null as number | null,
    rejectedByName: null as string | null,
    fulfilledAt: null as string | null,
    cancelledAt: null as string | null,
    decisionReason: null as string | null,
    waitingForVariation: false,
    waitingSourceCode: null,
    createdAt: "2026-09-08T08:00:00Z",
    updatedAt: "2026-09-08T08:00:00Z",
    rowVersion: "detail-row-1",
    operationalProjectCode: "PJ-0180",
    operationalProjectName: "Foundation Project",
    customerId: 1,
    customerName: "NICON",
    contracts: [
      {
        id: 880001,
        contractNumber: "HD-CUSTOMER-0180",
        direction: "Upstream",
        type: "DesignAndBuild",
        vendorId: null,
        vendorName: null,
        status: "InProgress",
      },
      {
        id: 880002,
        contractNumber: "PO-SUPPLIER-0180",
        direction: "Downstream",
        type: "Supply",
        vendorId: 8,
        vendorName: "Supplier Eight",
        status: "Draft",
      },
    ],
    lines: [{ ...request.lines[0], id: 180202, requestedQuantity: 20, receivedQuantity: 0 }],
  };

  await loginInBrowserAs(page, TEST_USERS.superAdmin);
  await page.route(
    new RegExp(
      `/api/(?:v1/)?operational-projects/${projectId}/procurement/material-requests/${requestId}$`,
    ),
    async (route) => {
      const method = route.request().method();
      if (method === "PUT") {
        if (failUpdate) {
          await route.fulfill({
            status: 500,
            contentType: "application/json",
            body: JSON.stringify({ message: "Update unavailable" }),
          });
          return;
        }
        const payload = route.request().postDataJSON() as {
          requiredAt: string;
          note: string;
          lines: Array<{ requestedQuantity: number }>;
        };
        expect(route.request().headers()["idempotency-key"]).toBeTruthy();
        expect(route.request().headers()["if-match"]).toContain(detail.rowVersion);
        detail = {
          ...detail,
          requiredAt: payload.requiredAt,
          note: payload.note,
          rowVersion: "detail-row-2",
          lines: [{ ...detail.lines[0], requestedQuantity: payload.lines[0].requestedQuantity }],
        };
      }
      await route.fulfill({
        status: 200,
        contentType: "application/json",
        body: JSON.stringify(detail),
      });
    },
  );
  await page.route(
    new RegExp(
      `/api/(?:v1/)?operational-projects/${projectId}/procurement/material-requests/${requestId}/boq-excess$`,
    ),
    (route) => route.fulfill({ json: excessRows }),
  );
  await page.route(
    new RegExp(
      `/api/(?:v1/)?operational-projects/${projectId}/procurement/material-requests/${requestId}/approval-candidates$`,
    ),
    (route) =>
      route.fulfill({
        json: [
          {
            order: 1,
            name: "Chỉ huy trưởng kiểm tra",
            slaHours: 24,
            candidates: [{ id: 8, name: "Chỉ huy trưởng thử nghiệm" }],
          },
          {
            order: 2,
            name: "Ban Giám đốc duyệt",
            slaHours: 48,
            candidates: [{ id: 9, name: "Người duyệt thử nghiệm" }],
          },
        ],
      }),
  );
  await page.route(
    new RegExp(
      `/api/(?:v1/)?operational-projects/${projectId}/procurement/material-requests/${requestId}/submit$`,
    ),
    async (route) => {
      const key = route.request().headers()["idempotency-key"];
      expect(key).toBeTruthy();
      const body = route.request().postDataJSON();
      if (!firstSubmitKey) {
        firstSubmitKey = key;
        expect(body.confirmedBoqSplit).toEqual([{ boqLineId: excess.boqLineId, sent: 60 }]);
        expect(body.approverUserIds).toEqual([8, 9]);
        excessRows = [{ ...excess, sent: 0, waiting: 61 }];
        await route.fulfill({
          status: 400,
          json: {
            code: "BOQ_EXCESS_CONFIRM_REQUIRED",
            message: "BOQ changed",
            params: { rows: excessRows },
          },
        });
        return;
      }
      expect(key).not.toBe(firstSubmitKey);
      if (excessRows.length) {
        expect(body.confirmedBoqSplit).toEqual([{ boqLineId: excess.boqLineId, sent: 0 }]);
        expect(body.approverUserIds).toBeUndefined();
        detail = { ...detail, waitingForVariation: true, rowVersion: "detail-row-waiting" };
        await route.fulfill({ json: detail });
        return;
      }
      expect(body.confirmedBoqSplit).toBeUndefined();
      expect(body.approverUserIds).toEqual([8, 9]);
      detail = {
        ...detail,
        status: "Submitted",
        requiresBoardApproval: true,
        waitingForVariation: false,
        submittedAt: "2026-09-08T09:00:00Z",
        submittedByUserId: 1,
        submittedByName: "Super Admin",
        rowVersion: "detail-row-3",
      };
      await route.fulfill({
        status: 200,
        contentType: "application/json",
        body: JSON.stringify(detail),
      });
    },
  );
  await page.route(
    new RegExp(
      `/api/(?:v1/)?operational-projects/${projectId}/procurement/material-requests/${requestId}/decision$`,
    ),
    async (route) => {
      detail = {
        ...detail,
        status: "Approved",
        approvedAt: "2026-09-08T10:00:00Z",
        approvedByUserId: 9,
        approvedByName: "Ban Giám đốc",
        rowVersion: "detail-row-4",
      };
      await route.fulfill({
        status: 200,
        contentType: "application/json",
        body: JSON.stringify(detail),
      });
    },
  );
  await page.route(
    new RegExp(
      `/api/(?:v1/)?operational-projects/${projectId}/procurement/material-requests/${requestId}/cancel$`,
    ),
    async (route) => {
      const payload = route.request().postDataJSON() as { reason: string };
      detail = {
        ...detail,
        status: "Cancelled",
        cancelledAt: "2026-09-08T11:00:00Z",
        decisionReason: payload.reason,
        rowVersion: "detail-row-5",
      };
      await route.fulfill({
        status: 200,
        contentType: "application/json",
        body: JSON.stringify(detail),
      });
    },
  );
  await page.route(
    new RegExp(
      `/api/(?:v1/)?operational-projects/${projectId}/procurement/material-requests(?:\\?.*)?$`,
    ),
    (route) =>
      route.fulfill({
        status: 200,
        contentType: "application/json",
        body: JSON.stringify({
          total: 1,
          page: 1,
          pageSize: 1,
          items: [detail],
          currentApprovedBoq: {
            revisionId: 180401,
            revisionNumber: 1,
            lines: [
              {
                id: 180301,
                itemCode: "MAT-CEMENT",
                description: "Portland cement",
                unit: "kg",
                approvedQuantity: 100,
                remainingQuantity: 60,
              },
            ],
          },
        }),
      }),
  );
  await page.route(new RegExp(`/api/(?:v1/)?operational-projects/${projectId}/team$`), (route) =>
    route.fulfill({
      status: 200,
      contentType: "application/json",
      body: JSON.stringify({ operationalProjectId: projectId, members: [], assignments: [] }),
    }),
  );
  await page.route(/\/api\/(?:v1\/)?kpi\/eligible-users$/, (route) =>
    route.fulfill({
      status: 200,
      contentType: "application/json",
      body: JSON.stringify([{ userId: 13, userName: "Procurement Owner" }]),
    }),
  );
  await page.route(/\/api\/(?:v1\/)?operational-projects\?.*/, (route) =>
    route.fulfill({
      status: 200,
      contentType: "application/json",
      body: JSON.stringify({
        total: 1,
        page: 1,
        pageSize: 100,
        items: [{ id: projectId, code: "PJ-0180", name: "Foundation Project" }],
      }),
    }),
  );

  await page.goto(
    `${baseURL}/admin/procurement-control/projects/${projectId}/material-requests/${requestId}`,
    { waitUntil: "networkidle" },
  );
  await expect(page.getByRole("heading", { level: 1, name: "MR-DETAIL-0180" })).toBeVisible();
  await expect(
    page.getByRole("navigation", {
      name: /Ngữ cảnh yêu cầu vật tư|Material request context|材料申请上下文|資材依頼コンテキスト/i,
    }),
  ).toContainText("NICON");
  await expect(page.getByRole("link", { name: "HD-CUSTOMER-0180" })).toBeVisible();
  await expect(page.getByRole("link", { name: "PO-SUPPLIER-0180" })).toBeVisible();

  const lineSearch = page.getByTestId("request-line-search");
  const amount = page.getByTestId("request-total");
  const before = await amount.innerText();
  await lineSearch.fill("no-such-material");
  await expect(page.getByText("MAT-CEMENT", { exact: true })).toHaveCount(0);
  await expect(amount).toHaveText(before);
  await lineSearch.fill("cement");
  await expect(page.getByText("MAT-CEMENT", { exact: true }).first()).toBeAttached();
  await lineSearch.clear();

  await page.getByRole("button", { name: /Sửa|Edit|编辑|編集/i }).click();
  const quantity = page.locator("#request-detail-quantity-0");
  await quantity.fill("61");
  await expect(
    page.getByRole("dialog").getByText("Phần vượt BOQ sẽ chờ phát sinh (VO) được duyệt."),
  ).toBeVisible();

  await page.getByRole("button", { name: /Lưu|Save|保存/i }).click();
  await expect(page.getByRole("alert")).toContainText("Đã xảy ra lỗi. Vui lòng thử lại sau.");
  await expect(quantity).toHaveValue("61");
  failUpdate = false;
  await page.getByRole("button", { name: /Lưu|Save|保存/i }).click();
  await expect(page.getByRole("dialog")).toBeHidden();
  await expect(page.getByRole("cell", { name: "61", exact: true })).toBeVisible();

  const submit = page.getByRole("button", { name: /Trình duyệt|Submit|提交|提出/i });
  const dialog = page.getByRole("dialog");
  const pickApprovers = async () => {
    await dialog.getByLabel("Chỉ huy trưởng kiểm tra").click();
    await page.getByRole("option", { name: "Chỉ huy trưởng thử nghiệm" }).click();
    await dialog.getByLabel("Ban Giám đốc duyệt").click();
    await page.getByRole("option", { name: "Người duyệt thử nghiệm" }).click();
    await dialog.getByRole("button", { name: /Trình duyệt|Submit|提交|提出/i }).click();
  };
  const confirmSplit = dialog.getByRole("button", { name: "Xác nhận", exact: true });
  await submit.click();
  await expect(dialog.getByText("60 kg", { exact: true })).toBeVisible();
  await expect(dialog.getByText("1 kg", { exact: true })).toBeVisible();
  await confirmSplit.click();
  await pickApprovers();
  await expect(dialog.getByText("0 kg", { exact: true })).toBeVisible();
  await expect(dialog.getByText("61 kg", { exact: true })).toBeVisible();
  await confirmSplit.click();
  await expect(
    page.getByText("Phiếu chưa được gửi và đang chờ VO.", { exact: true }),
  ).toBeVisible();
  await expect(dialog).toBeHidden();
  await expect(page.getByText("Chờ VO", { exact: true })).toBeVisible();

  excessRows = [];
  await submit.click();
  await pickApprovers();
  await expect(page.getByText(/Đã trình|Submitted|已提交|提出済み/i).first()).toBeVisible();
  // The person who raised the request does not decide it.
  await expect(page.getByRole("button", { name: /Phê duyệt|Approve|批准|承認/i })).toHaveCount(0);
  const boardReason = page.getByText(/vượt hạn mức A|exceeds limit A|超过限额 A|限度額 A を超え/i);
  await expect(boardReason).toBeVisible();

  const detailUrl = page.url();
  detail = { ...detail, canDecide: true };
  await page.context().clearCookies();
  await loginInBrowserAs(page, TEST_USERS.bgd);
  await page.goto(detailUrl, { waitUntil: "networkidle" });
  await expect(boardReason).toBeVisible();
  await page.getByRole("button", { name: /Phê duyệt|Approve|批准|承認/i }).click();
  await page
    .getByRole("dialog")
    .getByRole("button", { name: /Phê duyệt|Approve|批准|承認/i })
    .click();
  await expect(page.getByText(/Đã duyệt|Approved|已批准|承認済み/i).first()).toBeVisible();
  await expect(boardReason).toHaveCount(0);

  // The requester withdraws the approved request.
  detail = { ...detail, canDecide: false };
  await page.context().clearCookies();
  await loginInBrowserAs(page, TEST_USERS.superAdmin);
  await page.goto(detailUrl, { waitUntil: "networkidle" });
  await page
    .getByRole("button", { name: /Hủy yêu cầu|Cancel request|取消申请|依頼をキャンセル/i })
    .click();
  await expect(page.locator("#material-request-reason")).toHaveAttribute(
    "placeholder",
    /lý do hủy|cancellation reason|取消原因|キャンセル理由/i,
  );
  await page.locator("#material-request-reason").fill("No");
  await page
    .getByRole("dialog")
    .getByRole("button", { name: /Hủy yêu cầu|Cancel request|取消申请|依頼をキャンセル/i })
    .click();
  await expect(page.getByRole("alert")).toContainText(/ít nhất 3|at least 3|至少需要 3|3文字以上/i);
  await page.locator("#material-request-reason").fill("Scope changed");
  await page
    .getByRole("dialog")
    .getByRole("button", { name: /Hủy yêu cầu|Cancel request|取消申请|依頼をキャンセル/i })
    .click();
  await expect(
    page.getByText(/Đã huỷ|Đã hủy|Cancelled|已取消|キャンセル済み/i).first(),
  ).toBeVisible();

  detail = { ...detail, status: "Draft", cancelledAt: null, decisionReason: null };
  await page.route(/\/api\/(?:v1\/)?users\/me\/permissions$/, (route) =>
    route.fulfill({
      status: 200,
      contentType: "application/json",
      body: JSON.stringify({
        role: "MR_VIEWER",
        roleId: null,
        permissions: ["proc.material-requests.view"],
      }),
    }),
  );
  await page.reload({ waitUntil: "networkidle" });
  await expect(page.getByRole("button", { name: /Sửa|Edit|编辑|編集/i })).toHaveCount(0);
  await expect(page.getByRole("button", { name: /Trình duyệt|Submit|提交|提出/i })).toHaveCount(0);
  await expect(
    page.getByRole("button", { name: /Hủy yêu cầu|Cancel request|取消申请|依頼をキャンセル/i }),
  ).toHaveCount(0);
  await expect(page.getByText("HD-CUSTOMER-0180", { exact: true })).toHaveCount(0);
  await expect(page.getByText("Supplier Eight", { exact: true })).toHaveCount(0);

  for (const viewport of [
    { width: 768, height: 1024 },
    { width: 390, height: 844 },
  ]) {
    await page.setViewportSize(viewport);
    await page.reload({ waitUntil: "networkidle" });
    await expect(
      page.locator('[data-testid^="material-request-line-card-"]').first(),
    ).toBeVisible();
    await expect(page.getByRole("table")).toBeHidden();
    expect(
      await page.evaluate(
        () => document.documentElement.scrollWidth <= document.documentElement.clientWidth,
      ),
    ).toBe(true);
  }

  await page.getByRole("link", { name: /Quay lại|Back|返回|戻る/i }).click();
  await expect(page).toHaveURL(
    new RegExp(`/admin/procurement-control\\?projectId=${projectId}&tab=requests$`),
  );
  await expect(
    page.getByRole("combobox", {
      name: /Dự án|Operational Project|运营项目|運用プロジェクト/i,
    }),
  ).toContainText("PJ-0180");
  await expect(page.getByRole("tab", { selected: true })).toContainText(
    /Yêu cầu vật tư|Material requests|材料申请|資材依頼/i,
  );
});
