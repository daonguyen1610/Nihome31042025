import { test, expect, TEST_USERS, actorId } from "../fixtures/auth";
import type { Page } from "@playwright/test";
import { hardDeleteBusinessRoot } from "../fixtures/hardDelete";
import { personOption } from "../fixtures/people";

const ONE_PIXEL_PNG = Buffer.from(
  "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=",
  "base64",
);

const expectNoPageOverflow = async (page: Page, context: string) => {
  const widths = await page.evaluate(() => ({
    viewport: document.documentElement.clientWidth,
    document: document.documentElement.scrollWidth,
    body: document.body.scrollWidth,
  }));
  expect(
    widths.document,
    `${context}: document width ${JSON.stringify(widths)}`,
  ).toBeLessThanOrEqual(widths.viewport);
  expect(widths.body, `${context}: body width ${JSON.stringify(widths)}`).toBeLessThanOrEqual(
    widths.viewport,
  );
};

/**
 * SPA smoke for NIH-85 / NIH-95 / NIH-96 — tender admin page. Full API
 * behaviour is covered by nihomebackend.integration.tests; this spec is
 * intentionally narrow: verify the deployed SPA renders the page for a
 * role that has view access and does not throw JS errors. Cross-role
 * route gating lives in admin-rbac-matrix.spec.ts.
 */
test("SPA renders /admin/tenders without console errors for the head of Kinh doanh", async ({
  page,
  loginInBrowserAs,
  baseURL,
}) => {
  const jsErrors: string[] = [];
  page.on("pageerror", (err) => jsErrors.push(err.message));

  await loginInBrowserAs(page, TEST_USERS.salesManager);
  await page.goto(`${baseURL}/admin/tenders`, { waitUntil: "networkidle" });

  await expect(
    page.getByRole("heading", {
      name: /Qu\u1ea3n l\u00fd G\u00f3i th\u1ea7u|Tender management|投标管理|入札管理/i,
    }),
  ).toBeVisible();

  expect(jsErrors, `Unexpected JS errors: ${jsErrors.join("\n")}`).toHaveLength(0);
});

test("tender form requires only customer and name and focuses the customer first", async ({
  page,
  loginInBrowserAs,
  baseURL,
}) => {
  await page.addInitScript(() => localStorage.setItem("nicon_lang", "vi"));
  await loginInBrowserAs(page, TEST_USERS.salesManager);
  await page.goto(`${baseURL}/admin/tenders`, { waitUntil: "networkidle" });
  await page.getByRole("button", { name: "Tạo gói thầu" }).first().click();
  const dialog = page.getByRole("dialog");

  await dialog.getByRole("button", { name: "Tạo gói thầu" }).click();

  const name = dialog.locator('[data-form-field="name"] input');
  const customer = dialog.locator('[data-form-field="customer"] [role="combobox"]');
  await expect(customer).toBeFocused();
  await expect(name).toHaveAttribute("aria-invalid", "true");
  await expect(customer).toHaveAttribute("aria-invalid", "true");
  await expect(dialog.locator('[aria-invalid="true"]')).toHaveCount(2);
  await expect(dialog.getByText(/trước khi gửi duyệt Cổng 2/)).toBeVisible();
  await name.fill("Thi công nhà xưởng Bình Dương");
  await expect(name).not.toHaveAttribute("aria-invalid", "true");
  await expect(dialog.getByText("Nhập tên gói thầu", { exact: false })).toHaveCount(0);
  await dialog.getByRole("button", { name: "Huỷ" }).click();
});

test("SALE can prepare a tender but cannot submit or cancel it", async ({
  api,
  page,
  loginAs,
  loginInBrowserAs,
}) => {
  const managerToken = await loginAs(TEST_USERS.salesManager);
  const headers = { Authorization: `Bearer ${managerToken}` };
  const unique = Date.now().toString();
  let customerId = 0;
  let tenderId = 0;

  try {
    const customerResponse = await api.post("/api/customers", {
      headers,
      data: {
        ownerUserId: actorId(headers),
        type: "Individual",
        name: `Tender permission customer ${unique}`,
        sourceCode: "marketing",
        primaryContact: {
          fullName: `Tender permission contact ${unique}`,
          phone: `07${unique.slice(-8)}`,
          isPrimary: true,
        },
      },
    });
    expect(customerResponse.status(), await customerResponse.text()).toBe(201);
    customerId = (await customerResponse.json()).id as number;

    const tenderResponse = await api.post("/api/tenders", {
      headers,
      data: {
        name: `Tender permission boundary ${unique}`,
        customerId,
      },
    });
    expect(tenderResponse.status(), await tenderResponse.text()).toBe(201);
    const tender = await tenderResponse.json();
    tenderId = tender.id as number;
    expect(tender.operationalProjectId).toBeNull();
    expect(tender.submissionDeadline).toBeNull();
    expect(tender.invitationReceivedAt).toBeNull();

    await loginInBrowserAs(page, TEST_USERS.sale);
    await page.goto(`/admin/tenders/${tenderId}`, { waitUntil: "networkidle" });
    await expect(page.getByText(/^Còn\s*ngày$|^days left$/i)).toHaveCount(0);
    await page.getByTestId("tender-estimate-tab").click();

    await expect(page.getByTestId("tender-lifecycle")).toBeVisible();
    await expect(page.getByTestId("tender-submit")).toHaveCount(0);
    await expect(page.getByTestId("tender-cancel")).toHaveCount(0);
    await expect(page.getByText(/Nhập dự toán|Import estimate/)).toBeVisible();
  } finally {
    if (tenderId) await hardDeleteBusinessRoot(api, headers, `/api/tenders/${tenderId}`);
    if (customerId) await hardDeleteBusinessRoot(api, headers, `/api/customers/${customerId}`);
  }
});

test("tender plan assigns owners and deadlines and manages checklist files", async ({
  api,
  page,
  loginAs,
  loginInBrowserAs,
}, testInfo) => {
  test.slow();
  const token = await loginAs(TEST_USERS.salesManager);
  const headers = { Authorization: `Bearer ${token}` };
  const unique = Date.now().toString();
  let customerId = 0;
  let projectId = 0;
  let tenderId = 0;

  try {
    const customerResponse = await api.post("/api/customers", {
      headers,
      data: {
        ownerUserId: actorId(headers),
        type: "Individual",
        name: `Tender checklist customer ${unique}`,
        sourceCode: "marketing",
        primaryContact: {
          fullName: `Tender checklist contact ${unique}`,
          phone: `07${unique.slice(-8)}`,
          isPrimary: true,
        },
      },
    });
    expect(customerResponse.status(), await customerResponse.text()).toBe(201);
    customerId = (await customerResponse.json()).id as number;

    const projectResponse = await api.post("/api/operational-projects", {
      headers,
      data: {
        projectManagerUserId: actorId(headers),
        name: `Tender shared project ${unique}`,
        customerId,
        note: "Dự án có trước gói thầu theo quy trình NICON",
      },
    });
    expect(projectResponse.status(), await projectResponse.text()).toBe(201);
    projectId = (await projectResponse.json()).id as number;

    const tenderResponse = await api.post("/api/tenders", {
      headers,
      data: {
        name: `Tender checklist actions ${unique}`,
        customerId,
        operationalProjectId: projectId,
        invitationReceivedAt: new Date(Date.now() - 24 * 60 * 60 * 1_000).toISOString(),
        submissionDeadline: new Date(Date.now() + 14 * 24 * 60 * 60 * 1_000).toISOString(),
      },
    });
    expect(tenderResponse.status(), await tenderResponse.text()).toBe(201);
    const tender = await tenderResponse.json();
    tenderId = tender.id as number;
    const checklistItems = tender.checklistItems as Array<{
      id: number;
      templateCode: string | null;
      title: string;
    }>;
    expect(checklistItems.length).toBeGreaterThan(1);

    await loginInBrowserAs(page, TEST_USERS.salesManager);
    await page.setViewportSize({ width: 390, height: 844 });
    await page.goto("/admin/tenders", { waitUntil: "networkidle" });
    await expect(page.getByTestId("tender-list-cards")).toBeVisible();
    await expect(page.getByTestId("tender-list-table")).toBeHidden();
    await expectNoPageOverflow(page, "tender list at 390px");
    if (process.env.PLAYWRIGHT_VISUAL_EVIDENCE) {
      await page.screenshot({
        path: testInfo.outputPath("tender-list-mobile.png"),
        fullPage: true,
      });
    }

    await page.setViewportSize({ width: 768, height: 1024 });
    await expect(page.getByTestId("tender-list-cards")).toBeVisible();
    await expect(page.getByTestId("tender-list-table")).toBeHidden();
    await expectNoPageOverflow(page, "tender list at 768px");

    await page.setViewportSize({ width: 1280, height: 800 });
    await page.goto(`/admin/tenders/${tenderId}`, { waitUntil: "networkidle" });

    await page.getByTestId("tender-plan-tab-trigger").click();
    await expect(page.getByTestId("tender-plan-tab")).toContainText(
      /Kế hoạch đấu thầu|Tender plan/,
    );
    const readiness = page.getByTestId("tender-readiness");
    await expect(readiness).toContainText(/Kế hoạch|Plan/);
    await expect(readiness).toContainText(/Hồ sơ dự thầu|Bid dossier/);
    await expect(readiness).toContainText(/Tài chính|Finance/);
    await expect(readiness).toContainText(/Dự toán|Estimate/);
    await expect(readiness).toContainText(/Cổng 2|Gate 2/);
    await expect(readiness).toContainText(/Nộp thầu|Submission/);
    // Exactly one step is the one the tender waits on, and it is said in words.
    await expect(readiness.getByText(/Đang chờ bước này|Waiting on this step/)).toHaveCount(1);
    await expect(page.getByTestId("tender-next-step")).toBeVisible();
    await expect(page.getByTestId("tender-plan-tab")).toContainText(
      /Chưa giao nhóm việc cho phòng ban|No department work packages assigned/,
    );
    const assignDepartmentLink = page.getByRole("link", {
      name: /Giao việc cho phòng ban|Assign work to a department/,
    });
    await expect(assignDepartmentLink).toBeVisible();
    await assignDepartmentLink.click();
    await expect(page).toHaveURL(
      new RegExp(
        `/admin/work-packages\\?create=1&purpose=TenderPlanning&projectId=${projectId}&tenderId=${tenderId}`,
      ),
    );
    const packageDialog = page.getByRole("dialog");
    await expect(packageDialog).toBeVisible();
    await expect(packageDialog.getByTestId("work-package-purpose")).toContainText(
      /Kế hoạch đấu thầu|Tender planning/,
    );
    await expect(packageDialog.getByTestId("work-package-project")).toContainText(
      `Tender shared project ${unique}`,
    );
    const departmentSelect = packageDialog.getByTestId("work-package-department");
    await expect(departmentSelect).toBeEnabled();
    await departmentSelect.click();
    expect(await page.getByRole("option").count()).toBeGreaterThan(2);
    await page.keyboard.press("Escape");
    await page.keyboard.press("Escape");
    await page.goBack({ waitUntil: "networkidle" });
    await page.getByRole("tab", { name: /Kế hoạch đấu thầu|Tender plan/ }).click();
    await expect(page.getByRole("columnheader", { name: /^(STT|No\.)$/ })).toBeVisible();

    for (const item of checklistItems) {
      const key = item.templateCode ?? item.id;
      await expect(page.getByTestId(`tender-checklist-row-${key}-desktop`)).toBeVisible();
      if (item.templateCode === "capability") {
        await expect(page.getByTestId(`tender-checklist-library-${key}-desktop`)).toBeVisible();
        await expect(page.getByTestId(`tender-checklist-row-${key}-desktop`)).toContainText(
          /Phải chọn từ thư viện dùng chung|Select from shared library/,
        );
        await expect(page.getByTestId(`tender-checklist-upload-${key}-desktop`)).toHaveCount(0);
      } else {
        await expect(page.getByTestId(`tender-checklist-library-${key}-desktop`)).toHaveCount(0);
        await expect(page.getByTestId(`tender-checklist-upload-${key}-desktop`)).toBeVisible();
      }
    }

    const createCustomResponse = page.waitForResponse(
      (response) =>
        response.request().method() === "POST" &&
        response.url().endsWith(`/api/tenders/${tenderId}/checklist`),
    );
    await page.getByTestId("tender-checklist-add").click();
    await page.getByTestId("tender-checklist-custom-title").fill("Bản vẽ phối cảnh theo HSMT");
    await expect(page.getByTestId("tender-checklist-custom-required")).not.toBeChecked();
    await page
      .getByRole("dialog")
      .getByRole("combobox", { name: /Phần kế hoạch|Plan section/ })
      .click();
    await page.getByRole("option", { name: /Hồ sơ kỹ thuật|Technical documents/i }).click();
    await page.getByTestId("tender-checklist-custom-save").click();
    const createCustom = await createCustomResponse;
    expect(createCustom.status(), await createCustom.text()).toBe(200);
    const customItem = (await createCustom.json()).checklistItems.find(
      (item: { title: string }) => item.title === "Bản vẽ phối cảnh theo HSMT",
    ) as { id: number };
    const customRow = page.getByTestId(`tender-checklist-row-${customItem.id}-desktop`);
    await expect(customRow).toBeVisible();
    await page.getByTestId("tender-checklist-add").click();
    await expect(page.getByTestId("tender-checklist-custom-required")).not.toBeChecked();
    await page.keyboard.press("Escape");

    const checklistUrl = `**/api/tenders/${tenderId}/checklist/${customItem.id}`;
    let releaseFirstNote = () => {};
    const firstNoteGate = new Promise<void>((resolve) => {
      releaseFirstNote = resolve;
    });
    await page.route(checklistUrl, async (route) => {
      if (
        route.request().method() === "PATCH" &&
        route.request().postDataJSON().note === "First note"
      )
        await firstNoteGate;
      await route.continue();
    });
    const note = customRow.getByRole("textbox", { name: /Ghi chú|Note/ });
    const firstNote = page.waitForRequest(
      (request) =>
        request.method() === "PATCH" &&
        request.url().endsWith(`/checklist/${customItem.id}`) &&
        request.postDataJSON().note === "First note",
    );
    const updatedNote = page.waitForResponse(
      (response) =>
        response.request().method() === "PATCH" &&
        response.url().endsWith(`/checklist/${customItem.id}`) &&
        response.request().postDataJSON().note === "Second note",
    );
    try {
      await note.fill("First note");
      await note.blur();
      await firstNote;
      await note.fill("Second note");
      await note.blur();
      await expect(note).toHaveValue("Second note");
    } finally {
      releaseFirstNote();
    }
    expect((await updatedNote).status()).toBe(200);
    await page.unroute(checklistUrl);
    await expect(note).toHaveValue("Second note");

    const markNotApplicableResponse = page.waitForResponse(
      (response) =>
        response.request().method() === "PATCH" &&
        response.url().endsWith(`/api/tenders/${tenderId}/checklist/${customItem.id}`),
    );
    await customRow.getByRole("combobox", { name: /Trạng thái|Status/ }).click();
    await page.getByRole("option", { name: /Không áp dụng|Not applicable/ }).click();
    await page
      .getByTestId("tender-checklist-na-reason")
      .fill("HSMT không yêu cầu bản vẽ phối cảnh.");
    await page.getByTestId("tender-checklist-na-save").click();
    expect((await markNotApplicableResponse).status()).toBe(200);
    await expect(customRow).toContainText(/Không áp dụng|Not applicable/);

    const deleteCustomResponse = page.waitForResponse(
      (response) =>
        response.request().method() === "DELETE" &&
        response.url().endsWith(`/api/tenders/${tenderId}/checklist/${customItem.id}`),
    );
    await customRow.getByRole("button", { name: /Xóa mục hồ sơ|Delete document item/ }).click();
    const deletedCustom = await deleteCustomResponse;
    expect(deletedCustom.status()).toBe(200);
    // Every checklist write moves the tender version, so the next write sends this one.
    const { rowVersion: latestRowVersion } = await deletedCustom.json();
    await expect(customRow).toHaveCount(0);

    const capabilityItem = checklistItems.find((item) => item.templateCode === "capability");
    expect(capabilityItem).toBeTruthy();
    const capabilityKey = capabilityItem!.templateCode ?? capabilityItem!.id;
    await page.getByTestId(`tender-checklist-library-${capabilityKey}-desktop`).click();
    const libraryDialog = page.getByRole("dialog");
    await expect(libraryDialog).toBeVisible();
    await expect(
      libraryDialog.getByRole("heading", {
        name: /thư viện dùng chung|shared document library|共享文档库|共有文書ライブラリ/i,
      }),
    ).toBeVisible();
    await expect(libraryDialog.getByTestId("tender-library-target")).toHaveText(
      capabilityItem!.title,
    );
    await page.keyboard.press("Escape");
    await expect(libraryDialog).toBeHidden();

    const assigneeOptionsResponse = await api.get("/api/tenders/assignee-options", { headers });
    expect(assigneeOptionsResponse.status(), await assigneeOptionsResponse.text()).toBe(200);
    const assignee = (
      (await assigneeOptionsResponse.json()) as Array<{ id: number; fullName: string }>
    )[0];
    expect(assignee).toBeTruthy();
    const plannedItem = checklistItems[0];
    const plannedKey = plannedItem.templateCode ?? plannedItem.id;
    const ownerResponsePromise = page.waitForResponse(
      (response) =>
        response.request().method() === "PATCH" &&
        response.url().includes(`/api/tenders/${tenderId}/checklist/${plannedItem.id}`),
    );
    await page.getByTestId(`tender-checklist-owner-${plannedKey}-desktop`).click();
    await personOption(page, assignee.fullName).click();
    const ownerResponse = await ownerResponsePromise;
    expect(ownerResponse.status(), await ownerResponse.text()).toBe(200);
    expect(ownerResponse.request().headers()["if-match"]).toBe(`"${latestRowVersion}"`);
    expect(ownerResponse.headers().etag).toBeTruthy();
    expect(
      (await ownerResponse.json()).checklistItems.find(
        (item: { id: number }) => item.id === plannedItem.id,
      )?.ownerUserId,
    ).toBe(assignee.id);

    const deadline = new Date(Date.now() + 7 * 24 * 60 * 60 * 1_000).toISOString().slice(0, 10);
    const deadlineResponsePromise = page.waitForResponse(
      (response) =>
        response.request().method() === "PATCH" &&
        response.url().includes(`/api/tenders/${tenderId}/checklist/${plannedItem.id}`),
    );
    await page
      .getByTestId(`tender-checklist-row-${plannedKey}-desktop`)
      .locator('input[type="date"]')
      .fill(deadline);
    expect((await deadlineResponsePromise).status()).toBe(200);

    const target =
      checklistItems.find((item) => item.templateCode === "legal") ?? checklistItems[1];
    const targetKey = target.templateCode ?? target.id;
    await expect(page.getByTestId(`tender-checklist-row-${targetKey}-desktop`)).toContainText(
      /Hồ sơ theo gói thầu|Tender-specific document/,
    );
    await expect(page.getByTestId(`tender-checklist-library-${targetKey}-desktop`)).toHaveCount(0);

    const uploadResponsePromise = page.waitForResponse(
      (response) =>
        response.request().method() === "POST" &&
        response.url().includes(`/api/tenders/${tenderId}/checklist/${target.id}/upload`),
    );
    const fileChooserPromise = page.waitForEvent("filechooser");
    await page.getByTestId(`tender-checklist-upload-${targetKey}-desktop`).click();
    const fileChooser = await fileChooserPromise;
    await fileChooser.setFiles({
      name: `tender-checklist-${unique}.png`,
      mimeType: "image/png",
      buffer: ONE_PIXEL_PNG,
    });
    const uploadResponse = await uploadResponsePromise;
    expect(uploadResponse.status()).toBe(200);
    const uploadedTender = await uploadResponse.json();
    const uploadedFilePath =
      uploadedTender.checklistItems.find((item: { id: number }) => item.id === target.id)
        ?.filePath ?? null;
    expect(uploadedFilePath).toMatch(/^\/files\/tenders\/cl-[a-f0-9]{32}\.png$/);

    const previewTestId = `tender-checklist-preview-${targetKey}-desktop`;
    await expect(page.getByTestId(previewTestId)).toBeVisible();
    await page.getByTestId(previewTestId).click();
    await expect(page.getByTestId(`${previewTestId}-dialog`)).toBeVisible();
    const previewImage = page.getByTestId(`${previewTestId}-image`);
    await expect(previewImage).toBeVisible();
    await expect(previewImage).toHaveAttribute("src", /^blob:/);
    await page.keyboard.press("Escape");

    await page.setViewportSize({ width: 390, height: 844 });
    const mobileOwner = page.getByTestId(`tender-checklist-owner-${plannedKey}-mobile`);
    await expect(mobileOwner).toBeVisible();
    await expect(mobileOwner).toContainText(assignee.fullName);
    const mobileDeadline = page
      .getByTestId(`tender-checklist-row-${plannedKey}-mobile`)
      .locator('input[type="date"]');
    await expect(mobileDeadline).toHaveValue(deadline);
    // The API sends UTC without an offset; the limit is that instant's day in the display zone.
    const submissionDay = new Intl.DateTimeFormat("en-CA", { timeZone: "Asia/Ho_Chi_Minh" }).format(
      new Date(`${tender.submissionDeadline.replace(/Z$/, "")}Z`),
    );
    await expect(mobileDeadline).toHaveAttribute("max", submissionDay);
    expect((await mobileOwner.boundingBox())?.height).toBeGreaterThanOrEqual(36);
    const viewport = await page.evaluate(() => ({
      bodyWidth: document.body.scrollWidth,
      viewportWidth: window.innerWidth,
    }));
    expect(viewport.bodyWidth).toBeLessThanOrEqual(viewport.viewportWidth);
    await expectNoPageOverflow(page, "tender checklist at 390px");
    await expect(page.getByTestId("tender-detail-tabs")).toHaveJSProperty(
      "scrollWidth",
      await page.getByTestId("tender-detail-tabs").evaluate((element) => element.clientWidth),
    );

    await page.getByTestId("tender-plan-tab-trigger").click();
    await expect(page.getByTestId("tender-readiness")).toBeVisible();
    const mobileProcessWidths = await page.getByTestId("tender-readiness").evaluate((element) => ({
      client: element.clientWidth,
      scroll: element.scrollWidth,
    }));
    expect(mobileProcessWidths.scroll).toBeLessThanOrEqual(mobileProcessWidths.client);
    await expectNoPageOverflow(page, "tender plan at 390px");
    if (process.env.PLAYWRIGHT_VISUAL_EVIDENCE) {
      await page.screenshot({
        path: testInfo.outputPath("tender-plan-mobile.png"),
        fullPage: true,
      });
    }

    await page.setViewportSize({ width: 768, height: 1024 });
    await page.getByRole("tab", { name: /Kế hoạch đấu thầu|Tender plan/ }).click();
    await expect(page.getByTestId(`tender-checklist-row-${plannedKey}-mobile`)).toBeVisible();
    await expect(page.getByTestId(`tender-checklist-row-${plannedKey}-desktop`)).toBeHidden();
    await expectNoPageOverflow(page, "tender checklist at 768px");
    if (process.env.PLAYWRIGHT_VISUAL_EVIDENCE) {
      await page.screenshot({
        path: testInfo.outputPath("tender-checklist-tablet.png"),
        fullPage: true,
      });
    }
    // Isolate the confirmation from the approval workflow. Earlier requests in this
    // scenario exercise the real service. This state is supplied only to the browser.
    const requiredItem = uploadedTender.checklistItems.find(
      (item: { id: number; isRequired: boolean }) => item.isRequired,
    );
    expect(requiredItem).toBeTruthy();
    const gateApprovedTender = {
      ...uploadedTender,
      stage: "Submission",
      gateTwoCheckedAt: new Date().toISOString(),
      gateTwoApprovedAt: new Date().toISOString(),
    };
    let changes = 0;
    await page.route(`**/api/tenders/${tenderId}`, (route) =>
      route.fulfill({ json: gateApprovedTender }),
    );
    await page.route(`**/api/tenders/${tenderId}/checklist/${requiredItem.id}`, (route) => {
      changes++;
      expect(route.request().method()).toBe("PATCH");
      expect(route.request().headers()["if-match"]).toBe(`"${gateApprovedTender.rowVersion}"`);
      expect(route.request().postDataJSON()).toEqual({ isRequired: false });
      return route.fulfill({
        headers: { etag: '"new-version"' },
        json: {
          ...gateApprovedTender,
          gateTwoCheckedAt: null,
          gateTwoApprovedAt: null,
          checklistItems: gateApprovedTender.checklistItems.map((item: { id: number }) =>
            item.id === requiredItem.id ? { ...item, isRequired: false } : item,
          ),
        },
      });
    });
    await page.setViewportSize({ width: 390, height: 844 });
    await page.goto(`/admin/tenders/${tenderId}`, { waitUntil: "networkidle" });
    const requiredCheckbox = page
      .getByTestId(`tender-checklist-row-${requiredItem.templateCode ?? requiredItem.id}-mobile`)
      .getByRole("checkbox");
    await expect(requiredCheckbox).toBeChecked();
    await requiredCheckbox.click();
    const confirmation = page.getByRole("alertdialog");
    await expect(confirmation).toContainText(/Cổng 2|Gate 2/);
    expect(changes).toBe(0);
    await confirmation.getByRole("button", { name: /Huỷ|Hủy|Cancel/ }).click();
    await expect(requiredCheckbox).toBeChecked();
    expect(changes).toBe(0);
    await requiredCheckbox.click();
    await confirmation.getByRole("button", { name: /Lưu|Save/ }).click();
    await expect(requiredCheckbox).not.toBeChecked();
    expect(changes).toBe(1);
  } finally {
    if (tenderId) await hardDeleteBusinessRoot(api, headers, `/api/tenders/${tenderId}`);
    if (projectId)
      await hardDeleteBusinessRoot(api, headers, `/api/operational-projects/${projectId}`);
    if (customerId) await hardDeleteBusinessRoot(api, headers, `/api/customers/${customerId}`);
  }
});
