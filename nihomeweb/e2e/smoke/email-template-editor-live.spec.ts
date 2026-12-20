import { expect, test, TEST_USERS } from "../fixtures/auth";
import { openEmailTemplate } from "../fixtures/emailTemplates";

const contractTab = "Mẫu email gia hạn và kết thúc hợp đồng";
const approvalTab = "Duyệt nhóm công việc";
// Approval flow templates live in the shared queue; the preview frame is titled by the shared editor.
const sharedPreview = 'iframe[title="Xem trước mẫu (biến chưa thay thế)"]:visible';
const templatesPath = "/api/approval-emails/templates";
const offerCode = "input-price-offer.requested";

// These cases share editable site settings; run them in order on the live database.
test.describe.configure({ mode: "default" });

test("email editor exposes per-event templates without a shared layout editor", async ({
  page,
  loginInBrowserAs,
}) => {
  await loginInBrowserAs(page, TEST_USERS.superAdmin);
  await page.addInitScript(() => {
    if (window === window.top) localStorage.setItem("nicon_lang", "vi");
  });
  await page.goto("/admin/email-templates");
  await expect(page.getByRole("button", { name: "Giao diện chung" })).toHaveCount(0);
  await expect(page.locator('label[for="email-body"]')).toHaveText("Nội dung email");
  await openEmailTemplate(page, "Tiến độ tổng thể");
  const preview = page.frameLocator(sharedPreview);
  await expect(preview.locator('table[role="presentation"]')).toHaveCSS("max-width", "600px");
  await expect(preview.locator("body")).toContainText("PJ-2026-0007");
  for (const width of [390, 768, 1440]) {
    await page.setViewportSize({ width, height: 900 });
    expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(
      width,
    );
  }
});

test("schedule email preview uses server rendering at mobile and desktop widths", async ({
  page,
  loginInBrowserAs,
}, testInfo) => {
  await loginInBrowserAs(page, TEST_USERS.superAdmin);
  await page.addInitScript(() => {
    if (window === window.top) localStorage.setItem("nicon_lang", "vi");
  });
  await page.setViewportSize({ width: 390, height: 844 });
  await page.goto("/admin/email-templates");
  const previewResponse = page.waitForResponse((response) =>
    /\/api\/approval-emails\/templates\/project-schedule\.[a-z-]+\/preview$/.test(response.url()),
  );
  await openEmailTemplate(page, "Tiến độ tổng thể");
  const body = page.locator("#projectSchedule-email-body");
  await expect(body).toBeVisible();
  const originalBody = await body.inputValue();
  expect((await previewResponse).ok()).toBe(true);
  const frame = page.frameLocator(sharedPreview);
  await expect(frame.locator('table[role="presentation"]')).toHaveCSS("max-width", "600px");
  await expect(frame.locator("body")).toContainText("PJ-2026-0007");
  await expect(frame.locator("body")).toContainText("Nguyễn Văn An");
  for (const width of [390, 768, 1440]) {
    await page.setViewportSize({ width, height: 900 });
    expect(
      await frame
        .locator("body")
        .evaluate(() => document.documentElement.scrollWidth <= innerWidth),
    ).toBe(true);
    expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(
      width,
    );
    await page.locator(sharedPreview).screenshot({
      path: testInfo.outputPath(`schedule-email-preview-${width}.png`),
    });
  }
  await page.setViewportSize({ width: 390, height: 844 });

  await body.fill("<script>{{changeSummary}}</script>");
  await expect(page.getByRole("alert").filter({ visible: true })).toBeVisible();
  await body.fill(originalBody);
  await expect(frame.locator("body")).toContainText("PJ-2026-0007");
});

test("email editors share responsive previews and preserve drafts", async ({
  page,
  loginInBrowserAs,
}, testInfo) => {
  test.setTimeout(120_000);
  const errors: string[] = [];
  page.on("pageerror", (error) => errors.push(error.message));
  await loginInBrowserAs(page, TEST_USERS.superAdmin);
  await page.addInitScript(() => {
    if (window === window.top) localStorage.setItem("nicon_lang", "vi");
  });
  await page.goto("/admin/email-templates");

  for (const width of [390, 768, 1440]) {
    await page.setViewportSize({ width, height: 900 });
    for (const editor of [
      { tab: "Thông báo ứng tuyển", id: "email", token: "{{candidateName}}", desc: "Tên ứng viên" },
      { tab: "OTP xác thực", id: "email", token: "{{otpCode}}", desc: "Mã OTP" },
      { tab: "Báo giá", id: "email", token: "{{quoteCode}}", desc: "Mã báo giá" },
      { tab: contractTab, id: "renewal", token: "{{contractNumber}}", desc: "Số hợp đồng" },
      { tab: contractTab, id: "end", token: "{{endDate}}", desc: "Ngày kết thúc (dd/MM/yyyy)" },
      {
        tab: approvalTab,
        id: "approval-email",
        token: "{{workPackageCode}}",
        desc: "Mã nhóm công việc",
      },
    ]) {
      await openEmailTemplate(page, editor.tab);
      if (editor.tab === contractTab) {
        await page
          .getByRole("button", {
            name: editor.id === "renewal" ? "Nhắc gia hạn" : "Thông báo kết thúc",
            exact: true,
          })
          .click();
      }
      const subject = page.locator(`#${editor.id}-subject`);
      const body = page.locator(`#${editor.id}-body`);
      await expect(body).toBeVisible();
      const originalSubject = await subject.inputValue();
      const originalBody = await body.inputValue();
      const iframe = page.locator("iframe").filter({ visible: true });
      await expect(iframe.contentFrame().locator("body")).not.toBeEmpty();
      // The approval entry swaps its first local render for the server's sample-data preview.
      if (editor.tab === approvalTab)
        await expect(iframe.contentFrame().locator("body")).not.toContainText("{{recipientName}}");
      const originalPreviewText = await iframe.contentFrame().locator("body").innerText();
      if (editor.tab === contractTab || editor.tab === approvalTab) {
        const table = iframe.contentFrame().locator('table[role="presentation"]');
        await expect(table).toHaveCSS("max-width", "600px");
        // The letterhead has a white band and a red rule under the NICON name.
        await expect(table.locator('tr > td div[style*="background:#d91e36"]').first()).toHaveCSS(
          "background-color",
          "rgb(217, 30, 54)",
        );
        await expect(table.locator("tr > td").first()).toContainText("NICON");
        expect(
          await iframe
            .contentFrame()
            .locator("body")
            .evaluate(() => document.documentElement.scrollWidth <= window.innerWidth),
        ).toBe(true);
      }
      await expect(
        page.locator("header").getByRole("button", { name: "Lưu thay đổi", exact: true }),
      ).toBeVisible();
      await expect(
        page.locator("header").getByRole("button", { name: "Khôi phục", exact: true }),
      ).toBeVisible();

      await subject.fill("NICON draft ");
      await page.getByTitle(editor.desc, { exact: true }).filter({ visible: true }).click();
      await expect(subject).toHaveValue(`NICON draft ${editor.token}`);
      // An approval flow body must keep its {{link}}; the shared editor previews only a valid body.
      const draft =
        editor.tab === approvalTab
          ? '<p>NICON preview <a href="{{link}}">Mở</a></p>'
          : "<p>NICON preview </p>";
      await body.fill(draft);
      await expect(iframe.contentFrame().locator("body")).toContainText("NICON preview");
      await body.selectText();
      await body.press("ArrowLeft");
      await page.getByTitle(editor.desc, { exact: true }).filter({ visible: true }).click();
      await expect(body).toHaveValue(`${editor.token}${draft}`);
      await expect(iframe).toHaveAttribute("sandbox", "");
      if (editor.tab === approvalTab) {
        // An approval body must start with a tag, so a variable placed first is refused with the rule.
        await expect(page.getByRole("alert").filter({ visible: true })).toContainText("{{link}}");
      } else {
        await expect(iframe.contentFrame().locator("body")).toContainText(`NICON preview`);
        await expect(iframe.contentFrame().locator("body")).toContainText(editor.token);
      }
      await page.getByRole("button", { name: "Toàn màn hình", exact: true }).click();
      await expect(page.getByRole("button", { name: "Thu nhỏ", exact: true })).toHaveAttribute(
        "aria-expanded",
        "true",
      );
      await page.keyboard.press("Escape");
      await expect(page.getByRole("button", { name: "Toàn màn hình", exact: true })).toBeVisible();

      await openEmailTemplate(page, editor.tab === approvalTab ? contractTab : approvalTab);
      await openEmailTemplate(page, editor.tab);
      await expect(subject).toHaveValue(`NICON draft ${editor.token}`);
      await subject.fill(originalSubject);
      await body.fill(originalBody);
      await expect(iframe.contentFrame().locator("body")).toHaveText(originalPreviewText, {
        useInnerText: true,
      });
      expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(
        width,
      );
      if (editor.tab === contractTab || editor.tab === approvalTab) {
        await iframe.scrollIntoViewIfNeeded();
        await iframe.screenshot({ path: testInfo.outputPath(`${editor.id}-${width}-preview.png`) });
        await page.evaluate(() => window.scrollTo({ top: 0, behavior: "instant" }));
        await page.screenshot({
          path: testInfo.outputPath(`${editor.id}-${width}.png`),
          fullPage: true,
        });
      }
    }
  }
  expect(errors).toEqual([]);
});

test("header actions save the selected template and restore saved content", async ({
  page,
  api,
  loginAs,
  loginInBrowserAs,
}) => {
  const headers = { Authorization: `Bearer ${await loginAs(TEST_USERS.superAdmin)}` };
  const contractPath = "/api/site-settings/contract-reminder-templates";
  const approvalPath = `${templatesPath}/${offerCode}`;
  type SharedTemplate = {
    code: string;
    enabled: boolean;
    subject: string;
    body: string;
    rowVersion: string;
  };
  const sharedTemplate = async () => {
    const response = await api.get(templatesPath, { headers });
    expect(response.ok()).toBe(true);
    return ((await response.json()) as SharedTemplate[]).find((item) => item.code === offerCode)!;
  };
  // The shared list answers the GET for the approval entry; a contract reads its own path.
  const read = async (path: string) =>
    path === approvalPath ? sharedTemplate() : (await api.get(path, { headers })).json();
  const contractResponse = await api.get(contractPath, { headers });
  expect(contractResponse.ok()).toBe(true);
  const contract = await contractResponse.json();
  const approval = await sharedTemplate();
  await loginInBrowserAs(page, TEST_USERS.superAdmin);
  await page.addInitScript(() => {
    if (window === window.top) localStorage.setItem("nicon_lang", "vi");
  });
  await page.goto("/admin/email-templates");
  try {
    for (const editor of [
      {
        tab: contractTab,
        id: "renewal",
        path: contractPath,
        key: "renewalSubject",
        subject: "NICON renewal {{contractNumber}}",
      },
      {
        tab: contractTab,
        id: "end",
        path: contractPath,
        key: "endSubject",
        subject: "NICON end {{contractNumber}}",
      },
      {
        tab: approvalTab,
        id: "approval-email",
        path: approvalPath,
        key: "subject",
        subject: "NICON approval {{workPackageCode}}",
      },
    ]) {
      await openEmailTemplate(page, editor.tab);
      if (editor.tab === contractTab)
        await page
          .getByRole("button", {
            name: editor.id === "renewal" ? "Nhắc gia hạn" : "Thông báo kết thúc",
            exact: true,
          })
          .click();
      // The work package entry lists several codes; edit the one the API check reads.
      if (editor.tab === approvalTab)
        await page.locator("#approval-template").selectOption(offerCode);
      const subject = page.locator(`#${editor.id}-subject`);
      await subject.fill(editor.subject);
      const saved = page.waitForResponse(
        (response) => response.url().endsWith(editor.path) && response.request().method() === "PUT",
      );
      await page.getByRole("button", { name: "Lưu thay đổi", exact: true }).click();
      expect((await saved).ok()).toBe(true);
      await expect(page.getByRole("status").filter({ hasText: "Đã lưu" })).toBeVisible();
      expect((await read(editor.path))[editor.key]).toBe(editor.subject);
      await subject.fill("Unsaved draft");
      await page.getByRole("button", { name: "Khôi phục", exact: true }).click();
      await expect(subject).toHaveValue(editor.subject);
      const body = page.locator(`#${editor.id}-body`);
      const originalBody = await body.inputValue();
      await body.fill("<p>Missing required variables</p>");
      await page.getByRole("button", { name: "Lưu thay đổi", exact: true }).click();
      // The save error and the preview error both show once the preview call returns, so take the first.
      await expect(page.getByRole("alert").first()).toBeVisible();
      await body.fill(originalBody);
      await page.getByRole("button", { name: "Khôi phục", exact: true }).click();
      await expect(body).toHaveValue(originalBody);
    }
  } finally {
    expect((await api.put(contractPath, { headers, data: contract })).ok()).toBe(true);
    // Saving bumped the row version; restore the original text on the current one.
    const { rowVersion } = await sharedTemplate();
    const { enabled, subject, body } = approval;
    expect(
      (await api.put(approvalPath, { headers, data: { enabled, subject, body, rowVersion } })).ok(),
    ).toBe(true);
  }
});
