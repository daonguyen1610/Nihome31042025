import { seedMaterialRequestSiteManager, setProcurementLimit } from "../fixtures/resourceApproval";
import { approveContractReview, uploadSignedContractScan } from "../fixtures/contracts";
import { randomUUID } from "node:crypto";
import { test, expect, TEST_USERS, type TestUser, actorId } from "../fixtures/auth";
import { approveVendor } from "../fixtures/vendors";
import { createOwnCustomer } from "../fixtures/designProjects";
import { personOption } from "../fixtures/people";

test.describe.configure({ mode: "serial" });

// The PM decides these requests, so each test sets limit A above them and puts the old value back.
let previousLimit: number | null | undefined;
test.afterEach(async ({ api }) => {
  if (previousLimit !== undefined) await setProcurementLimit(api, previousLimit);
  previousLimit = undefined;
});

// Real stack and seeded business roles. APIs establish only the project, team
// and signed upstream-contract foundation an execution BOQ must attach to;
// every procurement, RFQ, award, warehouse and payment state below comes from UI.
// A payment request is approved only in the weekly run, after the Friday cut-off, so a live run reaches
// "ready for approval" or a rejection but never the approval; PaymentBatchesControllerTests covers the run.
for (const outcome of ["Checked", "Rejected"] as const) {
  test(`business roles carry an approved BOQ through RFQ, warehouse and invoice ${outcome}`, async ({
    page,
    api,
    loginAs,
    loginInBrowserAs,
  }, testInfo) => {
    test.setTimeout(180_000);
    previousLimit = await setProcurementLimit(api, 1_000_000_000);
    const suffix = randomUUID().slice(0, 8);
    const adminToken = await loginAs(TEST_USERS.superAdmin);
    const headers = { Authorization: `Bearer ${adminToken}`, "Idempotency-Key": randomUUID() };
    const customerId = await createOwnCustomer(api, headers, "RFQ pipeline");
    const vendorCode = `E2E-RFQ-${suffix}`;
    const vendorName = `E2E RFQ supplier ${suffix}`;
    const vendorResponse = await api.post("/api/vendors", {
      headers: { ...headers, "Idempotency-Key": randomUUID() },
      data: {
        vendorCode,
        companyName: vendorName,
        vendorType: "Supplier",
        phone: `090${Math.floor(1_000_000 + Math.random() * 8_999_999)}`,
      },
    });
    expect(vendorResponse.status(), await vendorResponse.text()).toBe(201);
    await approveVendor(api, await vendorResponse.json());
    const userNames = new Map<string, string>();
    // Resolve the exact seeded account the browser session later logs in as.
    // Picking the first active holder of the role would break as soon as the
    // seeder carries two accounts of the same role: the API would put one person
    // on the project team while the browser used the other, and every
    // project-scoped read would 404 for a non-member.
    async function userId(user: TestUser) {
      const response = await api.get(
        `/api/users?role=${user.role}&search=${user.phoneNumber}&take=10`,
        { headers },
      );
      expect(response.ok()).toBe(true);
      const match = (await response.json()).items.find(
        (x: { phoneNumber: string }) => x.phoneNumber === user.phoneNumber,
      );
      expect(match, `seeded ${user.role} account ${user.phoneNumber}`).toBeTruthy();
      userNames.set(user.role, match.fullName);
      return match.id as number;
    }
    const pmId = await userId(TEST_USERS.pm);
    const procurementId = await userId(TEST_USERS.procurement);
    await userId(TEST_USERS.procurementManager);
    await userId(TEST_USERS.bgd);
    const siteManagerId = await userId(TEST_USERS.siteCommander);
    await userId(TEST_USERS.accountant);
    const warehouseId = await userId(TEST_USERS.warehouse);
    const created = await api.post("/api/operational-projects", {
      headers,
      data: { name: `RFQ pipeline ${suffix}`, customerId, projectManagerUserId: pmId },
    });
    expect(created.status(), await created.text()).toBe(201);
    const project = await created.json();
    for (const [userId, position] of [
      [procurementId, "Procurement"],
      [warehouseId, "Warehouse"],
    ] as const) {
      const member = await api.post(`/api/operational-projects/${project.id}/team/members`, {
        headers: { ...headers, "Idempotency-Key": randomUUID() },
        data: {
          userId,
          position,
          startedAt: new Date().toISOString(),
          roles: [{ roleCode: "Observer", scope: "Project" }],
        },
      });
      expect(member.status(), await member.text()).toBe(201);
    }
    seedMaterialRequestSiteManager(project.id, siteManagerId, pmId);
    await page.addInitScript(() => localStorage.setItem("nicon_lang", "en"));
    const errors: string[] = [];
    page.on("pageerror", (error) => errors.push(error.message));
    const workspace = `/admin/procurement-control?projectId=${project.id}`;
    let rfqUrl = "";
    let contractNumber = "";

    // An execution BOQ can only hang off an in-force signed upstream contract on
    // the same project, so the foundation includes the signed customer contract.
    const contractResponse = await api.post("/api/contracts", {
      headers,
      data: {
        ownerUserId: actorId(headers),
        customerId,
        operationalProjectId: project.id,
        direction: "Upstream",
        type: "DesignAndBuild",
        startDate: new Date(Date.now() + 86_400_000).toISOString().slice(0, 10),
        endDate: new Date(Date.now() + 181 * 86_400_000).toISOString().slice(0, 10),
        value: 20_000_000,
        scopeOfWork: "Factory electrical package",
      },
    });
    expect(contractResponse.status(), await contractResponse.text()).toBe(201);
    const upstreamContract = (await contractResponse.json()) as {
      id: number;
      contractNumber: string;
      rowVersion: string;
    };
    await uploadSignedContractScan(api, headers, upstreamContract.id);
    const signedResponse = await api.post(`/api/contracts/${upstreamContract.id}/transition`, {
      headers,
      data: {
        newStatus: "Signed",
        rowVersion: await approveContractReview(api, headers, upstreamContract.id),
      },
    });
    expect(signedResponse.status(), await signedResponse.text()).toBe(200);
    expect((await signedResponse.json()).signedDate).toBeTruthy();

    await test.step("Procurement prepares the BOQ and BGD approves its budget", async () => {
      await loginInBrowserAs(page, TEST_USERS.procurement);
      await page.goto(`${workspace}&tab=boq`);
      await page.getByRole("button", { name: "Create BOQ revision", exact: true }).click();
      const dialog = page.getByRole("dialog", { name: /\S/ });
      await dialog.getByRole("combobox").first().click();
      await page.getByRole("option", { name: upstreamContract.contractNumber }).click();
      await dialog.getByLabel("Item code", { exact: true }).fill("PIPE-CABLE");
      await dialog.getByLabel("Description", { exact: true }).fill("Factory power cable");
      await dialog.getByLabel("Unit", { exact: true }).fill("m");
      await dialog.getByLabel("Quantity", { exact: true }).fill("100");
      await dialog.getByLabel("Budget unit price", { exact: true }).fill("200000");
      await dialog.getByRole("button", { name: "Create draft", exact: true }).click();
      await expect(dialog).not.toBeVisible();
      await page.getByRole("button", { name: "Submit", exact: true }).click();
      await expect(page.getByRole("cell", { name: "Submitted", exact: true })).toBeVisible();
      await loginInBrowserAs(page, TEST_USERS.bgd);
      await page.goto(`${workspace}&tab=boq`);
      await page.getByRole("button", { name: "Approve", exact: true }).click();
      await page.getByRole("dialog").getByRole("button", { name: "Approve", exact: true }).click();
      await expect(page.getByRole("cell", { name: /Approved/ })).toBeVisible();
    });

    await test.step("Procurement requests prices and compares vendor revisions", async () => {
      await loginInBrowserAs(page, TEST_USERS.procurement);
      await page.goto(`/admin/procurement-control/rfqs?projectId=${project.id}`);
      await page.getByRole("button", { name: "Create RFQ", exact: true }).click();
      const dialog = page.getByRole("dialog", { name: /\S/ });
      await dialog
        .getByLabel("Package title", { exact: true })
        .fill(`Factory cable package ${suffix}`);
      await dialog
        .getByRole("combobox", { name: "Source BOQ", exact: true })
        .selectOption({ index: 1 });
      await dialog.getByRole("combobox", { name: "Procurement owner", exact: true }).click();
      await personOption(page, userNames.get("PROCUREMENT")!).click();
      await dialog.getByLabel("Quotation deadline", { exact: true }).fill("2035-01-01T09:00");
      await dialog.getByLabel("Quantity PIPE-CABLE", { exact: true }).fill("20");
      await dialog.getByRole("checkbox", { name: vendorName, exact: true }).check();
      await dialog.getByRole("button", { name: "Save draft", exact: true }).click();
      await expect(dialog).not.toBeVisible();
      rfqUrl = page.url();
      await page.getByRole("button", { name: "Issue RFQ", exact: true }).click();
      for (const price of [190000, 180000]) {
        await page.getByRole("button", { name: "Submit quote revision", exact: true }).click();
        await dialog
          .getByRole("combobox", { name: "Vendor", exact: true })
          .selectOption({ index: 1 });
        await dialog.getByRole("textbox", { name: /PIPE-CABLE/ }).fill(String(price));
        await dialog.getByLabel("Delivery lead time (days)", { exact: true }).fill("7");
        await dialog.getByLabel("Quote valid until", { exact: true }).fill("2035-02-01");
        await dialog
          .getByLabel("Payment terms", { exact: true })
          .fill("100% after delivery and invoice validation");
        await dialog.getByRole("button", { name: "Submit quote revision", exact: true }).click();
        await expect(dialog).not.toBeVisible();
      }
      await expect(
        page.getByRole("region", { name: "Bid comparison matrix", exact: true }),
      ).toContainText("3,600,000 ₫");
      await page.getByRole("button", { name: "Start evaluation / stop bids", exact: true }).click();
      await expect(
        page.getByRole("button", { name: "Submit quote revision", exact: true }),
      ).toHaveCount(0);
      await page.getByRole("button", { name: "Evaluate bids", exact: true }).click();
      await dialog.getByLabel("Commercial score (0-100)", { exact: true }).fill("85");
      await dialog
        .getByLabel("Evaluation evidence", { exact: true })
        .fill("Commercial and delivery evidence reviewed.");
      await dialog.getByRole("button", { name: "Save evaluation", exact: true }).click();
      await expect(dialog).not.toBeVisible();
      await page.screenshot({
        path: testInfo.outputPath("01-quote-comparison.png"),
        fullPage: true,
      });
    });

    await test.step("Site demand is approved before the Supply award", async () => {
      const dialog = page.getByRole("dialog", { name: /\S/ });
      await loginInBrowserAs(page, TEST_USERS.procurement);
      await page.goto(`${workspace}&tab=requests`);
      await page.getByRole("button", { name: "Create request", exact: true }).click();
      await dialog.getByRole("combobox", { name: "Responsible site user", exact: true }).click();
      await personOption(page, userNames.get("PM")!).click();
      await dialog.getByRole("combobox", { name: "Procurement owner", exact: true }).click();
      await personOption(page, userNames.get("PROCUREMENT")!).click();
      await dialog.getByLabel("Required at", { exact: true }).fill("2035-01-01T09:00");
      await dialog.getByRole("combobox", { name: "BOQ item", exact: true }).click();
      await page.getByRole("option", { name: /PIPE-CABLE/ }).click();
      await dialog.getByLabel("Quantity", { exact: true }).fill("20");
      await dialog.getByRole("button", { name: "Create draft", exact: true }).click();
      await expect(dialog).not.toBeVisible();
      await page.getByRole("button", { name: "Submit", exact: true }).click();
      await expect(page).toHaveURL(/\/material-requests\/\d+$/);
      const detailUrl = page.url();
      await page.getByRole("button", { name: "Submit", exact: true }).click();
      const approvers = page.getByRole("dialog", { name: "Choose a checker and approver" });
      for (const [label, user] of [
        ["Chỉ huy trưởng kiểm tra", TEST_USERS.siteCommander],
        ["PM duyệt", TEST_USERS.pm],
      ] as const) {
        await approvers.getByRole("combobox", { name: label, exact: true }).click();
        await page.getByRole("option", { name: userNames.get(user.role)!, exact: true }).click();
      }
      await approvers.getByRole("button", { name: "Submit", exact: true }).click();
      await expect(page.getByText("Awaiting site check", { exact: true }).first()).toBeVisible();

      await loginInBrowserAs(page, TEST_USERS.siteCommander);
      await page.goto(detailUrl);
      await page.getByRole("button", { name: "Confirm site check", exact: true }).click();
      await page
        .getByRole("dialog", { name: "Confirm site check" })
        .getByRole("button", { name: "Confirm site check", exact: true })
        .click();
      await expect(page.getByText("Submitted", { exact: true }).first()).toBeVisible();

      await loginInBrowserAs(page, TEST_USERS.pm);
      await page.goto(detailUrl);
      await page.getByRole("button", { name: "Approve", exact: true }).click();
      await dialog.getByRole("button", { name: "Approve", exact: true }).click();
      await expect(page.getByText("Approved", { exact: true }).first()).toBeVisible();
    });

    await test.step("Procurement submits, the assigned approvers decide, and Sales signs the contract", async () => {
      // One supplier quoted, below the minimum of three: Procurement uploads the capability profile first.
      const evidenceName = `capability-profile-${suffix}.pdf`;
      const evidence = await api.post(`/api/operational-projects/${project.id}/documents`, {
        headers: { ...headers, "Idempotency-Key": randomUUID() },
        multipart: {
          file: {
            name: evidenceName,
            mimeType: "application/pdf",
            buffer: Buffer.from(`%PDF-1.4 NICON capability profile ${suffix}`),
          },
          category: "Procurement",
        },
      });
      expect(evidence.status(), await evidence.text()).toBe(201);
      await loginInBrowserAs(page, TEST_USERS.procurement);
      await page.goto(rfqUrl);
      await page.getByRole("button", { name: "Prepare supplier selection", exact: true }).click();
      const dialog = page.getByRole("dialog", { name: /\S/ });
      await expect(dialog.getByRole("combobox").nth(1)).not.toHaveValue("");
      await dialog
        .getByRole("textbox", { name: "Decision / withdrawal reason", exact: true })
        .fill("Revised price meets budget, full scope and delivery confirmed");
      await dialog
        .getByTestId("rfq-few-quotes")
        .getByRole("combobox")
        .selectOption("ExclusiveSupplier");
      await dialog
        .getByLabel("Explanation", { exact: true })
        .fill("Only this supplier holds the certified cable line.");
      await dialog.getByRole("checkbox", { name: evidenceName, exact: true }).check();
      await dialog.getByRole("button", { name: "Choose approvers", exact: true }).click();
      const approvers = page.getByRole("dialog", { name: "Choose a checker and approver" });
      await approvers.getByRole("combobox", { name: "Checker", exact: true }).click();
      await page
        .getByRole("option", {
          name: userNames.get(TEST_USERS.procurementManager.role)!,
          exact: true,
        })
        .click();
      await approvers.getByRole("combobox", { name: "Final approver", exact: true }).click();
      await expect(page.getByRole("option").first()).toBeVisible();
      const pmOption = page.getByRole("option", {
        name: userNames.get(TEST_USERS.pm.role)!,
        exact: true,
      });
      const finalApprover = (await pmOption.count()) > 0 ? TEST_USERS.pm : TEST_USERS.bgd;
      await page
        .getByRole("option", { name: userNames.get(finalApprover.role)!, exact: true })
        .click();
      await approvers.getByRole("button", { name: "Submit", exact: true }).click();
      await expect(dialog).not.toBeVisible();
      const contractLink = page.locator("section").getByRole("link", { name: /^PO-RFQ-/ });
      await expect(contractLink).toHaveCount(0);

      await loginInBrowserAs(page, TEST_USERS.procurementManager);
      await page.goto(rfqUrl);
      await page.getByRole("button", { name: "Confirm the check", exact: true }).click();
      await page
        .getByRole("dialog")
        .getByRole("button", { name: "Confirm the check", exact: true })
        .click();
      await expect(
        page.getByRole("heading", { name: "Supplier selection awaiting approval" }),
      ).toBeVisible();
      await expect(contractLink).toHaveCount(0);

      await loginInBrowserAs(page, finalApprover);
      await page.goto(rfqUrl);
      await page.getByRole("button", { name: "Approve selection", exact: true }).click();
      await page
        .getByRole("dialog")
        .getByRole("button", { name: "Approve selection", exact: true })
        .click();
      await expect(contractLink).toBeVisible();
      contractNumber = (await contractLink.textContent())!;
      const contractUrl = (await contractLink.getAttribute("href"))!;
      await uploadSignedContractScan(api, headers, Number(contractUrl.split("/").pop()));
      await loginInBrowserAs(page, TEST_USERS.salesManager);
      await page.goto(contractUrl);
      await expect(page.getByRole("heading", { name: contractNumber, exact: true })).toBeVisible();
      await expect(page.getByRole("main")).toContainText(/3[.,]600[.,]000/);
      if (outcome === "Checked") {
        await page.getByRole("button", { name: "Edit", exact: true }).click();
        await page.locator("#contract-detail-value").fill("3500000");
        await page.getByRole("button", { name: "Save changes", exact: true }).click();
        await expect(
          page.getByText(
            "Không được thay đổi giá trị, khách hàng, phân loại, đối tác hoặc dự án của hợp đồng đã được chọn qua RFQ.",
            { exact: true },
          ),
        ).toBeVisible();
        // The value field formats amounts with thousand separators (3,500,000).
        await expect(page.locator("#contract-detail-value")).toHaveValue(/^3[.,]500[.,]000$/);
        await page.getByRole("button", { name: "Cancel", exact: true }).click();
        await page.reload();
        await expect(page.getByRole("main")).toContainText(/3[.,]600[.,]000/);
      }
      // A purchase contract is signed only after its limit-A review approves (N-06).
      await approveContractReview(
        api,
        { Authorization: headers.Authorization },
        Number(contractUrl.split("/").pop()),
      );
      await page.reload();
      await page.getByRole("button", { name: "Mark as Signed", exact: true }).click();
      await expect(
        page.getByRole("button", { name: "Move to In progress", exact: true }),
      ).toBeVisible();
      await page.screenshot({
        path: testInfo.outputPath("02-signed-contract.png"),
        fullPage: true,
      });
    });

    await test.step("Warehouse receives and issues the awarded demand", async () => {
      const dialog = page.getByRole("dialog", { name: /\S/ });
      await loginInBrowserAs(page, TEST_USERS.warehouse);
      await page.goto(`${workspace}&tab=warehouse`);
      await page.getByRole("button", { name: "Create receipt", exact: true }).click();
      // Existing receipt fields lack accessible label associations. Scope by the
      // displayed form and native role; this test does not bypass the form/API.
      await dialog.getByRole("combobox").nth(0).click();
      await page.getByRole("option", { name: /PIPE-CABLE/ }).click();
      await dialog.getByRole("textbox", { name: /quantity/i }).fill("20");
      await dialog.getByRole("button", { name: "Create draft", exact: true }).click();
      await expect(dialog).not.toBeVisible();
      await page.locator('a[href*="/warehouse/receipt/"]:visible').click();
      await page.getByRole("button", { name: "Post", exact: true }).click();
      await expect(
        page.getByRole("button", { name: "Reverse transaction", exact: true }),
      ).toBeVisible();
      await page.getByRole("link", { name: "Back", exact: true }).click();
      await expect(page.getByRole("cell", { name: "Posted", exact: true })).toBeVisible();
      await page.getByRole("button", { name: "Create issue", exact: true }).click();
      await dialog.getByRole("combobox", { name: "Responsible site user", exact: true }).click();
      await personOption(page, userNames.get("PM")!).click();
      await dialog.getByLabel("Work item code", { exact: true }).fill("FACTORY-ELECTRICAL");
      await dialog.getByRole("combobox", { name: "BOQ item", exact: true }).click();
      await page.getByRole("option", { name: /PIPE-CABLE/ }).click();
      await dialog.getByLabel("Quantity", { exact: true }).fill("20");
      await dialog.getByRole("button", { name: "Create draft", exact: true }).click();
      await expect(dialog).not.toBeVisible();
      await page.locator('a[href*="/warehouse/issue/"]:visible').click();
      await page.getByRole("button", { name: "Post", exact: true }).click();
      await expect(
        page.getByRole("button", { name: "Reverse transaction", exact: true }),
      ).toBeVisible();
      await page.getByRole("link", { name: "Back", exact: true }).click();
      await expect(page.getByRole("cell", { name: "Posted", exact: true })).toHaveCount(2);
      await page.screenshot({
        path: testInfo.outputPath("03-received-and-issued.png"),
        fullPage: true,
      });
    });

    await test.step("Accountant receives the signed vendor contract and prepares the invoice", async () => {
      await loginInBrowserAs(page, TEST_USERS.accountant);
      await page.goto("/admin/finance-control");
      await page.getByRole("button", { name: "Create request", exact: true }).click();
      const dialog = page.getByRole("dialog", { name: /\S/ });
      await dialog.getByRole("combobox", { name: "Downstream contract", exact: true }).click();
      // This is a business handoff assertion. Do not replace it with a direct API
      // payment or elevated-role session if the ordinary accountant cannot select it.
      await expect(page.getByRole("option", { name: new RegExp(contractNumber) })).toBeVisible();
      await page.getByRole("option", { name: new RegExp(contractNumber) }).click();
      await dialog
        .getByLabel("Supplier invoice number", { exact: true })
        .fill(`INV-PIPE-${suffix}`);
      await dialog.getByLabel("Amount", { exact: true }).fill("3600000");
      await dialog.getByRole("combobox", { name: "Assigned accountant", exact: true }).click();
      await personOption(page, userNames.get("ACCOUNTANT")!).click();
      await dialog.locator('input[maxlength="260"]').fill("supplier-invoice.pdf");
      await dialog
        .getByPlaceholder("/documents/invoice.pdf")
        .fill("/documents/supplier-invoice.pdf");
      await dialog.getByRole("button", { name: "Create draft", exact: true }).click();
      await expect(dialog).not.toBeVisible();
    });
    const invoice = () => page.locator("article").filter({ hasText: `INV-PIPE-${suffix}` });
    await test.step("Accountant validates and BGD sees the request waiting for the weekly run", async () => {
      await invoice().getByRole("button", { name: "Submit", exact: true }).click();
      await invoice().getByRole("button", { name: "Validate", exact: true }).click();
      await expect(invoice()).toContainText("Ready for approval");
      await loginInBrowserAs(page, TEST_USERS.bgd);
      await page.goto("/admin/finance-control");
      if (outcome === "Rejected") {
        await invoice().getByRole("button", { name: "Reject", exact: true }).click();
        const decision = page.getByRole("dialog");
        await decision.getByRole("button", { name: "Reject", exact: true }).click();
        await expect(decision.getByRole("alert")).toBeVisible();
        await expect(invoice()).toContainText("Ready for approval");
        await decision
          .getByLabel("Reason / note", { exact: true })
          .fill("Invoice scope requires supplier correction");
        await decision.getByRole("button", { name: "Reject", exact: true }).click();
        await expect(decision).not.toBeVisible();
        await expect(invoice()).toContainText("Rejected");
      } else {
        await expect(invoice().getByRole("button", { name: "Approve", exact: true })).toHaveCount(
          0,
        );
      }
      await loginInBrowserAs(page, TEST_USERS.accountant);
      await page.goto("/admin/finance-control");
      const shown = outcome === "Checked" ? "Ready for approval" : outcome;
      await expect(invoice()).toContainText(shown);
      await expect(invoice().getByRole("button", { name: "Mark paid", exact: true })).toHaveCount(
        0,
      );
      await expect(invoice().getByRole("button", { name: "Submit", exact: true })).toHaveCount(0);
      await page.reload();
      await expect(invoice()).toContainText(shown);
      await expect(invoice()).toContainText(contractNumber);
      await expect(invoice()).toContainText("3,600,000 ₫");
      await page.screenshot({
        path: testInfo.outputPath(`04-invoice-${outcome}.png`),
        fullPage: true,
      });
    });
    expect(errors).toEqual([]);
  });
}
