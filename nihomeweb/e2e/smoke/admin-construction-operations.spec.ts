import { expect, loginToken, test, TEST_USERS } from "../fixtures/auth";

test("BCH resource workspace renders the assigned project on mobile", async ({
  page,
  loginInBrowserAs,
  baseURL,
}) => {
  const appUrl = baseURL ?? "http://localhost:5043";
  const projectId = 190001;
  const errors: string[] = [];
  let createPayload: unknown = null;
  page.on("pageerror", (error) => errors.push(error.message));
  page.on("console", (message) => {
    if (message.type() === "error" && !message.text().includes("WebSocket"))
      errors.push(message.text());
  });

  await page.setViewportSize({ width: 390, height: 844 });
  await loginInBrowserAs(page, TEST_USERS.superAdmin);
  if (page.url() === "about:blank") await page.goto(appUrl, { waitUntil: "domcontentloaded" });

  await page.route(/\/api\/(?:v1\/)?operational-projects\?.*/, (route) =>
    route.fulfill({
      status: 200,
      contentType: "application/json",
      body: JSON.stringify({
        total: 1,
        page: 1,
        pageSize: 200,
        items: [{ id: projectId, code: "NICON-M4-01", name: "Nhà xưởng NICON Bình Dương" }],
      }),
    }),
  );
  await page.route(new RegExp(`/api/(?:v1/)?operational-projects/${projectId}$`), (route) =>
    route.fulfill({
      status: 200,
      contentType: "application/json",
      body: JSON.stringify({
        id: projectId,
        code: "NICON-M4-01",
        name: "Nhà xưởng NICON Bình Dương",
        designProjectId: null,
        designProjects: [],
      }),
    }),
  );
  await page.route(
    new RegExp(`/api/(?:v1/)?operational-projects/${projectId}/master-schedule$`),
    (route) =>
      route.fulfill({
        status: 200,
        contentType: "application/json",
        body: JSON.stringify({
          operationalProjectId: projectId,
          publishedRevisionId: 190111,
          approverOptions: [],
          revisions: [
            {
              id: 190111,
              version: 1,
              status: "Published",
              items: [
                {
                  nodeId: "3a0058e0-3129-4d0e-8e6c-190001000001",
                  wbsCode: "WBS-STR-01",
                  title: "Kết cấu bê tông cốt thép",
                  plannedStart: "2026-10-01",
                  plannedEnd: "2026-12-31",
                  sortOrder: 1,
                },
              ],
            },
          ],
        }),
      }),
  );
  await page.route(
    new RegExp(
      `/api/(?:v1/)?operational-projects/${projectId}/construction/resource-requests(?:[?]|$)`,
    ),
    (route) => {
      if (route.request().method() === "POST") {
        createPayload = route.request().postDataJSON();
        return route.fulfill({ status: 201, json: { id: 190102 } });
      }
      return route.fulfill({
        status: 200,
        contentType: "application/json",
        body: JSON.stringify([
          {
            id: 190101,
            code: "RR-190001-0001",
            type: "Equipment",
            status: "Draft",
            wbsCode: "WBS-STR-01",
            needByDate: "2026-10-30T00:00:00Z",
            lines: [{ id: 1, quantity: 2, unit: "set", projectBoqLineId: null }],
            reason: "Tower cranes for structural works",
            createdByUserId: 1,
            cmDecisionReason: null,
            handoffEntityType: null,
            handoffEntityId: null,
            handoffStatus: "NotReady",
            rowVersion: "AAAAAAAAAAE=",
          },
        ]),
      });
    },
  );
  await page.route(
    new RegExp(`/api/(?:v1/)?operational-projects/${projectId}/construction/resource-references$`),
    (route) =>
      route.fulfill({
        status: 200,
        contentType: "application/json",
        body: JSON.stringify({
          boqLines: [
            {
              id: 1101,
              itemCode: "MAT-STEEL-01",
              description: "Reinforcement steel",
              unit: "kg",
              approvedQuantity: 1000,
              issuedQuantity: 0,
              remainingQuantity: 1000,
            },
          ],
          siteUsers: [{ userId: 501, userName: "Nguyen Van BCH" }],
          procurementUsers: [{ userId: 502, userName: "Tran Thi Procurement" }],
        }),
      }),
  );

  await page.goto(`${appUrl}/admin/construction/bch/resource-requests?projectId=${projectId}`, {
    waitUntil: "networkidle",
  });

  await expect(page.getByTestId("bch-resource-page")).toBeVisible();
  await expect(page.getByTestId("resource-row-190101")).toContainText("WBS-STR-01");
  await expect(page.getByTestId("bch-resource-page-project")).toContainText("NICON-M4-01");
  await page.getByTestId("resource-new").click();
  await page.getByTestId("resource-boq-line").click();
  await page.getByRole("option", { name: /MAT-STEEL-01/ }).click();
  const remaining = page.getByTestId("resource-boq-remaining");
  await expect(remaining).not.toHaveClass(/text-warning-strong/);
  await page.locator("#resource-quantity").fill("1200");
  // Over the BOQ: a warning, not an error, and the draft still saves.
  await expect(remaining).toHaveClass(/text-warning-strong/);
  await expect(remaining).toContainText(/approved variation order|phát sinh \(VO\)/i);
  await page.getByTestId("project-wbs-select").click();
  await page.getByRole("option", { name: /WBS-STR-01/ }).click();
  await page.locator("#resource-date").fill("2030-01-15");
  await page.locator("#resource-reason").fill("Steel for the ground floor");
  await page.getByTestId("resource-site-user").click();
  await page.getByRole("option", { name: "Nguyen Van BCH" }).click();
  await page.getByTestId("resource-procurement-user").click();
  await page.getByRole("option", { name: "Tran Thi Procurement" }).click();
  await page.getByTestId("resource-save").click();
  await expect
    .poll(() => createPayload)
    .toMatchObject({ type: "Material", lines: [{ quantity: 1200, projectBoqLineId: 1101 }] });
  await expect(page.getByTestId("resource-save")).toBeHidden();
  expect(errors).toEqual([]);
});

test("BCH QA/QC form sends a type for each evidence document on mobile", async ({
  page,
  loginInBrowserAs,
  baseURL,
}) => {
  const appUrl = baseURL ?? "http://localhost:5043";
  const projectId = 190002;
  const errors: string[] = [];
  let submittedEvidence: unknown;
  let submittedWbs: unknown;
  page.on("pageerror", (error) => errors.push(error.message));
  await page.setViewportSize({ width: 390, height: 844 });
  await loginInBrowserAs(page, TEST_USERS.superAdmin);
  if (page.url() === "about:blank") await page.goto(appUrl, { waitUntil: "domcontentloaded" });

  await page.route(/\/api\/(?:v1\/)?operational-projects\?.*/, (route) =>
    route.fulfill({
      status: 200,
      contentType: "application/json",
      body: JSON.stringify({
        total: 1,
        page: 1,
        pageSize: 200,
        items: [{ id: projectId, code: "NICON-QA-01", name: "Nhà xưởng NICON Bình Dương" }],
      }),
    }),
  );
  await page.route(new RegExp(`/api/(?:v1/)?operational-projects/${projectId}$`), (route) =>
    route.fulfill({
      status: 200,
      contentType: "application/json",
      body: JSON.stringify({
        id: projectId,
        code: "NICON-QA-01",
        name: "Nhà xưởng NICON Bình Dương",
        designProjectId: null,
        designProjects: [{ id: 9102, projectCode: "E2E-QA", name: "E2E QA design project" }],
      }),
    }),
  );
  await page.route(
    new RegExp(`/api/(?:v1/)?operational-projects/${projectId}/master-schedule$`),
    (route) =>
      route.fulfill({
        status: 200,
        contentType: "application/json",
        body: JSON.stringify({
          operationalProjectId: projectId,
          publishedRevisionId: 190221,
          approverOptions: [],
          revisions: [
            {
              id: 190221,
              version: 1,
              status: "Published",
              items: [
                {
                  nodeId: "3a0058e0-3129-4d0e-8e6c-190002000001",
                  wbsCode: "WBS-FOUNDATION-01",
                  title: "Thi công móng",
                  plannedStart: "2026-10-01",
                  plannedEnd: "2026-12-31",
                  sortOrder: 1,
                },
              ],
            },
          ],
        }),
      }),
  );
  await page.route(
    new RegExp(`/api/(?:v1/)?operational-projects/${projectId}/documents(\\?.*)?$`),
    (route) =>
      route.fulfill({
        status: 200,
        contentType: "application/json",
        body: JSON.stringify([{ id: 3001, originalFileName: "lab-result.pdf" }]),
      }),
  );
  await page.route(/\/api\/(?:v1\/)?ifc-releases\?.*/, (route) =>
    route.fulfill({
      status: 200,
      contentType: "application/json",
      body: JSON.stringify({
        total: 1,
        page: 1,
        pageSize: 100,
        statusCounts: { Released: 1 },
        items: [
          {
            id: 2001,
            designProjectId: 9102,
            designProjectCode: "E2E-QA",
            releaseNumber: "IFC-FOUNDATION-01",
            title: "Móng",
            releaseDate: "2026-09-01T00:00:00Z",
            status: "Released",
            items: [],
            recipients: [],
            createdAt: "2026-09-01T00:00:00Z",
            updatedAt: "2026-09-01T00:00:00Z",
          },
        ],
      }),
    }),
  );
  await page.route(
    new RegExp(`/api/(?:v1/)?operational-projects/${projectId}/construction/qa-qc/templates$`),
    (route) =>
      route.fulfill({
        status: 200,
        contentType: "application/json",
        body: JSON.stringify([
          {
            id: 1001,
            code: "ISO-QA-01",
            version: 1,
            name: "Material quality dossier",
            nameVi: "Hồ sơ chất lượng vật liệu",
            nameZh: "材料质量档案",
            nameJa: "材料品質記録",
            schemaJson: JSON.stringify({
              schemaVersion: 1,
              items: [
                {
                  code: "QA-01",
                  title: "Kiểm tra cốt thép",
                  acceptanceCriteria: "Đúng bản vẽ và biên bản nghiệm thu.",
                },
              ],
            }),
            isPublished: true,
            rowVersion: "AAAAAAAAAAE=",
          },
        ]),
      }),
  );
  await page.route(
    new RegExp(
      `/api/(?:v1/)?operational-projects/${projectId}/construction/qa-qc/dossiers(?:[?]|$)`,
    ),
    async (route) => {
      if (route.request().method() === "POST") {
        const body = route.request().postDataJSON();
        submittedEvidence = body.evidence;
        submittedWbs = {
          projectScheduleNodeId: body.projectScheduleNodeId,
          wbsCode: body.wbsCode,
        };
        await route.fulfill({ status: 201, contentType: "application/json", body: "{}" });
      } else {
        await route.fulfill({
          status: 200,
          contentType: "application/json",
          body: JSON.stringify([
            {
              id: 4001,
              code: "QA-190002-0001",
              title: "Kiểm tra bê tông móng",
              status: "Draft",
              wbsCode: "WBS-FOUNDATION-01",
              templateId: 1001,
              templateVersion: 1,
              ifcReleaseId: 2001,
              evidenceDocumentIds: [3001],
              evidence: [{ projectDocumentId: 3001, evidenceType: "LaboratoryResult" }],
              reviews: [],
              rowVersion: "AAAAAAAAAAE=",
            },
          ]),
        });
      }
    },
  );

  await page.goto(`${appUrl}/admin/construction/bch/qa-qc?projectId=${projectId}`, {
    waitUntil: "networkidle",
  });
  await expect(page.getByTestId("qa-qc-page")).toBeVisible();
  await page.getByRole("button", { name: "Kiểm tra bê tông móng" }).click();
  const detail = page.getByTestId("qa-qc-detail");
  await expect(detail).toContainText("lab-result.pdf");
  await expect(detail).toContainText(/Kết quả thí nghiệm|Laboratory result/);
  await page.keyboard.press("Escape");
  await expect(detail).toBeHidden();
  await page.getByTestId("qa-qc-new").click();
  await page.getByTestId("qa-qc-template").click();
  await page.getByRole("option", { name: /Hồ sơ chất lượng vật liệu/ }).click();
  await page.getByTestId("project-wbs-select").click();
  await page.getByRole("option", { name: /WBS-FOUNDATION-01 · Thi công móng/ }).click();
  const ifcRelease = page.getByTestId("qa-qc-ifc-release");
  await ifcRelease.click();
  await expect(page.getByRole("option", { name: /IFC-FOUNDATION-01/ })).toHaveAttribute(
    "aria-selected",
    "true",
  );
  await page.keyboard.press("Enter");
  await expect(ifcRelease).toContainText("IFC-FOUNDATION-01");
  await page.locator("#qa-title").fill("Kiểm tra bê tông móng");
  await page.getByTestId("qa-add-evidence").click();
  await page.getByTestId("qa-evidence-document-0").click();
  await page.getByRole("option", { name: /lab-result\.pdf/ }).click();
  await page.getByTestId("qa-evidence-type-0").click();
  await page.getByRole("option", { name: /Kết quả thí nghiệm|Laboratory result/ }).click();
  await page.getByTestId("qa-qc-save").click();

  await expect
    .poll(() => submittedEvidence)
    .toEqual([{ projectDocumentId: 3001, evidenceType: "LaboratoryResult" }]);
  await expect
    .poll(() => submittedWbs)
    .toEqual({
      projectScheduleNodeId: "3a0058e0-3129-4d0e-8e6c-190002000001",
      wbsCode: "WBS-FOUNDATION-01",
    });
  expect(errors).toEqual([]);
});

test("BCH loads all projects by default and sends pagination and project filters to the API", async ({
  page,
  loginInBrowserAs,
}) => {
  await page.setViewportSize({ width: 390, height: 844 });
  await loginInBrowserAs(page, TEST_USERS.superAdmin);
  const projectId = 190003;
  const project = { id: projectId, code: "PJ-LIST-PAGE", name: "NICON pagination" };
  await page.route(/\/api\/(?:v1\/)?operational-projects\?.*/, (route) =>
    route.fulfill({ json: { items: [project], page: 1, pageSize: 20, total: 1 } }),
  );
  await page.route(new RegExp(`/api/(?:v1/)?operational-projects/${projectId}$`), (route) =>
    route.fulfill({ json: { ...project, designProjects: [] } }),
  );
  const requests: { page: number; projectId: string | null }[] = [];
  await page.route(/\/api\/(?:v1\/)?construction\/registers\/resources\?/, (route) => {
    const params = new URL(route.request().url()).searchParams;
    const pageNumber = Number(params.get("page"));
    const selectedProject = params.get("projectId");
    requests.push({ page: pageNumber, projectId: selectedProject });
    return route.fulfill({
      json: {
        page: pageNumber,
        pageSize: 20,
        total: selectedProject ? 1 : 21,
        items: [
          {
            id: pageNumber,
            projectId,
            projectCode: project.code,
            projectName: project.name,
            code: pageNumber === 1 ? "RR-FIRST" : "RR-SECOND",
          },
        ],
      },
    });
  });

  await page.route(
    new RegExp(
      `/api/(?:v1/)?operational-projects/${projectId}/construction/resource-requests(?:[?]|$)`,
    ),
    (route) => {
      const query = new URL(route.request().url()).searchParams;
      expect(query.get("recordId")).toBe("2");
      return route.fulfill({
        json: [
          {
            id: 2,
            code: "RR-SECOND",
            type: "Equipment",
            reason: "Detail reason",
            wbsCode: "WBS-01",
            needByDate: "2027-01-01",
            lines: [{ id: 2, quantity: 2, unit: "set", projectBoqLineId: null }],
            status: "Draft",
            handoffStatus: "NotReady",
            createdByUserId: -1,
            lastEditedByUserId: -1,
          },
        ],
      });
    },
  );
  await page.route(
    new RegExp(`/api/(?:v1/)?operational-projects/${projectId}/construction/resource-references$`),
    (route) => route.fulfill({ json: { siteUsers: [], procurementUsers: [], boqLines: [] } }),
  );

  await page.goto("/admin/construction/bch/operations?tab=resources");
  await expect(page.getByRole("link", { name: "RR-FIRST" })).toBeVisible();
  const firstRow = page.getByTestId("construction-register-resources").locator("tbody tr").first();
  await expect(firstRow.getByText(/Mã đề xuất nguồn lực|Resource request code/i)).toBeVisible();
  await expect(firstRow.getByText(/Dự án vận hành|Operational project/i)).toBeVisible();
  await expect(page).not.toHaveURL(/projectId=/);
  await page.getByTestId("pagination-next").click();
  await expect(page.getByRole("link", { name: "RR-SECOND" })).toBeVisible();
  await expect(page.getByRole("link", { name: "RR-FIRST" })).toHaveCount(0);

  await page.getByRole("link", { name: "RR-SECOND" }).click();
  const detail = page.getByTestId("construction-resource-detail");
  await expect(detail.getByRole("heading", { name: /RR-SECOND/ })).toBeVisible();
  await expect(detail.getByText("Detail reason")).toBeVisible();
  await expect(page.getByTestId("bch-resource-page-project")).toHaveCount(0);
  await page.getByRole("link", { name: /PJ-LIST-PAGE/ }).click();
  await expect(page.getByRole("link", { name: "RR-SECOND" })).toBeVisible();
  await expect(page).not.toHaveURL(/projectId=/);

  const register = page.getByTestId("construction-register-resources");
  const projectFilter = register.getByTestId("bch-resource-page-project");
  await expect(projectFilter).toContainText(/Tất cả dự án|All projects/i);
  await projectFilter.click();
  await page.getByRole("option", { name: /PJ-LIST-PAGE/ }).click();
  await expect(page.getByRole("link", { name: "RR-FIRST" })).toBeVisible();
  await expect(page.getByRole("link", { name: "RR-FIRST" })).toHaveAttribute(
    "href",
    new RegExp(`[?&]projectId=${projectId}&resourceId=1$`),
  );
  expect(requests).toEqual([
    { page: 1, projectId: null },
    { page: 2, projectId: null },
    { page: 2, projectId: null },
    { page: 1, projectId: String(projectId) },
  ]);
  await expect(projectFilter).toContainText("PJ-LIST-PAGE");
  const search = register.getByRole("searchbox");
  const searched = page.waitForResponse((response) => {
    const url = new URL(response.url());
    return url.pathname.endsWith("/registers/resources") && url.searchParams.get("search") === "RR";
  });
  await search.fill("RR");
  await searched;
  const reset = page.waitForRequest((request) =>
    new URL(request.url()).pathname.endsWith("/registers/resources"),
  );
  await register.getByRole("button", { name: /Bỏ bộ lọc|Xóa bộ lọc|Clear filters/i }).click();
  await expect(projectFilter).toContainText(/Tất cả dự án|All projects/i);
  await expect(page).not.toHaveURL(/projectId=/);
  const params = new URL((await reset).url()).searchParams;
  expect(params.has("search")).toBe(false);
  expect(params.has("projectId")).toBe(false);
  await expect(search).toHaveValue("");
  await expect.poll(() => requests.at(-1)).toEqual({ page: 1, projectId: null });
});

test("construction register search and pagination execute on the live API", async ({ request }) => {
  const token = await loginToken(request, TEST_USERS.superAdmin);
  const headers = { Authorization: `Bearer ${token}` };
  for (const register of [
    "resources",
    "rollingPlan",
    "dossiers",
    "qs",
    "hse",
    "rfis",
    "variationOrders",
    "scheduleExtensions",
    "materialSamples",
    "siteSubmittals",
    "contracts",
  ]) {
    const response = await request.get(`/api/construction/registers/${register}`, {
      headers,
      params: { page: 1, pageSize: 1, search: "PJ" },
    });
    expect(response.status(), `${register}: ${await response.text()}`).toBe(200);
    const result = await response.json();
    expect(result.pageSize).toBe(1);
    expect(result.items.length).toBeLessThanOrEqual(1);
    const status = result.statusOptions[0];
    const filtered = await request.get(`/api/construction/registers/${register}`, {
      headers,
      params: { page: 1, pageSize: 1, search: "PJ", status },
    });
    expect(filtered.status(), `${register}: ${await filtered.text()}`).toBe(200);
    const rows = (await filtered.json()).items as { status: string }[];
    expect(rows.every((row) => row.status === status)).toBe(true);
  }
});

test("resource search and filters reset the server page and keep the project optional", async ({
  page,
  loginInBrowserAs,
}) => {
  await loginInBrowserAs(page, TEST_USERS.qs);
  await page.goto("/admin/construction/bch/operations?tab=resources");
  const register = page.getByTestId("construction-register-resources");
  const search = register.getByRole("searchbox");
  await search.fill("RR-");
  await register.getByRole("button", { name: /^(Bộ lọc|Filters)$/i }).click();
  const type = register.getByRole("combobox", { name: /Loại nguồn lực|Resource type/i });
  await type.click();
  const next = page.waitForResponse((response) => {
    const url = new URL(response.url());
    return (
      url.pathname.endsWith("/construction/registers/resources") &&
      url.searchParams.get("resourceType") === "Equipment" &&
      url.searchParams.get("search") === "RR-"
    );
  });
  await page.getByRole("option", { name: /Máy móc|Equipment/i }).click();
  const filtered = await next;
  expect(filtered.ok()).toBe(true);
  const params = new URL(filtered.url()).searchParams;
  expect(params.get("page")).toBe("1");
  expect(params.has("projectId")).toBe(false);
  await expect(search).toHaveValue("RR-");
  await register.getByRole("button", { name: /Bỏ bộ lọc|Xóa bộ lọc|Clear filters/i }).click();
  await expect(
    register.getByRole("button", { name: /Bỏ bộ lọc|Xóa bộ lọc|Clear filters/i }),
  ).toHaveCount(0);
  await expect(search).toHaveValue("");
});

/** A status tag shows its tone as the colour of its dot. */
const toneDot = (tone: string) =>
  new RegExp(`before:bg-${tone === "muted" ? "muted-foreground" : tone}`);

test("shop drawing register pairs each status label with its construction tone", async ({
  page,
  loginInBrowserAs,
}) => {
  await loginInBrowserAs(page, TEST_USERS.superAdmin);
  const tones = {
    Planned: "muted",
    Submitted: "info",
    ChangesRequested: "warning",
    Approved: "success",
    Distributed: "success",
    Recalled: "danger",
    Cancelled: "muted",
  };
  const items = Object.keys(tones).map((status, index) => ({
    id: index + 1,
    code: String(index + 1),
    title: "Shop drawing",
    projectId: 1,
    projectCode: "PJ-SAMPLE-001",
    projectName: "Nhà phố Nguyễn Văn An",
    status,
  }));
  await page.route("**/construction/registers/siteSubmittals?*", (route) =>
    route.fulfill({
      json: {
        items,
        page: 1,
        pageSize: 20,
        total: items.length,
        statusOptions: Object.keys(tones),
      },
    }),
  );
  await page.goto("/admin/construction/bch/qa-qc?tab=siteSubmittals");
  const labels = page.getByTestId("construction-register-siteSubmittals").locator(".status-pill");
  await expect(labels).toHaveCount(items.length);
  for (const [index, tone] of Object.values(tones).entries()) {
    await expect(labels.nth(index)).toHaveClass(toneDot(tone));
    await expect(labels.nth(index)).toHaveText(/\S/);
  }
});

test("construction registers use the workflow tone for each status", async ({
  page,
  loginInBrowserAs,
}) => {
  await loginInBrowserAs(page, TEST_USERS.superAdmin);
  for (const [path, register, status, tone] of [
    ["bch/operations?tab=rollingPlan", "rollingPlan", "open", "info"],
    ["bch/qa-qc?tab=dossiers", "dossiers", "OwnerAccepted", "success"],
    ["bch/qa-qc?tab=hse&status=Remediated", "hse", "Remediated", "indigo"],
    ["rfis", "rfis", "Answered", "warning"],
    ["variation-orders", "variationOrders", "Checked", "warning"],
    ["schedule-extensions", "scheduleExtensions", "Returned", "danger"],
    ["material-samples", "materialSamples", "Passed", "success"],
    ["cm/contracts", "contracts", "Signed", "info"],
  ]) {
    await page.route("**/construction/registers/" + register + "?*", (route) =>
      route.fulfill({
        json: {
          items: [
            {
              id: 1,
              projectId: 1,
              projectCode: "PJ-SAMPLE-001",
              projectName: "Nhà phố Nguyễn Văn An",
              status,
            },
          ],
          page: 1,
          pageSize: 20,
          total: 1,
          statusOptions: [status],
        },
      }),
    );
    await page.goto("/admin/construction/" + path);
    const label = page
      .getByTestId("construction-register-" + register)
      .locator(".status-pill:visible");
    await expect(label).toHaveClass(toneDot(tone));
    await expect(label).toHaveText(/\S/);
  }
});
