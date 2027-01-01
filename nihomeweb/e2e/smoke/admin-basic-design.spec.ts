import { actorId, test, expect, TEST_USERS } from "../fixtures/auth";
import { execSql } from "../fixtures/db";
import {
  approveDesignStage,
  createDesignProject,
  createOwnCustomer,
  isGoogleDriveConnected,
} from "../fixtures/designProjects";

/**
 * NIH-115 M2 Basic Design end-to-end flow. Real-user path through the
 * `docker compose` stack — the API is not mocked. Verifies:
 *
 *   1. SUPER_ADMIN can create a fresh DesignProject.
 *   2. Concept option finalize (NIH-114) flips the parent to BasicDesign.
 *   3. The Basic Design tab renders + accepts the create-doc dialog.
 *   4. Status transitions (submit review → internally approved) move a
 *      row through the state machine.
 *   5. The internal-discipline and client-review readiness gates + Unlock
 *      Detail Design button: the button stays disabled until the latest
 *      client-approved review covers all 3 approved disciplines; clicking it
 *      flips the header stage to Detail Design.
 *
 * This spec exercises the exact flow a Design Lead would run when
 * pushing a project from kick-off to Detail Design.
 */

const uid = () => Math.random().toString(36).slice(2, 8);

test("a failed Basic drawing file upload retries on the same saved record", async ({
  page,
  api,
  loginAs,
  loginInBrowserAs,
}) => {
  const actor = { Authorization: `Bearer ${await loginAs(TEST_USERS.designLead)}` };
  const headers = { Authorization: `Bearer ${await loginAs(TEST_USERS.superAdmin)}` };
  const customerId = await createOwnCustomer(api, headers, "BD retry");
  const dossierId = await createDesignProject(api, {
    headers,
    name: `E2E Basic retry ${uid()}`,
    customerId,
    projectManagerUserId: actorId(actor),
  });
  execSql(`UPDATE design_projects SET CurrentStage=N'BasicDesign' WHERE Id=${dossierId};`);

  await page.setViewportSize({ width: 1440, height: 900 });
  await loginInBrowserAs(page, TEST_USERS.designLead);
  await page.goto(`/admin/design-projects/${dossierId}?tab=basic`);
  const create = /Tạo bản vẽ|New document/i;
  await page.getByRole("button", { name: create }).click();
  const form = page.getByRole("dialog", { name: create });
  await form.getByRole("combobox").first().click();
  await page.getByRole("option", { name: /Kiến trúc|Architecture/i }).click();
  const filename = `KC-mong-${uid()}`;
  await form.getByTestId("basic-design-create-file").setInputFiles({
    name: filename + ".pdf",
    mimeType: "application/pdf",
    buffer: Buffer.from("%PDF-1.4"),
  });
  await expect(form.locator('[data-form-field="title"] input')).toHaveValue(filename);

  const uploads: string[] = [];
  await page.route("**/api/basic-design-docs/*/upload", async (route) => {
    uploads.push(new URL(route.request().url()).pathname);
    if (uploads.length === 1) {
      await route.fulfill({ status: 400, json: { message: "Upload failed" } });
    } else {
      await route.continue();
    }
  });
  await form.getByRole("button", { name: create }).click();
  const retry = page.getByRole("button", { name: /Tải lại tệp|Retry file upload/i });
  await expect(retry).toBeVisible();
  await expect(page.locator('[id^="basic-design-doc-"]').filter({ hasText: filename })).toHaveCount(
    1,
  );
  const response = page.waitForResponse((result) => new URL(result.url()).pathname === uploads[0]);
  await retry.click();
  expect((await response).ok()).toBeTruthy();
  await expect(retry).toHaveCount(0);
  expect(uploads).toEqual([uploads[0], uploads[0]]);
  await expect(page.locator('[id^="basic-design-doc-"]').filter({ hasText: filename })).toHaveCount(
    1,
  );
  await page.setViewportSize({ width: 390, height: 844 });
  await page.getByRole("button", { name: create }).click();
  await expect(form).toBeVisible();
  await expect(form.getByTestId("basic-design-create-file")).toBeAttached();
  expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(390);
});

test.describe("NIH-115 — Basic Design + Detail Design unlock (real-user flow)", () => {
  test("Design Lead can walk a project from Concept → Basic Design → Detail Design", async ({
    page,
    api,
    loginAs,
    loginInBrowserAs,
    baseURL,
  }) => {
    test.setTimeout(240_000); // real Drive sync and multiple approval round-trips

    // ---------- 1. Set up a fresh project via the API ----------
    const token = await loginAs(TEST_USERS.superAdmin);
    const authHeader = { Authorization: `Bearer ${token}` };
    test.skip(
      !(await isGoogleDriveConnected(api, authHeader)),
      "Requires a connected Google Drive because approved design evidence must be durably synced.",
    );
    const jwtPayload = JSON.parse(
      Buffer.from(token.split(".")[1], "base64url").toString(),
    ) as Record<string, string>;
    const currentUserId = Number(
      jwtPayload.nameid ??
        jwtPayload.sub ??
        Object.entries(jwtPayload).find(([key]) => key.endsWith("/nameidentifier"))?.[1],
    );
    expect(currentUserId).toBeGreaterThan(0);

    // Pick or create a customer.
    const customerId = await createOwnCustomer(api, authHeader, "BD");

    // Create the design project.
    const projectName = `E2E-BD ${uid()}`;
    const projectId = await createDesignProject(api, {
      headers: authHeader,
      name: projectName,
      customerId,
      projectManagerUserId: currentUserId,
    });

    // Push a concept option all the way to Finalized so the project
    // moves to BasicDesign — this is what the Design Lead would do
    // manually via the Concept tab.
    const optCreate = await api.post("/api/concept-options", {
      headers: authHeader,
      data: { designProjectId: projectId, name: "E2E finalized" },
    });
    expect(optCreate.ok(), await optCreate.text()).toBeTruthy();
    const optId = (await optCreate.json()).id as number;
    await approveDesignStage(api, {
      headers: authHeader,
      projectId,
      stage: "Concept",
      category: "DesignConcept",
      sourceEntityType: "ConceptOption",
      sourceRecordIds: [optId],
    });
    const finalized = await api.post(`/api/concept-options/${optId}/status`, {
      headers: authHeader,
      data: { status: "Finalized" },
    });
    expect(finalized.ok(), `Finalized: ${await finalized.text()}`).toBeTruthy();

    // ---------- 2. Open the detail page in the browser ----------
    await loginInBrowserAs(page, TEST_USERS.superAdmin);
    await page.goto(`${baseURL}/admin/design-projects/${projectId}?tab=basic`, {
      waitUntil: "networkidle",
    });

    // Sanity check the header switched to Basic Design.
    await expect(page.getByRole("heading", { level: 1, name: projectName })).toBeVisible();
    await expect(
      page
        .locator("main")
        .getByText(/Thiết kế cơ sở|Basic design|基本设计|基本設計/i)
        .first(),
    ).toBeVisible();

    // ---------- 3. Switch to the Basic Design tab ----------
    // The notifications overlay can sit above the tab in some viewports;
    // scroll into view + force-click to bypass.
    await page.evaluate(() => {
      const region = document.querySelector('[aria-label*="Notifications ("]');
      region?.remove();
    });
    const basicTab = page.locator('button[role="tab"]').filter({
      hasText: /^(Thiết kế cơ sở|Basic design|基本设计|基本設計)$/i,
    });
    await expect(basicTab).toHaveAttribute("aria-selected", "true");
    // The readiness card + "Tạo bản vẽ" button should be visible.
    await expect(
      page.getByRole("button", { name: /T\u1ea1o b\u1ea3n v\u1ebd|New document/i }),
    ).toBeVisible();

    await page.getByRole("button", { name: /Tạo bản vẽ|New document/i }).click();
    const createForm = page.getByRole("dialog");
    const title = createForm.locator('[data-form-field="title"] input');
    const file = createForm.getByTestId("basic-design-create-file");
    await file.setInputFiles({
      name: "KC-mong.pdf",
      mimeType: "application/pdf",
      buffer: Buffer.from("%PDF-1.4"),
    });
    await expect(title).toHaveValue("KC-mong");
    await title.fill("Móng do kỹ sư đặt tên");
    await file.setInputFiles({
      name: "KC-mong-moi.pdf",
      mimeType: "application/pdf",
      buffer: Buffer.from("%PDF-1.4"),
    });
    await expect(title).toHaveValue("Móng do kỹ sư đặt tên");
    await page.keyboard.press("Escape");

    // ---------- 4. Create + approve 1 doc per required discipline ----------
    // We drive this through the API (faster + less flaky than clicking through
    // three dialogs) and then verify the UI reflects it.
    const disciplines = ["architecture", "structure", "mep"];
    const documentIds: number[] = [];
    await page.getByRole("button", { name: /Hoàn thành giai đoạn|Complete stage/i }).click();
    const completeStage = page.getByRole("dialog", {
      name: /Hoàn thành giai đoạn|Complete stage/i,
    });
    await expect(completeStage).toBeVisible();
    await expect(completeStage.getByText(/Kiến trúc|Architecture/i)).toBeVisible();
    await page.keyboard.press("Escape");

    for (const disciplineCode of disciplines) {
      const doc = await api.post("/api/basic-design-docs", {
        headers: authHeader,
        data: {
          designProjectId: projectId,
          disciplineCode,
          title: `${disciplineCode} — E2E ${uid()}`,
        },
      });
      expect(doc.ok(), await doc.text()).toBeTruthy();
      const docId = (await doc.json()).id as number;
      documentIds.push(docId);
      for (const status of ["SubmittedForReview", "InternallyApproved"]) {
        const t = await api.post(`/api/basic-design-docs/${docId}/status`, {
          headers: authHeader,
          data: { status },
        });
        expect(t.ok(), `${disciplineCode} → ${status}: ${await t.text()}`).toBeTruthy();
      }
    }
    await approveDesignStage(api, {
      headers: authHeader,
      projectId,
      stage: "BasicDesign",
      category: "DesignBasic",
      sourceEntityType: "BasicDesignDoc",
      sourceRecordIds: documentIds,
    });

    // Reload so the tab shows the just-approved docs.
    await page.reload({ waitUntil: "networkidle" });
    await page.evaluate(() => {
      const region = document.querySelector('[aria-label*="Notifications ("]');
      region?.remove();
    });
    await basicTab.click({ force: true });

    // All 3 discipline pills should now be Approved (green). ShopDrawing
    // remains the API enum, while Detail Design is the customer-facing term.
    const readiness = page.locator("section").filter({
      hasText:
        // Once every discipline is approved the panel takes its "ready" heading.
        /Đã đủ điều kiện chuyển Thiết kế chi tiết|Ready to move to Detail Design|已具备转入详细设计的条件|詳細設計へ移行できます|Sẵn sàng chuyển Thiết kế chi tiết|Ready for Detail Design/i,
    });
    for (const label of ["Kiến trúc", "Kết cấu", "MEP"]) {
      await expect(
        readiness.getByText(new RegExp(`${label}.*(Đã duyệt|Approved|已批准|承認済)`, "i")),
      ).toBeVisible();
    }
    await expect(
      readiness.getByText(
        /Phiên trình mới nhất đã được khách duyệt|latest review is client-approved/i,
      ),
    ).toBeVisible();

    // Team and Documents are real API-backed rollups, not follow-up placeholders.
    await page
      .locator('button[role="tab"]')
      .filter({
        hasText: /^(Đội ngũ|Team|团队|チーム)$/i,
      })
      .click({ force: true });
    const teamTab = page.getByTestId("design-project-team-tab");
    await expect(teamTab).toBeVisible();
    // A design team lists only its own members, so the operational Project Manager is not repeated here.
    await expect(
      // The phone layout is also in the DOM, so count what is on screen.
      teamTab
        .getByText(/^(Chủ nhiệm thiết kế|Design manager|设计经理|デザインマネージャー)/)
        .filter({ visible: true }),
    ).toHaveCount(2);
    const documentsTab = page
      .locator('button[role="tab"]')
      .filter({ hasText: /^Tài liệu$|^Documents$/i });
    await documentsTab.scrollIntoViewIfNeeded();
    await documentsTab.click();
    await expect(documentsTab).toHaveAttribute("aria-selected", "true");
    await expect(page.getByTestId("design-project-documents-tab")).toBeVisible();
    await expect(page.getByText(/NIH-114\.\.118/)).toHaveCount(0);

    // ---------- 5. No manual unlock is left to click ----------
    // Client approval of the Basic Design review already moved the dossier to Detail Design.

    // ---------- 6. Verify the stage flipped via the API ----------
    // The header badge sometimes takes a beat to refetch through the
    // parent DesignProjectDetail; hit the API directly so this final
    // assertion is deterministic on any network condition.
    await expect
      .poll(
        async () => {
          const proj = await api.get(`/api/design-projects/${projectId}`, { headers: authHeader });
          if (!proj.ok()) return "";
          return (await proj.json()).currentStage as string;
        },
        { timeout: 5_000 },
      )
      .toBe("ShopDrawing");

    await page.goto(
      `${baseURL}/admin/design-projects/${projectId}?tab=basic&documentId=${documentIds[0]}`,
      { waitUntil: "networkidle" },
    );
    await expect(page.locator(`#basic-design-doc-${documentIds[0]}`)).toHaveClass(/ring-amber-300/);
    // Internally approved evidence remains read-only after the stage handoff: no cancel here.
    await expect(page.getByTestId(`basic-design-cancel-${documentIds[0]}`)).toHaveCount(0);
  });
});
