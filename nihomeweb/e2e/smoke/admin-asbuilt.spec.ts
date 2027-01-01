import { test, expect, TEST_USERS } from "../fixtures/auth";
import {
  createDesignProject,
  createOwnCustomer,
  getOperationalProjectId,
} from "../fixtures/designProjects";
import { addProjectMember, seededUserId, endAddedProjectMembers } from "../fixtures/seededUsers";

/**
 * NIH-145 M4 As-built dossier end-to-end. Real path through the
 * running docker stack. Verifies:
 *
 *   1. An administrator provisions a DesignProject and its team (fixture only).
 *   2. The /admin/construction/asbuilt page renders + accepts the
 *      New document dialog.
 *   3. The architect drafts and submits the dossier; the PM approves it via the
 *      dedicated /approve endpoint and removes it.
 *   4. Completeness roll-up reflects Approved category coverage.
 *   5. SALE is blocked from the API.
 */

const uid = () => Math.random().toString(36).slice(2, 8);

test.describe("NIH-145 — As-built dossier (real-user flow)", () => {
  // Team membership grants design view rights; end it so later specs see the seeded roles.
  test.afterEach(endAddedProjectMembers);

  test("the architect drafts and submits; the PM approves and completeness updates", async ({
    page,
    api,
    loginAs,
    loginInBrowserAs,
    baseURL,
  }) => {
    test.slow();

    // Fixture: an administrator provisions the project and its team.
    const adminHeader = { Authorization: `Bearer ${await loginAs(TEST_USERS.superAdmin)}` };
    const customerId = await createOwnCustomer(api, adminHeader, "AB");

    const projSuffix = uid();
    const pmId = await seededUserId(api, adminHeader, TEST_USERS.pm);
    const projectId = await createDesignProject(api, {
      headers: adminHeader,
      name: `E2E-AB ${projSuffix}`,
      customerId,
      projectManagerUserId: pmId,
    });

    const operationalProjectId = await getOperationalProjectId(api, adminHeader, projectId);
    await addProjectMember(
      api,
      adminHeader,
      operationalProjectId,
      TEST_USERS.architect,
      "Architect",
      "KTS",
    );
    const authHeader = { Authorization: `Bearer ${await loginAs(TEST_USERS.pm)}` };
    await loginInBrowserAs(page, TEST_USERS.architect);
    // The CM/BCH workspaces scope by operational project; deep-link into the
    // created scope instead of relying on which project the shell preselects.
    await Promise.all([
      page.waitForResponse(
        (r) =>
          r.url().includes("/api/as-built-documents") &&
          r.url().includes(`operationalProjectId=${operationalProjectId}`),
      ),
      page.goto(`${baseURL}/admin/construction/asbuilt?projectId=${operationalProjectId}`, {
        waitUntil: "networkidle",
      }),
    ]);
    await page.evaluate(() => {
      const region = document.querySelector('[aria-label*="Notifications ("]');
      region?.remove();
    });
    await expect(page.getByTestId("asbuilt-page")).toBeVisible();

    // Create a Drawing document
    await page.getByTestId("asbuilt-new").click();
    await page.waitForSelector('[data-testid="asbuilt-form-title"]');
    const titleText = `E2E as-built ${uid()}`;
    const documentPath = "/process-assets/files/501e798356d44d8792986b936ac2d100.pdf";
    const documentResponse = await api.get(documentPath);
    expect(documentResponse.ok()).toBeTruthy();
    expect(documentResponse.headers()["content-type"]).toContain("application/pdf");
    expect((await documentResponse.body()).subarray(0, 5).toString()).toBe("%PDF-");
    await page.getByTestId("asbuilt-form-title").fill(titleText);
    await page.getByTestId("asbuilt-form-file-url").fill(documentPath);
    await Promise.all([
      page.waitForResponse(
        (r) =>
          r.url().endsWith("/api/as-built-documents") &&
          r.request().method() === "POST" &&
          r.status() === 201,
      ),
      // Not forced: the dialog animates in, so a forced click can fire at the
      // pre-animation coordinates, miss the button and time the POST out.
      page.getByTestId("asbuilt-form-save").click(),
    ]);
    await page.waitForResponse(
      (r) => r.url().includes("/api/as-built-documents?") && r.request().method() === "GET",
    );

    const row = page.locator('[data-testid^="asbuilt-row-"]').filter({ hasText: titleText });
    await expect(row).toBeVisible();
    await expect(row.locator('[data-testid^="asbuilt-row-view-"]')).toBeVisible();
    await expect(row.locator('[data-testid^="asbuilt-row-edit-"]')).toBeVisible();
    await expect(row.locator('[data-testid^="asbuilt-row-archive-"]')).toBeVisible();

    // API validation feedback keeps the user's input in the open form.
    await page.getByTestId("asbuilt-new").click();
    await page.getByTestId("asbuilt-form-title").fill(titleText);
    await Promise.all([
      page.waitForResponse(
        (r) =>
          r.url().endsWith("/api/as-built-documents") &&
          r.request().method() === "POST" &&
          r.status() === 400,
      ),
      page.getByTestId("asbuilt-form-save").click(),
    ]);
    await expect(page.getByTestId("asbuilt-form-title")).toHaveValue(titleText);
    await expect(page.getByText(/đã tồn tại|already exists/i)).toBeVisible();
    await page.keyboard.press("Escape");

    // Edit the draft and verify the list reflects the saved value.
    await row.locator('[data-testid^="asbuilt-row-view-"]').click();
    await page.getByTestId("asbuilt-detail-file-preview").click();
    const preview = page.getByTestId("asbuilt-detail-file-preview-pdf");
    await expect(preview).toBeVisible();
    await expect
      .poll(() => preview.evaluate((canvas: HTMLCanvasElement) => canvas.width))
      .toBeGreaterThan(0);
    await page.getByTestId("asbuilt-detail-file-preview-close").click();
    await expect(page.getByTestId("asbuilt-detail-file-preview-dialog")).toHaveCount(0);
    await page.getByTestId("asbuilt-edit").click();
    const updatedTitle = `${titleText} updated`;
    await page.getByTestId("asbuilt-form-title").fill(updatedTitle);
    await Promise.all([
      page.waitForResponse(
        (r) =>
          /\/api\/as-built-documents\/\d+$/.test(r.url()) &&
          r.request().method() === "PUT" &&
          r.status() === 200,
      ),
      page.getByTestId("asbuilt-form-save").click(),
    ]);
    const updatedRow = page
      .locator('[data-testid^="asbuilt-row-"]')
      .filter({ hasText: updatedTitle });
    await expect(updatedRow).toBeVisible();
    // Close the record's own drawer: the edit dialog above it may still be fading out, and
    // both close buttons are translated. Escape would go to whichever layer is on top.
    await page
      .getByRole("dialog", { name: updatedTitle })
      .getByRole("button", { name: /^(Close|Đóng)$/ })
      .click();

    await page.getByTestId("asbuilt-sort").click();
    await page.getByRole("option", { name: /Recently updated|Mới cập nhật/i }).click();
    await expect(page.getByTestId("asbuilt-sort")).toContainText(/Recently updated|Mới cập nhật/i);

    const downloadPromise = page.waitForEvent("download");
    await page.getByTestId("asbuilt-export").click();
    const download = await downloadPromise;
    expect(download.suggestedFilename()).toMatch(/^as-built-documents-\d{4}-\d{2}-\d{2}\.csv$/);

    await updatedRow.click();

    // Draft → Submitted
    await page.getByTestId("asbuilt-submit").click();
    const submitConfirm = page.getByRole("alertdialog").getByTestId("asbuilt-action-confirm");
    await expect(submitConfirm).toBeVisible();
    await Promise.all([
      page.waitForResponse(
        (r) => /\/api\/as-built-documents\/\d+\/status$/.test(r.url()) && r.status() === 200,
      ),
      submitConfirm.click(),
    ]);
    // The architect does not approve their own dossier; the PM does.
    await expect(page.getByTestId("asbuilt-approve")).toHaveCount(0);
    await loginInBrowserAs(page, TEST_USERS.pm);
    await page.goto(`${baseURL}/admin/construction/asbuilt?projectId=${operationalProjectId}`, {
      waitUntil: "networkidle",
    });
    await page.locator('[data-testid^="asbuilt-row-"]').filter({ hasText: updatedTitle }).click();
    await expect(page.getByTestId("asbuilt-approve")).toBeVisible();

    // Submitted → Approved via /approve
    await page.getByTestId("asbuilt-approve").click();
    const approveConfirm = page.getByRole("alertdialog").getByTestId("asbuilt-action-confirm");
    await expect(approveConfirm).toBeVisible();
    await Promise.all([
      page.waitForResponse(
        (r) => /\/api\/as-built-documents\/\d+\/approve$/.test(r.url()) && r.status() === 200,
      ),
      approveConfirm.click(),
    ]);

    await expect
      .poll(
        async () => {
          const list = await api.get(
            `/api/as-built-documents?operationalProjectId=${operationalProjectId}&pageSize=50`,
            { headers: authHeader },
          );
          if (!list.ok()) return { status: "err", completedRequiredCategories: 0 };
          const body = await list.json();
          const match = (body.items as Array<{ title: string; status: string }>).find(
            (i) => i.title === updatedTitle,
          );
          return {
            status: match?.status ?? "missing",
            completedRequiredCategories: body.completedRequiredCategories,
          };
        },
        { timeout: 5_000 },
      )
      .toMatchObject({ status: "Approved", completedRequiredCategories: 1 });

    // An approved document is evidence: only the archive with a reason, and it can be restored.
    await page.getByTestId("asbuilt-record-archive").click();
    await page.locator("#record-archive-reason").fill("Lập nhầm hồ sơ hoàn công");
    await page.getByTestId("record-archive-confirm").click();
    const approvedRow = page
      .locator('[data-testid^="asbuilt-row-"]')
      .filter({ hasText: updatedTitle });
    await expect(approvedRow).toHaveCount(0);
    await page.getByTestId("record-archived-view").click();
    await expect(approvedRow).toContainText("Lập nhầm hồ sơ hoàn công");
    await approvedRow.locator('[data-testid^="asbuilt-row-view-"]').click();
    await page.getByTestId("record-restore").click();
    await page.getByTestId("record-restore-confirm").click();
    await expect(approvedRow).toHaveCount(0);
    await page.getByTestId("record-active-view").click();
    await expect(approvedRow).toBeVisible();
  });

  test("SALE role is blocked from as-built endpoints", async ({ api, loginAs }) => {
    const token = await loginAs(TEST_USERS.sale);
    const res = await api.get("/api/as-built-documents", {
      headers: { Authorization: `Bearer ${token}` },
    });
    expect(res.status()).toBe(403);
  });
});

test("the as-built menu checks the as-built view permission", async ({
  page,
  loginInBrowserAs,
}) => {
  await page.addInitScript(() => localStorage.setItem("nicon_lang", "en"));
  await loginInBrowserAs(page, TEST_USERS.pm);
  await page.goto("/admin");
  const designGroup = page.locator('aside button[aria-controls="admin-nav-group-design"]');
  const link = page.locator('#admin-nav-group-design a[href="/admin/construction/asbuilt"]');
  await designGroup.click();
  await expect(link).toBeVisible();
  await link.click();
  await expect(page).toHaveURL(/\/admin\/construction\/(?:asbuilt|cm\/quality\?tab=asbuilt)$/);
  await loginInBrowserAs(page, TEST_USERS.sale);
  await page.goto("/admin");
  if (await designGroup.isVisible()) await designGroup.click();
  await expect(page.locator('aside a[href="/admin/construction/asbuilt"]')).toHaveCount(0);
  await page.goto("/admin/construction/asbuilt");
  await expect(page.getByTestId("asbuilt-page")).toHaveCount(0);
});
