import { randomUUID } from "node:crypto";
import path from "node:path";
import { actorId, expect, test, TEST_USERS } from "../fixtures/auth";
import { passGate1 } from "../fixtures/opportunityGate";
import { approveProjectBoq } from "../fixtures/projectBoq";

/**
 * MoM §5 (meeting 2026-10-03) pre-contract cross-department controls, driven in
 * the browser against the real stack: Cung ứng quotes suppliers and
 * sub-contractors on a project work package so Kinh doanh can price the output
 * quote, and Tài chính – Kế toán joins twice — commercial review before the
 * customer email, financial dossier review before the tender is submitted.
 *
 * The quote-send checks only run in the blocked direction, so no customer email
 * is ever handed to the configured SMTP server. The allowed direction is
 * covered by nihomebackend.integration.tests/Controllers/
 * PrecontractCrossDepartmentControlsTests.cs.
 *
 * Set E2E_SHOT_DIR to keep one screenshot per verified screen.
 */

type Body = Record<string, unknown>;
type Call = (
  name: keyof typeof TEST_USERS,
  method: "get" | "post" | "put" | "patch",
  url: string,
  data?: unknown,
) => Promise<Body>;
type DepartmentMember = {
  userId: number;
  name: string;
  roleGroupId: number;
  canLead: boolean;
  account: keyof typeof TEST_USERS;
};
test.beforeEach(() => {
  test.skip(!process.env.MAIL_SINK_URL, "Approval submissions require the isolated SMTP sink");
});
const shotDir = process.env.E2E_SHOT_DIR;
const tomorrow = (days: number) =>
  new Date(Date.now() + days * 86_400_000).toISOString().slice(0, 10);

/**
 * Resolve the people who drive a department flow from the API instead of from
 * hardcoded seeded names. The work-package lead must be an active member of the
 * receiving department who may assign work, and the maker must be a different
 * member of the same department, because the author of a business record can
 * never decide it. Only members with a known test account can be driven in the
 * browser.
 */
const resolveDepartment = async (call: Call, groupCode: string) => {
  const directory = (await call("superAdmin", "get", "/api/users?take=200")).items as {
    id: number;
    phoneNumber: string;
  }[];
  const accountByPhone = new Map(
    Object.entries(TEST_USERS).map(([key, user]) => [
      user.phoneNumber,
      key as keyof typeof TEST_USERS,
    ]),
  );
  const phoneById = new Map(directory.map((item) => [item.id, item.phoneNumber]));
  const options = await call("salesManager", "get", "/api/work-packages/options");
  const department = (options.departments as { id: number; code: string }[]).find(
    (group) => group.code === groupCode,
  )!;
  expect(department, `department ${groupCode} is seeded`).toBeTruthy();
  const members = (options.users as Omit<DepartmentMember, "account">[])
    .filter(
      (user) =>
        user.roleGroupId === department.id && accountByPhone.has(phoneById.get(user.userId) ?? ""),
    )
    .map((user) => ({ ...user, account: accountByPhone.get(phoneById.get(user.userId)!)! }));
  return { department, options, members };
};

/** The work-package permissions the caller's own account carries. */
const permissionsOf = async (call: Call, account: keyof typeof TEST_USERS) => {
  const response = await call(account, "get", "/api/users/me/permissions");
  return (response.permissions as string[]) ?? [];
};

/**
 * Pick the two people the flow needs. The lead chairs the work package — the
 * server accepts only a member who may assign work — and decides the record,
 * which for input prices also takes the price approval right.
 * The maker records it, so it must be a different member whose own role may
 * both record work-package records and read the master data the offer dialog
 * needs (`/work-packages/options` is limited to manage/assign); otherwise the
 * dialog opens with an empty vendor list. Capabilities are read from each
 * account instead of assuming seeded names.
 */
const pickLeadAndMaker = async (call: Call, groupCode: string, members: DepartmentMember[]) => {
  let lead: DepartmentMember | undefined;
  for (const member of members.filter((item) => item.canLead)) {
    if ((await permissionsOf(call, member.account)).includes("work.packages.approve-price")) {
      lead = member;
      break;
    }
  }
  expect(lead, `a member of ${groupCode} may lead work packages and approve prices`).toBeTruthy();
  let maker: DepartmentMember | undefined;
  for (const member of members) {
    if (member.userId === lead!.userId) continue;
    const permissions = await permissionsOf(call, member.account);
    const canRecord = permissions.includes("work.packages.progress");
    const readsMasterData =
      permissions.includes("work.packages.manage") || permissions.includes("work.packages.assign");
    if (canRecord && readsMasterData) {
      maker = member;
      break;
    }
  }
  expect(maker, `another member of ${groupCode} may record input prices`).toBeTruthy();
  return { lead: lead!, maker: maker! };
};

/**
 * A department user only sees a project work package when they are on the
 * project team, and the pre-contract departments must be added to the project
 * before they can work in it.
 */
const addProjectMembers = async (
  call: Call,
  projectId: number,
  members: { phoneNumber: string; position: string }[],
) => {
  const users = (await call("superAdmin", "get", "/api/users?take=200")).items as {
    id: number;
    phoneNumber: string;
  }[];
  for (const member of members) {
    const user = users.find((item) => item.phoneNumber === member.phoneNumber)!;
    await call("salesManager", "post", `/api/operational-projects/${projectId}/team/members`, {
      userId: user.id,
      position: member.position,
      startedAt: new Date(Date.now() - 86_400_000).toISOString(),
      roles: [{ roleCode: "Observer", scope: "Project" }],
    });
  }
};

test.describe("MoM §5 pre-contract department controls", () => {
  test("Cung ứng quotes suppliers on a work package and the lead approves independently", async ({
    api,
    loginAs,
    loginInBrowserAs,
    page,
  }) => {
    test.setTimeout(180_000);
    await page.setViewportSize({ width: 1440, height: 900 });

    const tokens = new Map<string, string>();
    const call = async (
      name: keyof typeof TEST_USERS,
      method: "get" | "post" | "put" | "patch",
      url: string,
      data?: unknown,
    ) => {
      if (!tokens.has(name)) tokens.set(name, await loginAs(TEST_USERS[name]));
      const headers = {
        Authorization: `Bearer ${tokens.get(name)!}`,
        "Idempotency-Key": randomUUID(),
      };
      const response = await api[method](url, { headers, data });
      expect(
        response.ok(),
        `${method.toUpperCase()} ${url}: ${await response.text()}`,
      ).toBeTruthy();
      const text = await response.text();
      return (text ? JSON.parse(text) : {}) as Body;
    };
    const shot = async (file: string) => {
      if (shotDir) await page.screenshot({ path: path.join(shotDir, file), fullPage: true });
    };

    // ---- Setup: a converted lead owns the shared project and the opportunity.
    const suffix = randomUUID().slice(0, 8);
    const salesManagerHeaders = {
      Authorization: `Bearer ${await loginAs(TEST_USERS.salesManager)}`,
    };
    const lead = await call("salesManager", "post", "/api/leads", {
      ownerUserId: actorId(salesManagerHeaders),
      name: `Ông Võ Hoàng Long ${suffix}`,
      phone: `09${Math.floor(10_000_000 + Math.random() * 89_999_999)}`,
      email: `long.vo.${suffix}@saigonpack.test`,
      companyName: `Công ty TNHH Bao bì Sài Gòn ${suffix}`,
      sourceCode: "marketing",
    });
    const converted = await call("salesManager", "post", `/api/leads/${lead.id}/convert`, {
      address: "Lô B7, KCN Tân Tạo, TP.HCM",
      representativeName: "Võ Hoàng Long",
    });
    const opportunityId = converted.convertedOpportunityId as number;
    let opportunity = await call("salesManager", "get", `/api/opportunities/${opportunityId}`);
    const projectId = opportunity.operationalProjectId as number;
    expect(projectId, "lead conversion opens the operational project").toBeTruthy();

    const { options, members } = await resolveDepartment(call, "PROCUREMENT");
    // Maker: the Cung ứng officer who collects supplier prices.
    // Checker: the work package lead, a different person in the same department.
    const { lead: departmentLead, maker } = await pickLeadAndMaker(call, "PROCUREMENT", members);
    const vendor = (options.vendors as { id: number; code: string; name: string }[])[0];
    await addProjectMembers(call, projectId, [
      { phoneNumber: TEST_USERS[maker.account].phoneNumber, position: "Cán bộ Cung ứng" },
      { phoneNumber: TEST_USERS[departmentLead.account].phoneNumber, position: "Chủ trì Cung ứng" },
    ]);

    // ---- Kinh doanh assigns the input-price work to Cung ứng from the project.
    await loginInBrowserAs(page, TEST_USERS.salesManager);
    await page.addInitScript(() => localStorage.setItem("nicon_lang", "vi"));
    await page.goto(
      `/admin/work-packages?create=1&purpose=ProcurementInputPricing&projectId=${projectId}&opportunityId=${opportunityId}`,
      { waitUntil: "networkidle" },
    );

    const createDialog = page.getByRole("dialog");
    await expect(createDialog.getByText("Cung ứng báo giá đầu vào")).toBeVisible();
    // The purpose fixes the receiving department: a pre-contract price request
    // can only go to Cung ứng, and it never carries an execution contract.
    await expect(createDialog.getByText("Phòng ban nhận việc")).toBeVisible();
    await expect(createDialog.getByText("Công việc chung")).toBeHidden();
    await createDialog.locator('input[maxlength="300"]').fill(`Giá đầu vào kết cấu thép ${suffix}`);
    await createDialog
      .locator('textarea[maxlength="4000"]')
      .fill(
        "Cung ứng lấy báo giá nhà cung cấp thép và thầu phụ MEP để Kinh doanh chốt báo giá đầu ra.",
      );
    await createDialog.getByRole("combobox").last().click();
    await page.getByRole("option", { name: departmentLead.name }).click();
    await shot("s5-01-giao-viec-cung-ung.png");
    await createDialog.getByRole("button", { name: "Tạo nhóm công việc" }).click();

    await expect(page).toHaveURL(/\/admin\/work-packages\/\d+$/);
    const packageId = Number(page.url().split("/").pop());
    await expect(page.getByText("Cung ứng báo giá đầu vào").first()).toBeVisible();
    await expect(
      page.getByRole("heading", { name: "Báo giá nhà cung cấp / thầu phụ" }),
    ).toBeVisible();

    // ---- Cung ứng records the supplier offer on the same work package.
    await loginInBrowserAs(page, TEST_USERS[maker.account]);
    await page.goto(`/admin/work-packages/${packageId}`, { waitUntil: "networkidle" });
    await page.getByRole("button", { name: "Thêm báo giá đầu vào" }).click();
    const priceDialog = page.getByRole("dialog");
    await priceDialog.getByRole("combobox").first().click();
    await page.getByRole("option", { name: new RegExp(vendor.code) }).click();
    await priceDialog.getByLabel("Số báo giá nhà cung cấp", { exact: true }).fill(`BG-${suffix}`);
    await priceDialog.locator('input[type="date"]').fill(tomorrow(30));
    await priceDialog.getByPlaceholder("Mã hạng mục").fill("KC-THEP-01");
    await priceDialog.getByPlaceholder("Mô tả").fill("Kết cấu thép mạ kẽm nhúng nóng");
    await priceDialog.getByPlaceholder("Đơn vị").fill("kg");
    await priceDialog.getByLabel("Khối lượng").fill("12500");
    await priceDialog.getByLabel("Đơn giá").fill("21500");
    await shot("s5-02-nhap-gia-dau-vao.png");
    await priceDialog.getByRole("button", { name: "Lưu thay đổi" }).click();

    const offerCard = page.locator("article").filter({ hasText: `BG-${suffix}` });
    await expect(offerCard.getByText("Bản nháp")).toBeVisible();
    // Money leaves the API as a plain number and must reach the screen grouped.
    const detail = await call("salesManager", "get", `/api/work-packages/${packageId}`);
    const offer = (detail.inputPriceOffers as Body[])[0];
    const grouped = new Intl.NumberFormat("en-US", { maximumFractionDigits: 2 }).format(
      offer.grandTotal as number,
    );
    await expect(
      offerCard.getByText(new RegExp(`${grouped.replace(/\./g, "\\.")} ₫`)).first(),
    ).toBeVisible();

    await offerCard.getByRole("button", { name: "Gửi duyệt" }).click();
    await page.getByRole("alertdialog").getByRole("button", { name: "Tiếp tục" }).click();
    const approvalDialog = page.getByRole("dialog");
    // Nobody is preselected: the sender picks the approver, then the email is shown.
    await approvalDialog.getByRole("combobox", { name: "Người duyệt" }).click();
    // Type the name and press Enter: the option list re-renders while the preview loads, so a click can miss it.
    await page.keyboard.type(departmentLead.name);
    await expect(page.getByRole("option", { name: new RegExp(departmentLead.name) })).toBeVisible();
    await page.keyboard.press("Enter");
    // CC is picked from NICON users; its search field needs room for the focus ring.
    const ccSearch = approvalDialog.getByTestId("people-checklist").getByRole("searchbox");
    await ccSearch.focus();
    const focusSpace = await ccSearch.evaluate((element) => {
      const scrollArea = element.closest(".overflow-y-auto")!;
      const input = element.getBoundingClientRect();
      const area = scrollArea.getBoundingClientRect();
      return { left: input.left - area.left, right: area.right - input.right };
    });
    expect(focusSpace.left).toBeGreaterThanOrEqual(4);
    expect(focusSpace.right).toBeGreaterThanOrEqual(4);
    await expect(
      approvalDialog
        .frameLocator("iframe")
        .getByRole("link", { name: "Mở nhóm công việc để duyệt" }),
    ).toHaveAttribute("href", `${new URL(page.url()).origin}/admin/work-packages/${packageId}`);
    await approvalDialog
      .getByRole("button", { name: "Gửi duyệt và thông báo", exact: true })
      .click();
    await expect(offerCard.getByText("Chờ duyệt")).toBeVisible();
    await shot("s5-03-cho-duyet-gia-dau-vao.png");

    // ---- Four eyes: the author is not offered the decision; it waits for the chosen approver.
    await expect(offerCard.getByRole("button", { name: "Phê duyệt" })).toHaveCount(0);
    await expect(offerCard.getByText(/^Chờ .+ duyệt$/)).toBeVisible();
    await page.reload({ waitUntil: "networkidle" });
    await expect(
      page
        .locator("article")
        .filter({ hasText: `BG-${suffix}` })
        .getByText("Chờ duyệt"),
    ).toBeVisible();

    // ---- The work package lead approves; only then is the price usable.
    await loginInBrowserAs(page, TEST_USERS[departmentLead.account]);
    await page.goto(`/admin/work-packages/${packageId}`, { waitUntil: "networkidle" });
    const leadCard = page.locator("article").filter({ hasText: `BG-${suffix}` });
    await leadCard.getByRole("button", { name: "Phê duyệt" }).click();
    await expect(leadCard.getByText("Đã duyệt")).toBeVisible();
    await shot("s5-04-gia-dau-vao-da-duyet.png");

    const approved = await call("salesManager", "get", `/api/work-packages/${packageId}`);
    expect((approved.inputPriceOffers as Body[])[0].status as string).toBe("Approved");

    // The delivery card stays aligned with the task card at tablet and mobile widths.
    for (const width of [768, 390]) {
      await page.setViewportSize({ width, height: 844 });
      await page.reload({ waitUntil: "networkidle" });
      const taskCard = page
        .locator("section")
        .filter({ has: page.getByText("Đầu việc của phòng") });
      const deliveryCard = page.getByTestId("approval-email-history");
      await expect(deliveryCard).toBeVisible();
      const taskBox = await taskCard.boundingBox();
      const deliveryBox = await deliveryCard.boundingBox();
      expect(taskBox).not.toBeNull();
      expect(deliveryBox).not.toBeNull();
      expect(Math.abs(deliveryBox!.x - taskBox!.x)).toBeLessThan(2);
      expect(Math.abs(deliveryBox!.width - taskBox!.width)).toBeLessThan(2);
      const dimensions = await page.locator("html").evaluate((element) => ({
        clientWidth: element.clientWidth,
        scrollWidth: element.scrollWidth,
      }));
      expect(dimensions.scrollWidth).toBeLessThanOrEqual(dimensions.clientWidth);
    }
  });

  test("a quote can only use an approved input price and cannot be sent before Finance signs off", async ({
    api,
    loginAs,
    loginInBrowserAs,
    page,
  }) => {
    test.setTimeout(180_000);
    await page.setViewportSize({ width: 1440, height: 900 });

    const tokens = new Map<string, string>();
    const call = async (
      name: keyof typeof TEST_USERS,
      method: "get" | "post" | "put" | "patch",
      url: string,
      data?: unknown,
    ) => {
      if (!tokens.has(name)) tokens.set(name, await loginAs(TEST_USERS[name]));
      const headers = {
        Authorization: `Bearer ${tokens.get(name)!}`,
        "Idempotency-Key": randomUUID(),
      };
      const response = await api[method](url, { headers, data });
      expect(
        response.ok(),
        `${method.toUpperCase()} ${url}: ${await response.text()}`,
      ).toBeTruthy();
      const text = await response.text();
      return (text ? JSON.parse(text) : {}) as Body;
    };
    const shot = async (file: string) => {
      if (shotDir) await page.screenshot({ path: path.join(shotDir, file), fullPage: true });
    };

    const suffix = randomUUID().slice(0, 8);
    const salesManagerHeaders = {
      Authorization: `Bearer ${await loginAs(TEST_USERS.salesManager)}`,
    };
    const lead = await call("salesManager", "post", "/api/leads", {
      ownerUserId: actorId(salesManagerHeaders),
      name: `Bà Đỗ Thanh Hà ${suffix}`,
      phone: `09${Math.floor(10_000_000 + Math.random() * 89_999_999)}`,
      email: `ha.do.${suffix}@vinamech.test`,
      companyName: `Công ty CP Cơ khí Vina ${suffix}`,
      sourceCode: "marketing",
    });
    const converted = await call("salesManager", "post", `/api/leads/${lead.id}/convert`, {
      address: "Khu công nghiệp Long Hậu, Long An",
      representativeName: "Đỗ Thanh Hà",
    });
    const opportunityId = converted.convertedOpportunityId as number;
    let opportunity = await call("salesManager", "get", `/api/opportunities/${opportunityId}`);
    const projectId = opportunity.operationalProjectId as number;
    passGate1(opportunityId);
    for (const targetStage of ["Qualification", "Proposal", "Negotiation"]) {
      opportunity = await call(
        "salesManager",
        "patch",
        `/api/opportunities/${opportunityId}/stage`,
        {
          targetStage,
          rowVersion: opportunity.rowVersion,
        },
      );
    }

    // The salesperson owns and sends the quote: the Kinh doanh head checks it, so they cannot own it.
    // Whoever enters a quote never approves it either, so this fixture is entered by neither approver.
    const salesperson = await call("sale", "get", "/api/users/me");
    const quote = await call("superAdmin", "post", "/api/quotes", {
      opportunityId,
      draftOnly: true,
      ownerUserId: salesperson.id,
      note: `Chờ giá đầu vào kết cấu thép nhà xưởng Vina ${suffix}`,
    });
    const quoteId = quote.id as number;

    // The quote owns a Procurement request with independently approved offers.
    const procurement = await resolveDepartment(call, "PROCUREMENT");
    const finance = await resolveDepartment(call, "FINANCE");
    const { lead: procurementLead, maker: priceMaker } = await pickLeadAndMaker(
      call,
      "PROCUREMENT",
      procurement.members,
    );
    const accountant = finance.members.find((member) => member.canLead)!;
    expect(accountant, "a member of FINANCE may lead the commercial review").toBeTruthy();
    const vendor = (procurement.options.vendors as { id: number; code: string; name: string }[])[0];
    await addProjectMembers(call, projectId, [
      { phoneNumber: TEST_USERS[priceMaker.account].phoneNumber, position: "Cán bộ Cung ứng" },
      { phoneNumber: TEST_USERS[accountant.account].phoneNumber, position: "Kế toán dự án" },
    ]);

    await loginInBrowserAs(page, TEST_USERS.salesManager);
    await page.addInitScript(() => localStorage.setItem("nicon_lang", "vi"));
    await page.goto(`/admin/quotes/${quoteId}`, { waitUntil: "networkidle" });
    await page.getByRole("link", { name: "Yêu cầu giá đầu vào" }).click();
    await expect(page.getByTestId("work-package-source-quote")).toContainText(quote.code);
    await page.getByTestId("work-package-name").fill(`Giá đầu vào kết cấu thép Vina ${suffix}`);
    await page.getByTestId("work-package-lead").click();
    await page.getByRole("option", { name: procurementLead.name }).click();
    await page.getByRole("dialog").getByRole("button", { name: "Tạo nhóm công việc" }).click();
    await expect(page).toHaveURL(/\/admin\/work-packages\/\d+$/);
    const pricePackageId = Number(new URL(page.url()).pathname.split("/").pop());
    await expect(
      page.getByRole("link", { name: new RegExp(`Báo giá nguồn.*${quote.code}`) }),
    ).toHaveAttribute("href", `/admin/quotes/${quoteId}`);
    const pricePackage = await call("salesManager", "get", `/api/work-packages/${pricePackageId}`);
    expect(pricePackage.sourceQuoteId).toBe(quoteId);
    expect(pricePackage.sourceOpportunityId).toBe(opportunityId);
    let offer = await call(
      priceMaker.account,
      "post",
      `/api/work-packages/${pricePackageId}/input-price-offers`,
      {
        vendorId: vendor.id,
        supplierReference: `BG-VINA-${suffix}`,
        currency: "VND",
        validUntil: `${tomorrow(30)}T23:59:59.000Z`,
        lines: [
          {
            itemCode: "KC-THEP-01",
            description: "Kết cấu thép mạ kẽm nhúng nóng",
            unit: "kg",
            quantity: 12_500,
            unitPrice: 21_500,
            vatPercent: 8,
          },
        ],
      },
    );
    const approvalPreview = await call(
      priceMaker.account,
      "post",
      `/api/work-packages/${pricePackageId}/input-price-offers/${offer.id}/approval-email-preview`,
    );
    offer = await call(
      priceMaker.account,
      "post",
      `/api/work-packages/${pricePackageId}/input-price-offers/${offer.id}/submit`,
      {
        rowVersion: offer.rowVersion,
        previewToken: approvalPreview.previewToken,
      },
    );
    const approvedOffer = await call(
      procurementLead.account,
      "post",
      `/api/work-packages/${pricePackageId}/input-price-offers/${offer.id}/decision`,
      {
        approved: true,
        rowVersion: offer.rowVersion,
      },
    );
    expect(approvedOffer.status).toBe("Approved");

    const secondOffer = await call(
      priceMaker.account,
      "post",
      `/api/work-packages/${pricePackageId}/input-price-offers`,
      {
        vendorId: vendor.id,
        supplierReference: `BG-VINA-OPTION-${suffix}`,
        currency: "VND",
        validUntil: `${tomorrow(30)}T23:59:59.000Z`,
        lines: [
          {
            itemCode: "KC-THEP-02",
            description: "Phương án thép dự phòng",
            unit: "kg",
            quantity: 10_000,
            unitPrice: 22_000,
            vatPercent: 8,
          },
        ],
      },
    );
    expect(secondOffer.status).toBe("Draft");

    let submittedOffer = await call(
      priceMaker.account,
      "post",
      `/api/work-packages/${pricePackageId}/input-price-offers`,
      {
        vendorId: vendor.id,
        supplierReference: `BG-VINA-PENDING-${suffix}`,
        currency: "VND",
        validUntil: `${tomorrow(30)}T23:59:59.000Z`,
        lines: [
          {
            itemCode: "KC-THEP-03",
            description: "Phương án thép đang chờ duyệt",
            unit: "kg",
            quantity: 9_000,
            unitPrice: 22_500,
            vatPercent: 8,
          },
        ],
      },
    );
    const submittedPreview = await call(
      priceMaker.account,
      "post",
      `/api/work-packages/${pricePackageId}/input-price-offers/${submittedOffer.id}/approval-email-preview`,
    );
    submittedOffer = await call(
      priceMaker.account,
      "post",
      `/api/work-packages/${pricePackageId}/input-price-offers/${submittedOffer.id}/submit`,
      {
        rowVersion: submittedOffer.rowVersion,
        previewToken: submittedPreview.previewToken,
      },
    );
    expect(submittedOffer.status).toBe("Submitted");

    let rejectedOffer = await call(
      priceMaker.account,
      "post",
      `/api/work-packages/${pricePackageId}/input-price-offers`,
      {
        vendorId: vendor.id,
        supplierReference: `BG-VINA-REJECTED-${suffix}`,
        currency: "VND",
        validUntil: `${tomorrow(30)}T23:59:59.000Z`,
        lines: [
          {
            itemCode: "KC-THEP-04",
            description: "Phương án thép không đạt yêu cầu",
            unit: "kg",
            quantity: 8_000,
            unitPrice: 24_000,
            vatPercent: 8,
          },
        ],
      },
    );
    const rejectedPreview = await call(
      priceMaker.account,
      "post",
      `/api/work-packages/${pricePackageId}/input-price-offers/${rejectedOffer.id}/approval-email-preview`,
    );
    rejectedOffer = await call(
      priceMaker.account,
      "post",
      `/api/work-packages/${pricePackageId}/input-price-offers/${rejectedOffer.id}/submit`,
      {
        rowVersion: rejectedOffer.rowVersion,
        previewToken: rejectedPreview.previewToken,
      },
    );
    rejectedOffer = await call(
      procurementLead.account,
      "post",
      `/api/work-packages/${pricePackageId}/input-price-offers/${rejectedOffer.id}/decision`,
      {
        approved: false,
        reason: "Đơn giá vượt ngân sách đầu vào.",
        rowVersion: rejectedOffer.rowVersion,
      },
    );
    expect(rejectedOffer.status).toBe("Rejected");

    // ---- The approved input price is offered to Kinh doanh on the quote.
    await loginInBrowserAs(page, TEST_USERS.salesManager);
    await page.addInitScript(() => localStorage.setItem("nicon_lang", "vi"));
    await page.setViewportSize({ width: 1440, height: 900 });
    await page.goto(`/admin/quotes/${quoteId}`, { waitUntil: "networkidle" });
    const requests = page.getByTestId("quote-input-requests");
    await expect(requests).toContainText(`BG-VINA-${suffix}`);
    await expect(requests).toContainText(`BG-VINA-OPTION-${suffix}`);
    await expect(requests).toContainText(`BG-VINA-PENDING-${suffix}`);
    await expect(requests).toContainText(`BG-VINA-REJECTED-${suffix}`);
    await expect(requests).toContainText("Đã duyệt: 1");
    await expect(requests).toContainText("Bản nháp: 1");
    await expect(requests).toContainText("Chờ duyệt: 1");
    await expect(requests).toContainText("Từ chối: 1");
    for (const width of [390, 768]) {
      await page.setViewportSize({ width, height: 900 });
      await expect(requests.getByRole("link", { name: /WP-\d{4}-/ })).toBeVisible();
      const requestBounds = await requests.boundingBox();
      expect(requestBounds?.x).toBeGreaterThanOrEqual(0);
      expect((requestBounds?.x ?? 0) + (requestBounds?.width ?? 0)).toBeLessThanOrEqual(width);
    }
    await page.setViewportSize({ width: 1440, height: 900 });
    await page.getByRole("link", { name: "Xem yêu cầu giá đầu vào" }).click();
    await expect(page).toHaveURL(new RegExp(`/admin/work-packages/${pricePackageId}$`));
    // QS has turned the supplier prices into the project's approved tender BOQ.
    const projectBoq = await approveProjectBoq(
      api,
      { Authorization: `Bearer ${await loginAs(TEST_USERS.superAdmin)}` },
      projectId,
      [{ name: "Kết cấu thép mạ kẽm nhúng nóng", unit: "kg", quantity: 12500, unitPrice: 28900 }],
    );
    await page.goto(`/admin/quotes/${quoteId}`, { waitUntil: "networkidle" });
    await page.getByTestId("quote-edit").click();
    await expect(page.getByTestId("quote-output-method")).toBeVisible();
    await page
      .getByRole("combobox")
      .filter({ hasText: /Chưa gắn báo giá đầu vào/ })
      .click();
    await page.getByRole("option", { name: new RegExp(`BG-VINA-${suffix}`) }).click();
    await page.getByTestId("quote-output-method").click();
    await page.getByRole("option", { name: /BOQ|Bảng khối lượng/i }).click();
    // Lines come only from the approved project BOQ; there is no manual row entry.
    const boqSource = page.getByTestId("quote-project-boq");
    await expect(boqSource).toContainText("R1");
    await expect(boqSource).toContainText("361,250,000");
    await expect(page.getByRole("button", { name: /Thêm dòng|Nhập nhiều dòng/i })).toHaveCount(0);
    await boqSource.getByTestId("quote-project-boq-apply").click();
    await expect(page.getByTestId("quote-boq-lines")).toContainText("chép từ BOQ dự án");
    // Sending for approval needs a type; choosing the offer already filled the expected cost.
    await page.getByTestId("quote-type").click();
    await page.getByRole("option", { name: "Thi công", exact: true }).click();
    await shot("s5-05-bao-gia-chon-gia-dau-vao.png");
    await page.getByRole("button", { name: "Lưu thay đổi" }).first().click();
    await expect
      .poll(async () => {
        const saved = await call("salesManager", "get", `/api/quotes/${quoteId}`);
        return [saved.inputPriceOfferId, saved.projectBoqRevisionId, saved.subtotal];
      })
      .toEqual([offer.id, projectBoq.id, 361_250_000]);
    await expect(page.getByText(`BG-VINA-${suffix}`).first()).toBeVisible();
    await expect(page.getByTestId("quote-boq-lines")).toContainText(
      "Kết cấu thép mạ kẽm nhúng nóng",
    );

    // ---- The quote still cannot reach the customer: Finance has not reviewed.
    const quoteBeforeSubmit = await call("salesManager", "get", `/api/quotes/${quoteId}`);
    // Default chain: a Kinh doanh member (the head) checks, then Ban Giám đốc approves.
    const quoteChain = (await call(
      "sale",
      "get",
      `/api/quotes/${quoteId}/approval-chain`,
    )) as unknown as { candidates: { id: number }[] }[];
    const kdHead = await call("salesManager", "get", "/api/users/me");
    const board = await call("bgd", "get", "/api/users/me");
    const approverUserIds = [kdHead.id, board.id] as number[];
    approverUserIds.forEach((id, index) =>
      expect(quoteChain[index].candidates.map((candidate) => candidate.id)).toContain(id),
    );
    const quotePreview = await call(
      "sale",
      "post",
      `/api/quotes/${quoteId}/approval-email-preview`,
      { approverUserIds, rowVersion: quoteBeforeSubmit.rowVersion },
    );
    const submittedQuote = await call("sale", "post", `/api/quotes/${quoteId}/submit`, {
      approverUserIds,
      previewToken: quotePreview.previewToken,
      rowVersion: quoteBeforeSubmit.rowVersion,
    });
    const checkedQuote = await call("salesManager", "post", `/api/quotes/${quoteId}/approve`, {
      rowVersion: submittedQuote.rowVersion,
    });
    await call("bgd", "post", `/api/quotes/${quoteId}/approve`, {
      rowVersion: checkedQuote.rowVersion,
    });
    await page.reload({ waitUntil: "networkidle" });
    // The page explains the block and keeps the send button off.
    await expect(page.getByRole("button", { name: "Gửi khách" })).toBeDisabled();
    await expect(page.getByTestId("quote-send-finance-blocked")).toBeVisible();
    await shot("s5-06-chan-gui-khi-chua-ra-soat.png");
    // The server refuses the send too, and the quote stays unsent.
    const blockedQuote = await call("salesManager", "get", `/api/quotes/${quoteId}`);
    const rejected = await api.post(`/api/quotes/${quoteId}/send`, {
      headers: {
        Authorization: `Bearer ${tokens.get("salesManager")!}`,
        "Idempotency-Key": randomUUID(),
      },
      data: {
        rowVersion: blockedQuote.rowVersion,
        toEmail: `ha.do.${suffix}@vinamech.test`,
        subject: `Báo giá ${suffix}`,
        body: "Kính gửi quý khách, đính kèm báo giá.",
      },
    });
    expect(rejected.status()).toBe(400);
    expect(await rejected.text()).toContain("Tài chính – Kế toán rà soát");
    const blocked = await call("salesManager", "get", `/api/quotes/${quoteId}`);
    expect(blocked.status).toBe("Approved");
    expect(blocked.sentAt).toBeNull();

    // ---- Finance – Accounting reviews the commercial dossier on the quote.
    // Kinh doanh raises the request straight from the quotation screen, which
    // is what hands the project, opportunity and quotation to the work package.
    await page.getByRole("link", { name: "Yêu cầu Tài chính rà soát" }).click();
    const reviewPackageDialog = page.getByRole("dialog");
    await reviewPackageDialog.getByText("Tài chính rà soát thương mại").first().waitFor();
    await reviewPackageDialog
      .locator('input[maxlength="300"]')
      .fill(`Rà soát thương mại Vina ${suffix}`);
    await reviewPackageDialog.getByRole("combobox").last().click();
    await page.getByRole("option", { name: accountant.name }).click();
    await reviewPackageDialog.getByRole("button", { name: "Tạo nhóm công việc" }).click();
    await expect(page).toHaveURL(/\/admin\/work-packages\/\d+$/);
    const reviewPackageId = Number(page.url().split("/").pop());

    // An administrator prepares the fixture dossier; the assigned finance lead
    // remains independent of its author and reviews it below.
    await loginInBrowserAs(page, TEST_USERS.superAdmin);
    await page.goto(`/admin/work-packages/${reviewPackageId}`, { waitUntil: "networkidle" });
    await expect(
      page.getByRole("heading", { name: "Rà soát điều kiện hợp đồng và thanh toán" }),
    ).toBeVisible();
    for (const label of [
      "Đã rà soát điều kiện hợp đồng",
      "Đã rà soát điều kiện thanh toán",
      "Đã rà soát bảo lãnh",
    ]) {
      await page.getByText(label).click();
    }
    await page
      .locator('textarea[maxlength="4000"]')
      .fill("Điều kiện thanh toán theo tiến độ, giữ lại 5% bảo hành 12 tháng.");
    await page.getByRole("button", { name: "Lưu thay đổi" }).click();
    await shot("s5-07-ra-soat-thuong-mai.png");
    await page.getByRole("button", { name: "Gửi duyệt" }).click();
    await page.getByRole("alertdialog").getByRole("button", { name: "Tiếp tục" }).click();
    // The sender picks the finance lead chosen above as the approver.
    await page.getByRole("dialog").getByRole("combobox", { name: "Người duyệt" }).click();
    // Type the name and press Enter: the option list re-renders while the preview loads, so a click can miss it.
    await page.keyboard.type(accountant.name);
    await expect(page.getByRole("option", { name: new RegExp(accountant.name) })).toBeVisible();
    await page.keyboard.press("Enter");
    await page
      .getByRole("dialog")
      .getByRole("button", { name: "Gửi duyệt và thông báo", exact: true })
      .click();
    await expect(page.getByText("Chờ duyệt").first()).toBeVisible();

    // The maker is not offered the decision; it waits for the chosen approver.
    await expect(page.getByRole("button", { name: "Phê duyệt" })).toHaveCount(0);
    await expect(page.getByText(`Chờ ${accountant.name} duyệt`)).toBeVisible();

    await loginInBrowserAs(page, TEST_USERS[accountant.account]);
    await page.goto(`/admin/work-packages/${reviewPackageId}`, { waitUntil: "networkidle" });
    await page.getByRole("button", { name: "Phê duyệt" }).click();
    await expect(page.getByText("Đã duyệt").first()).toBeVisible();
    await shot("s5-08-ra-soat-da-duyet.png");
    // Deliberately no send here: the gate is now open, and clicking it would
    // hand a real quotation email to the configured SMTP account.
  });
});
