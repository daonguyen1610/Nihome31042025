import { test, expect, TEST_USERS, actorId } from "../fixtures/auth";
import { createOwnCustomer } from "../fixtures/designProjects";
import { hardDeleteBusinessRoot } from "../fixtures/hardDelete";

test("template tabs preserve drafts and submission delivers the confirmed approval email", async ({
  page,
  api,
  loginAs,
  loginInBrowserAs,
}, testInfo) => {
  test.skip(!process.env.MAIL_SINK_URL, "Requires an isolated, non-relaying SMTP sink");
  test.setTimeout(180_000);
  const headers = { Authorization: `Bearer ${await loginAs(TEST_USERS.superAdmin)}` };
  const writes = () => ({ ...headers, "Idempotency-Key": crypto.randomUUID() });
  const marker = `APPROVAL-${Date.now()}`;
  // The input price offer request is one of the work package codes of the shared approval queue.
  const templatePath = "/api/approval-emails/templates/input-price-offer.requested";
  type SharedTemplate = {
    code: string;
    enabled: boolean;
    subject: string;
    body: string;
    rowVersion: string;
  };
  const offerTemplate = async () =>
    (
      (await (
        await api.get("/api/approval-emails/templates", { headers })
      ).json()) as SharedTemplate[]
    ).find((item) => item.code === "input-price-offer.requested")!;
  const original = await offerTemplate();
  let customerId = 0,
    projectId = 0,
    opportunityId = 0,
    packageId = 0;
  const errors: string[] = [];
  page.on("pageerror", (error) => errors.push(error.message));
  try {
    await page.addInitScript(() => {
      if (window === window.top) localStorage.setItem("nicon_lang", "vi");
    });
    await loginInBrowserAs(page, TEST_USERS.superAdmin);
    await page.goto("/admin/email-templates");
    const contractTab = page.getByRole("button", {
      name: "Mẫu email gia hạn và kết thúc hợp đồng",
      exact: true,
    });
    const approvalTab = page.getByRole("button", { name: "Duyệt nhóm công việc", exact: true });
    await expect(contractTab).toBeVisible();
    await expect(page.locator("#renewal-subject")).not.toBeVisible();
    await contractTab.click();
    await expect(page.locator("#renewal-subject")).toBeVisible();
    const renewal = await page.locator("#renewal-subject").inputValue();
    await page.locator("#renewal-subject").fill("Draft retained {{contractNumber}}");
    await page.getByRole("button", { name: "Báo giá", exact: true }).click();
    await expect(page.locator("#email-subject")).toBeVisible();
    await contractTab.click();
    await expect(page.locator("#renewal-subject")).toHaveValue("Draft retained {{contractNumber}}");
    await page.locator("#renewal-subject").fill(renewal);
    await approvalTab.click();
    await page.locator("#approval-email-subject").fill(`${marker} {{workPackageCode}}`);
    await page
      .locator("#approval-email-body")
      .fill(
        `<div><p>${marker}</p><p>{{recipientName}} – {{senderName}}</p><p>{{workPackageCode}} {{workPackageName}}</p><p>{{recordType}} {{recordReference}}</p><p><a href="{{link}}">Mở nhóm công việc</a></p></div>`,
      );
    await page.getByRole("button", { name: "Lưu thay đổi", exact: true }).click();
    await expect(page.getByRole("status").filter({ hasText: "Đã lưu" })).toBeVisible();
    for (const width of [390, 768, 1440]) {
      await page.setViewportSize({ width, height: 900 });
      if (width < 1024) {
        await expect(page.locator("aside").first()).not.toBeInViewport();
      }
      await page.evaluate(() => window.scrollTo(0, 0));
      expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(
        width,
      );
      await page.screenshot({
        path: testInfo.outputPath(`templates-${width}.png`),
        fullPage: true,
      });
    }

    customerId = await createOwnCustomer(api, headers, "NICON approval email");
    let response = await api.post("/api/operational-projects", {
      headers: writes(),
      data: {
        projectManagerUserId: actorId(writes()),
        name: "NICON nhà máy An Phú – duyệt giá MEP",
        customerId,
      },
    });
    expect(response.ok(), await response.text()).toBeTruthy();
    projectId = (await response.json()).id;
    response = await api.post("/api/opportunities", {
      headers: writes(),
      data: {
        ownerUserId: actorId(writes()),
        name: "Cải tạo cơ điện nhà máy An Phú",
        customerId,
        operationalProjectId: projectId,
        estimatedValue: 500000000,
        winProbability: 50,
      },
    });
    expect(response.ok(), await response.text()).toBeTruthy();
    opportunityId = (await response.json()).id;
    // A Procurement officer prepares and sends the offer, as at NICON.
    const officerHeaders = {
      Authorization: `Bearer ${await loginAs(TEST_USERS.procurementOfficer)}`,
    };
    const officer = (await (
      await api.get("/api/users/me", { headers: officerHeaders })
    ).json()) as { id: number; email: string };
    const options = await (await api.get("/api/work-packages/options", { headers })).json();
    const department = options.departments.find(
      (item: { code: string }) => item.code === "PROCUREMENT",
    );
    const lead = options.users.find(
      (item: { userId: number; roleGroupId: number; roleCode: string; canLead: boolean }) =>
        // Only who holds the price approval right may approve the price: the Procurement head.
        item.roleGroupId === department.id && item.roleCode === "DEPT_HEAD" && item.canLead,
    );
    expect(lead).toBeTruthy();
    response = await api.post("/api/work-packages", {
      headers: writes(),
      data: {
        kind: "Project",
        purpose: "ProcurementInputPricing",
        name: "Cung ứng lập giá đầu vào MEP An Phú",
        operationalProjectId: projectId,
        sourceOpportunityId: opportunityId,
        departmentRoleGroupId: department.id,
        leadUserId: lead.userId,
      },
    });
    expect(response.ok(), await response.text()).toBeTruthy();
    packageId = (await response.json()).id;
    response = await api.post(`/api/work-packages/${packageId}/input-price-offers`, {
      headers: { ...officerHeaders, "Idempotency-Key": crypto.randomUUID() },
      data: {
        vendorId: options.vendors[0].id,
        supplierReference: marker,
        currency: "VND",
        validUntil: new Date(Date.now() + 30 * 86400000).toISOString(),
        lines: [
          {
            itemCode: "MEP-01",
            description: "Cáp điện chống cháy",
            unit: "m",
            quantity: 1000,
            unitPrice: 85000,
            vatPercent: 8,
          },
        ],
      },
    });
    expect(response.ok(), await response.text()).toBeTruthy();
    await loginInBrowserAs(page, TEST_USERS.procurementOfficer);
    await page.goto(`/admin/work-packages/${packageId}`);
    await page.getByRole("button", { name: "Gửi duyệt", exact: true }).click();
    await page.getByRole("alertdialog").getByRole("button", { name: "Tiếp tục" }).click();
    // The picker list is a dialog too while it fades out.
    const dialog = page
      .getByRole("dialog")
      .filter({ has: page.getByRole("combobox", { name: "Người duyệt" }) });
    // Nobody is preselected: the email is shown once the sender picks the approver.
    await dialog.getByRole("combobox", { name: "Người duyệt" }).click();
    // Type the name and press Enter: the option list re-renders while the preview loads, so a click can miss it.
    await page.keyboard.type(lead.name);
    await expect(page.getByRole("option", { name: new RegExp(lead.name) })).toBeVisible();
    await page.keyboard.press("Enter");
    // No address is typed: the email goes to the chosen approver's account address.
    await expect(dialog.getByLabel("Người nhận", { exact: true })).toHaveCount(0);
    await expect(dialog).toContainText(marker);
    await expect(dialog.frameLocator("iframe").locator("body")).toContainText(marker);
    await expect(dialog.frameLocator("iframe").locator("body")).not.toContainText("{{");
    for (const width of [390, 768, 1440]) {
      await page.setViewportSize({ width, height: 900 });
      expect(
        await dialog.evaluate((element) => element.scrollWidth <= element.clientWidth),
      ).toBeTruthy();
      await dialog.screenshot({ path: testInfo.outputPath(`approval-preview-${width}.png`) });
    }
    // Cancel has no workflow or SMTP side effect.
    await dialog.getByRole("button", { name: "Huỷ", exact: true }).click();
    const before = await (await api.get(`/api/work-packages/${packageId}`, { headers })).json();
    expect(before.inputPriceOffers[0].status).toBe("Draft");
    expect(before.approvalEmails).toEqual([]);
    await page.getByRole("button", { name: "Gửi duyệt", exact: true }).click();
    await page.getByRole("alertdialog").getByRole("button", { name: "Tiếp tục" }).click();
    const contacts = (await (
      await api.get(`/api/work-packages/${packageId}/email-contacts`, { headers })
    ).json()) as { userId: number; name: string; email: string }[];
    const copied = contacts
      .filter((contact) => contact.userId !== lead.userId && contact.userId !== officer.id)
      .slice(0, 2);
    expect(copied).toHaveLength(2);
    await dialog.getByRole("combobox", { name: "Người duyệt" }).click();
    // Type the name and press Enter: the option list re-renders while the preview loads, so a click can miss it.
    await page.keyboard.type(lead.name);
    await expect(page.getByRole("option", { name: new RegExp(lead.name) })).toBeVisible();
    await page.keyboard.press("Enter");
    const confirm = dialog.getByRole("button", { name: "Gửi duyệt và thông báo", exact: true });
    const checklist = dialog.getByTestId("people-checklist");
    for (const contact of copied) {
      await checklist.getByRole("searchbox").fill(contact.email);
      await checklist.getByRole("checkbox").first().check();
      // Each CC change renders the email again before it can be sent.
      await expect(confirm).toBeEnabled();
    }
    await expect(
      checklist.getByRole("list", { name: "Đã chọn" }).getByRole("listitem"),
    ).toHaveCount(2);
    const ccEmails = copied.map((contact) => contact.email);
    await dialog.getByRole("button", { name: "Gửi duyệt và thông báo", exact: true }).click();
    await expect(dialog).not.toBeVisible();
    await expect(page.getByTestId("approval-email-feedback")).toContainText(
      /Đã gửi duyệt|Đã gửi thành công/,
    );
    await expect
      .poll(
        async () => {
          const result = await (
            await api.get(`/api/work-packages/${packageId}`, { headers })
          ).json();
          return result.approvalEmails[0]?.status;
        },
        { timeout: 60_000, intervals: [1000, 3000] },
      )
      .toBe("Sent");
    const mailbox = await api.get(`${process.env.MAIL_SINK_URL}/messages`);
    expect(mailbox.ok()).toBeTruthy();
    const messages = (await mailbox.json()) as {
      recipient: string;
      recipients: string[];
      raw: string;
    }[];
    const delivered = messages.filter(
      (message) => message.recipient === lead.email && message.raw.includes(marker),
    );
    expect(delivered).toHaveLength(1);
    // The sender is always copied on the request (FR-037).
    const copiedEmails = [officer.email, ...ccEmails];
    expect(delivered[0].recipients.sort()).toEqual([lead.email, ...copiedEmails].sort());
    expect(delivered[0].raw).toContain("Cc:");
    for (const address of copiedEmails) expect(delivered[0].raw).toContain(address);
    await expect(page.getByTestId("approval-email-feedback")).toContainText("Đã gửi thành công");
    await page.reload();
    await expect(page.getByText("Đã gửi", { exact: true })).toBeVisible();
    const ccLine = page.getByText(/^CC: /);
    for (const address of copiedEmails) await expect(ccLine).toContainText(address);
    expect(errors).toEqual([]);
  } finally {
    const { enabled, subject, body } = original;
    const { rowVersion } = await offerTemplate();
    const restore = await api.put(templatePath, {
      headers,
      data: { enabled, subject, body, rowVersion },
    });
    expect(restore.ok(), await restore.text()).toBeTruthy();
    if (packageId) await hardDeleteBusinessRoot(api, writes(), `/api/work-packages/${packageId}`);
    if (opportunityId)
      await hardDeleteBusinessRoot(api, headers, `/api/opportunities/${opportunityId}`);
    if (projectId)
      await hardDeleteBusinessRoot(api, headers, `/api/operational-projects/${projectId}`);
    if (customerId) await hardDeleteBusinessRoot(api, headers, `/api/customers/${customerId}`);
  }
});
