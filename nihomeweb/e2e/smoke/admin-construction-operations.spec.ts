import { expect, test, TEST_USERS } from "../fixtures/auth";

test("BCH resource workspace renders the assigned project on mobile", async ({
  page,
  loginInBrowserAs,
  baseURL,
}) => {
  const appUrl = baseURL ?? "http://localhost:5043";
  const projectId = 190001;
  const errors: string[] = [];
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
    new RegExp(`/api/(?:v1/)?operational-projects/${projectId}/construction/resource-requests$`),
    (route) =>
      route.fulfill({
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
            quantity: 2,
            unit: "set",
            reason: "Tower cranes for structural works",
            projectBoqLineId: null,
            createdByUserId: 1,
            cmDecisionReason: null,
            handoffEntityType: null,
            handoffEntityId: null,
            handoffStatus: "NotReady",
            rowVersion: "AAAAAAAAAAE=",
          },
        ]),
      }),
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
              remainingQuantity: 1000,
            },
          ],
          siteUsers: [{ userId: 501, userName: "Nguyen Van BCH" }],
          procurementUsers: [{ userId: 502, userName: "Tran Thi Procurement" }],
        }),
      }),
  );

  await page.goto(`${appUrl}/admin/construction/bch/resource-requests`, {
    waitUntil: "networkidle",
  });

  await expect(page.getByTestId("bch-resource-page")).toBeVisible();
  await expect(page.getByTestId("resource-row-190101")).toContainText("WBS-STR-01");
  await expect(page.getByTestId("bch-resource-page-project")).toContainText("NICON-M4-01");
  await page.getByTestId("resource-new").click();
  await page.getByTestId("resource-boq-line").click();
  await page.getByRole("option", { name: /MAT-STEEL-01/ }).click();
  await expect(page.getByTestId("resource-boq-remaining")).not.toHaveClass(/text-destructive/);
  await page.locator("#resource-quantity").fill("1200");
  await expect(page.getByTestId("resource-boq-remaining")).toHaveClass(/text-destructive/);
  await page.getByTestId("resource-site-user").click();
  await expect(page.getByRole("option", { name: "Nguyen Van BCH" })).toBeVisible();
  await page.keyboard.press("Escape");
  await page.getByTestId("resource-procurement-user").click();
  await expect(page.getByRole("option", { name: "Tran Thi Procurement" })).toBeVisible();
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
    new RegExp(`/api/(?:v1/)?operational-projects/${projectId}/construction/qa-qc/dossiers$`),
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

  await page.goto(`${appUrl}/admin/construction/bch/qa-qc`, { waitUntil: "networkidle" });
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
  await page.getByTestId("qa-qc-ifc-release").click();
  await page.getByRole("option", { name: /IFC-FOUNDATION-01/ }).click();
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
