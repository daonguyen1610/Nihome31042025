import { randomUUID } from "node:crypto";
import { expect, test, TEST_USERS, actorId } from "../fixtures/auth";
import { execSql } from "../fixtures/db";
import { hardDeleteBusinessRoot } from "../fixtures/hardDelete";
import { passGate1 } from "../fixtures/opportunityGate";
import { approveProjectBoq } from "../fixtures/projectBoq";

const mailSinkUrl = process.env.MAIL_SINK_URL;

test("approved opportunity quote sends the edited preview through SMTP before customer confirmation", async ({
  api,
  loginAs,
  loginInBrowserAs,
  page,
}, testInfo) => {
  test.setTimeout(90_000);
  test.skip(
    !mailSinkUrl,
    "Run with docker-compose-e2e.yaml and MAIL_SINK_URL=http://127.0.0.1:8025",
  );

  const headers = { Authorization: `Bearer ${await loginAs(TEST_USERS.sale)}` };
  const suffix = Math.random().toString(36).slice(2, 10);
  const recipient = `quote-${suffix}@example.test`;
  const marker = `E2E-QUOTE-${suffix}`;
  let customerId = 0;
  let opportunityId = 0;
  let quoteId = 0;
  let projectId = 0;
  let contractId = 0;

  try {
    // Converting the lead creates the customer contact, the Opportunity and the
    // operational project the quotation inherits, so the pre-contract department
    // work packages have a project to work in and the send dialog can prefill
    // the contact address captured from the lead.
    const leadResponse = await api.post("/api/leads", {
      headers,
      data: {
        ownerUserId: actorId(headers),
        name: `Cải tạo văn phòng Minh Châu ${suffix}`,
        phone: `0912${Math.floor(100000 + Math.random() * 899999)}`,
        email: recipient,
        sourceCode: "marketing",
      },
    });
    expect(leadResponse.status(), await leadResponse.text()).toBe(201);
    const leadId = (await leadResponse.json()).id as number;

    const conversionResponse = await api.post(`/api/leads/${leadId}/convert`, {
      headers,
      data: {
        address: "12 Nguyễn Huệ, Quận 1, TP. Hồ Chí Minh",
        representativeName: "Nguyễn Minh Châu",
      },
    });
    expect(conversionResponse.status(), await conversionResponse.text()).toBe(200);
    const conversion = (await conversionResponse.json()) as {
      convertedCustomerId: number;
      convertedOpportunityId: number;
    };
    customerId = conversion.convertedCustomerId;
    opportunityId = conversion.convertedOpportunityId;

    const opportunityResponse = await api.get(`/api/opportunities/${opportunityId}`, { headers });
    expect(opportunityResponse.status(), await opportunityResponse.text()).toBe(200);
    projectId = (await opportunityResponse.json()).operationalProjectId as number;
    expect(projectId, "converting a lead must create the operational project").toBeGreaterThan(0);
    passGate1(opportunityId);
    for (const targetStage of ["Qualification", "Proposal", "Negotiation"]) {
      const response = await api.patch(`/api/opportunities/${opportunityId}/stage`, {
        headers,
        data: { targetStage },
      });
      expect(response.status(), await response.text()).toBe(200);
    }

    const quoteResponse = await api.post("/api/quotes", {
      headers,
      data: {
        opportunityId,
        method: "Boq",
        type: "Construction",
        expectedCost: 0,
        packageDescription: "Cải tạo văn phòng và hệ thống MEP Minh Châu",
        projectBoqRevisionId: (
          await approveProjectBoq(
            api,
            { Authorization: `Bearer ${await loginAs(TEST_USERS.superAdmin)}` },
            projectId,
            [
              {
                name: "Thi công hoàn thiện văn phòng",
                unit: "m2",
                quantity: 500,
                unitPrice: 1_500_000,
              },
            ],
          )
        ).id,
        vatPercent: 8,
      },
    });
    expect(quoteResponse.status(), await quoteResponse.text()).toBe(201);
    let quote = (await quoteResponse.json()) as {
      id: number;
      code: string;
      rowVersion: string;
      status: string;
    };
    quoteId = quote.id;
    // Default chain: step 1 a Kinh doanh member (the department head), step 2 the Board.
    const salesManagerHeaders = {
      Authorization: `Bearer ${await loginAs(TEST_USERS.salesManager)}`,
    };
    const bgdHeaders = { Authorization: `Bearer ${await loginAs(TEST_USERS.bgd)}` };
    const chainResponse = await api.get(`/api/quotes/${quoteId}/approval-chain`, { headers });
    expect(chainResponse.status(), await chainResponse.text()).toBe(200);
    const chain = (await chainResponse.json()) as {
      candidates: { id: number; name: string; email: string }[];
    }[];
    expect(chain).toHaveLength(2);
    const candidateOf = async (step: number, approverHeaders: Record<string, string>) => {
      const me = await api.get("/api/users/me", { headers: approverHeaders });
      const id = ((await me.json()) as { id: number }).id;
      const candidate = chain[step].candidates.find((item) => item.id === id);
      expect(candidate, `step ${step + 1} must offer its approver`).toBeTruthy();
      return candidate!;
    };
    const approver = await candidateOf(0, salesManagerHeaders);
    const secondApprover = await candidateOf(1, bgdHeaders);
    const beforeMailResponse = await api.get(`${mailSinkUrl}/messages`);
    expect(beforeMailResponse.status()).toBe(200);
    const approverMailCountBefore = (
      (await beforeMailResponse.json()) as Array<{ recipient: string }>
    ).filter((message) => message.recipient === approver.email).length;
    await loginInBrowserAs(page, TEST_USERS.sale);
    await page.addInitScript(() => localStorage.setItem("nicon_lang", "vi"));
    await page.goto(`/admin/quotes/${quoteId}`, { waitUntil: "networkidle" });
    await page.getByRole("button", { name: "Gửi duyệt" }).click();
    const approvalDialog = page.getByRole("dialog");
    await expect(approvalDialog.getByTestId("quote-approval-approver")).toBeVisible();
    await expect(approvalDialog.getByRole("button", { name: "Gửi duyệt" })).toBeDisabled();
    await approvalDialog.getByTestId("quote-approval-approver").click();
    await page.getByRole("option", { name: new RegExp(approver.name) }).click();
    await approvalDialog.getByTestId("quote-approval-approver-1").click();
    await page.getByRole("option", { name: new RegExp(secondApprover.name) }).click();
    const previewResponsePromise = page.waitForResponse(
      (response) =>
        response.url().endsWith(`/api/quotes/${quoteId}/approval-email-preview`) &&
        response.request().method() === "POST",
      { timeout: 30_000 },
    );
    await approvalDialog.getByRole("button", { name: "Xem trước email" }).click();
    const previewResponse = await previewResponsePromise;
    expect(previewResponse.ok(), await previewResponse.text()).toBeTruthy();
    const internalPreview = approvalDialog.getByTestId("quote-approval-preview");
    await expect(internalPreview).toContainText(quote.code);
    await expect(internalPreview.frameLocator("iframe").locator("body")).toContainText(quote.code);
    await expect(internalPreview).toContainText(approver.email);
    for (const width of [390, 768, 1280]) {
      await page.setViewportSize({ width, height: 900 });
      await expect(approvalDialog).toBeVisible();
      const bounds = await approvalDialog.boundingBox();
      expect(bounds).toBeTruthy();
      expect(bounds!.x).toBeGreaterThanOrEqual(0);
      expect(bounds!.x + bounds!.width).toBeLessThanOrEqual(width);
      await page.screenshot({ path: testInfo.outputPath(`quote-approval-preview-${width}.png`) });
    }
    await approvalDialog.getByRole("button", { name: "Gửi duyệt" }).click();
    await expect(approvalDialog).not.toBeVisible();
    await expect(page.getByTestId("quote-approval-email-status")).toContainText(approver.name);
    await expect
      .poll(
        async () => {
          const response = await api.get(`${mailSinkUrl}/messages`);
          const messages = (await response.json()) as Array<{ recipient: string; raw: string }>;
          const toApprover = messages.filter((message) => message.recipient === approver.email);
          return toApprover.length - approverMailCountBefore;
        },
        { timeout: 20_000 },
      )
      .toBe(1);
    const delivered = (await (await api.get(`${mailSinkUrl}/messages`)).json()) as Array<{
      recipient: string;
      raw: string;
    }>;
    expect(
      delivered.filter((message) => message.recipient === approver.email).at(-1)?.raw,
    ).toContain(quote.code);
    const submittedResponse = await api.get(`/api/quotes/${quoteId}`, { headers });
    quote = await submittedResponse.json();
    expect(quote.status).toBe("PendingApproval");
    await loginInBrowserAs(page, TEST_USERS.salesManager);
    await page.goto(`/admin/quotes/${quoteId}`, { waitUntil: "networkidle" });
    await expect(page.getByRole("heading", { name: new RegExp(quote.code) })).toBeVisible();
    await expect(page.getByRole("button", { name: "Duyệt", exact: true })).toBeEnabled();
    const firstApproval = await api.post(`/api/quotes/${quoteId}/approve`, {
      headers: salesManagerHeaders,
      data: { rowVersion: quote.rowVersion },
    });
    expect(firstApproval.status(), await firstApproval.text()).toBe(200);
    const approved = await api.post(`/api/quotes/${quoteId}/approve`, {
      headers: bgdHeaders,
      data: { rowVersion: (await firstApproval.json()).rowVersion },
    });
    expect(approved.status(), await approved.text()).toBe(200);

    // Tài chính – Kế toán reviews the commercial terms before the quotation may
    // reach the customer. The server only opens the send gate for an approved
    // review of this exact quotation version, and the reviewer cannot approve
    // their own dossier, so an independent approver clears it.
    const optionsResponse = await api.get("/api/work-packages/options", { headers });
    expect(optionsResponse.status(), await optionsResponse.text()).toBe(200);
    const options = (await optionsResponse.json()) as {
      departments: { id: number; code: string }[];
      users: {
        userId: number;
        name: string;
        roleGroupId: number;
        roleCode: string;
        canLead: boolean;
      }[];
    };
    const financeGroup = options.departments.find((group) => group.code === "FINANCE")!;
    // The head of Tài chính leads the package and decides; a project accountant authors the
    // dossier (approval matrix: the author does not decide).
    const accountant = options.users.find(
      (user) =>
        user.roleGroupId === financeGroup.id && user.canLead && user.roleCode === "DEPT_HEAD",
    )!;
    const financePackageResponse = await api.post("/api/work-packages", {
      headers: { ...headers, "Idempotency-Key": randomUUID() },
      data: {
        kind: "Project",
        purpose: "FinanceCommercialReview",
        name: `Rà soát thương mại báo giá ${quote.code}`,
        operationalProjectId: projectId,
        sourceOpportunityId: opportunityId,
        sourceQuoteId: quoteId,
        departmentRoleGroupId: financeGroup.id,
        leadUserId: accountant.userId,
      },
    });
    expect(financePackageResponse.status(), await financePackageResponse.text()).toBe(201);
    const financePackageId = (await financePackageResponse.json()).id as number;

    const accountantHeaders = {
      Authorization: `Bearer ${await loginAs(TEST_USERS.accountant)}`,
      "Idempotency-Key": randomUUID(),
    };
    let reviewResponse = await api.put(`/api/work-packages/${financePackageId}/finance-review`, {
      headers: accountantHeaders,
      data: {
        contractConditionsReviewed: true,
        paymentTermsReviewed: true,
        guaranteesReviewed: true,
        findings: "Điều kiện thanh toán theo tiến độ, giữ lại 5% bảo hành trong 12 tháng.",
      },
    });
    expect(reviewResponse.status(), await reviewResponse.text()).toBe(200);
    let review = (await reviewResponse.json()) as { rowVersion: string };
    const approvalPreviewResponse = await api.post(
      `/api/work-packages/${financePackageId}/finance-review/approval-email-preview`,
      { headers: accountantHeaders },
    );
    expect(approvalPreviewResponse.ok(), await approvalPreviewResponse.text()).toBeTruthy();
    const approvalPreview = await approvalPreviewResponse.json();
    const financeMailBefore = (
      (await (await api.get(`${mailSinkUrl}/messages`)).json()) as Array<{ recipient: string }>
    ).filter((message) => message.recipient === approvalPreview.toEmail).length;
    reviewResponse = await api.post(
      `/api/work-packages/${financePackageId}/finance-review/submit`,
      {
        headers: { ...accountantHeaders, "Idempotency-Key": randomUUID() },
        data: { rowVersion: review.rowVersion, previewToken: approvalPreview.previewToken },
      },
    );
    expect(reviewResponse.status(), await reviewResponse.text()).toBe(200);
    review = await reviewResponse.json();
    await expect
      .poll(
        async () => {
          const response = await api.get(`${mailSinkUrl}/messages`);
          expect(response.status()).toBe(200);
          const messages = (await response.json()) as Array<{ recipient: string; raw: string }>;
          return (
            messages.filter((message) => message.recipient === approvalPreview.toEmail).length -
            financeMailBefore
          );
        },
        { timeout: 20_000 },
      )
      .toBe(1);
    reviewResponse = await api.post(
      `/api/work-packages/${financePackageId}/finance-review/decision`,
      {
        headers: {
          Authorization: `Bearer ${await loginAs(TEST_USERS.chiefAccountant)}`,
          "Idempotency-Key": randomUUID(),
        },
        data: { approved: true, rowVersion: review.rowVersion },
      },
    );
    expect(reviewResponse.status(), await reviewResponse.text()).toBe(200);
    expect(((await reviewResponse.json()) as { status: string }).status).toBe("Approved");

    await loginInBrowserAs(page, TEST_USERS.sale);
    await page.addInitScript(() => localStorage.setItem("nicon_lang", "vi"));
    await page.goto(`/admin/quotes/${quoteId}`, { waitUntil: "networkidle" });
    await page.getByRole("button", { name: "Gửi khách" }).click();
    const dialog = page.getByRole("dialog");
    await expect(dialog.getByLabel("Email khách hàng")).toHaveValue(recipient);
    await expect(dialog.getByLabel("Tiêu đề email")).toHaveValue(/QT-/);
    await expect(dialog.getByLabel("Nội dung email sắp gửi")).toHaveValue(/Tổng giá trị/);
    await expect(dialog.getByTestId("quote-email-attachment")).toContainText(`${quote.code}.xlsx`);
    await expect(
      dialog.frameLocator('iframe[title="Xem trước email hiển thị"]').locator("body"),
    ).toContainText("NICON");
    await expect(
      dialog.frameLocator('iframe[title="Xem trước email hiển thị"]').locator("body"),
    ).toContainText("810,000,000");
    await dialog.getByLabel("Email khách hàng").fill("invalid@domain");
    await expect(dialog.getByRole("button", { name: "Gửi khách" })).toBeDisabled();
    await dialog.getByLabel("Email khách hàng").fill(recipient);
    await dialog.getByLabel("Tiêu đề email").fill(`NICON quote ${marker}`);
    // The raw HTML is collapsed until the user opens it.
    await expect(dialog.getByLabel("Nội dung email sắp gửi")).toBeHidden();
    await dialog.getByRole("button", { name: "Mở mã HTML để chỉnh sửa" }).click();
    await dialog
      .getByLabel("Nội dung email sắp gửi")
      .fill(
        `<div>Dear customer, please review <strong>${marker}</strong>. Total: 810000000 VND.</div>`,
      );
    await expect(
      dialog.frameLocator('iframe[title="Xem trước email hiển thị"]').locator("body"),
    ).toContainText(marker);
    await dialog.getByRole("button", { name: "Gửi khách" }).click();
    await expect(dialog).not.toBeVisible();

    await expect
      .poll(
        async () => {
          const response = await api.get(`${mailSinkUrl}/messages`);
          expect(response.status()).toBe(200);
          const messages = (await response.json()) as Array<{ recipient: string; raw: string }>;
          return messages.filter((message) => message.recipient === recipient);
        },
        { timeout: 10_000 },
      )
      .toHaveLength(1);
    const mailbox = await api.get(`${mailSinkUrl}/messages`);
    const messages = (await mailbox.json()) as Array<{ recipient: string; raw: string }>;
    const raw = messages.find((message) => message.recipient === recipient)!.raw;
    expect(raw).toContain(`Subject: NICON quote ${marker}`);
    expect(raw).toContain("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet");
    expect(raw).toContain(`${quote.code}.xlsx`);
    expect(raw).toContain(`<strong>${marker}</strong>`);

    const sentResponse = await api.get(`/api/quotes/${quoteId}`, { headers });
    expect(sentResponse.status()).toBe(200);
    quote = await sentResponse.json();
    expect(quote.status).toBe("SentToCustomer");
    await page.getByRole("button", { name: "Khách duyệt" }).click();
    await expect
      .poll(async () => {
        const response = await api.get(`/api/quotes/${quoteId}`, { headers });
        return ((await response.json()) as { status: string }).status;
      })
      .toBe("CustomerApproved");

    await page.goto(`/admin/opportunities/${opportunityId}`, { waitUntil: "networkidle" });
    await page.getByTestId("opportunity-create-contract").click();
    await expect(page).toHaveURL(new RegExp(`fromQuote=${quoteId}`));
    const contractDialog = page.getByRole("dialog");
    await expect(contractDialog.getByText(quote.code, { exact: true })).toBeVisible();
    // The contract dialog prefills the project the quote already belongs to.
    // Contract, Opportunity and quote must share one project, so this step links
    // that project instead of creating a second one for the same customer.
    // The fixture approves Gate 1 directly, so the project still has its temporary code (FR-025).
    await expect(contractDialog.locator("#c-project-form")).toContainText(/(TMP|PJ)-/);
    // The project is named, never shown as a raw database id ("Dự án #15").
    await expect(contractDialog.locator("#c-project-form")).not.toContainText("#");
    await contractDialog.locator("#c-value").fill("810000000");
    const contractResponsePromise = page.waitForResponse(
      (response) =>
        /\/api\/contracts(?:\?.*)?$/.test(response.url()) && response.request().method() === "POST",
    );
    await contractDialog.getByRole("button", { name: "Lưu" }).click();
    const contractResponse = await contractResponsePromise;
    expect(contractResponse.status(), await contractResponse.text()).toBe(201);
    const contract = (await contractResponse.json()) as {
      id: number;
      quoteId: number | null;
      opportunityId: number | null;
      value: number;
    };
    contractId = contract.id;
    expect(contract.quoteId).toBe(quoteId);
    expect(contract.opportunityId).toBe(opportunityId);
    expect(contract.value).toBe(810_000_000);
    // An obsolete approved dossier can have newer package metadata. Both
    // quote and contract navigation must still choose the current version.
    const staleResponse = await api.post("/api/work-packages", {
      headers: { ...headers, "Idempotency-Key": randomUUID() },
      data: {
        kind: "Project",
        purpose: "FinanceCommercialReview",
        name: `Old Finance review ${quote.code}`,
        operationalProjectId: projectId,
        sourceOpportunityId: opportunityId,
        sourceQuoteId: quoteId,
        departmentRoleGroupId: financeGroup.id,
        leadUserId: accountant.userId,
      },
    });
    expect(staleResponse.status(), await staleResponse.text()).toBe(201);
    const staleId = (await staleResponse.json()).id as number;
    const staleReview = await api.put(`/api/work-packages/${staleId}/finance-review`, {
      headers: { ...accountantHeaders, "Idempotency-Key": randomUUID() },
      data: {
        contractConditionsReviewed: true,
        guaranteesReviewed: true,
        paymentTermsReviewed: true,
        findings: "Historical review fixture",
      },
    });
    expect(staleReview.ok(), await staleReview.text()).toBeTruthy();
    execSql(`SET QUOTED_IDENTIFIER ON;
      UPDATE department_finance_reviews SET Status='Approved', ReviewedQuoteVersion=0 WHERE WorkPackageId=${staleId};
      UPDATE department_work_packages SET Status='Completed', UpdatedAt=DATEADD(day,1,SYSUTCDATETIME()) WHERE Id=${staleId};`);
    await page.goto(`/admin/contracts/${contractId}`);
    const financeLink = page.getByTestId("contract-finance-review-link");
    await expect(financeLink).toHaveAttribute("href", `/admin/work-packages/${financePackageId}`);
    await financeLink.click();
    await expect(page).toHaveURL(new RegExp(`/admin/work-packages/${financePackageId}$`));

    // A revised quotation has no review for its current version. The contract must
    // then start the same Finance action the quote page starts, with the quote,
    // project and opportunity already filled in.
    execSql(`SET QUOTED_IDENTIFIER ON;
      UPDATE department_work_packages SET Status='Cancelled'
        WHERE SourceQuoteId=${quoteId} AND Purpose='FinanceCommercialReview';`);
    const usersResponse = await api.get("/api/users?take=200", {
      headers: { Authorization: `Bearer ${await loginAs(TEST_USERS.superAdmin)}` },
    });
    expect(usersResponse.status(), await usersResponse.text()).toBe(200);
    const qualitySurveyor = (
      (await usersResponse.json()) as { items: { id: number; phoneNumber: string }[] }
    ).items.find((user) => user.phoneNumber === TEST_USERS.tenderQs.phoneNumber);
    // The tender QS reads contracts and quotes but does not manage work groups (NICON N-05).
    expect(qualitySurveyor, "the tender QS test account must exist").toBeTruthy();
    // The contract owner is the only caller with crm.contracts.view but without
    // work.packages.manage in this fixture, so the view-only branch is reachable.
    execSql(`SET QUOTED_IDENTIFIER ON;
      UPDATE contracts SET OwnerUserId=${qualitySurveyor!.id} WHERE Id=${contractId};`);
    await loginInBrowserAs(page, TEST_USERS.tenderQs);
    await page.addInitScript(() => localStorage.setItem("nicon_lang", "vi"));
    await page.goto(`/admin/contracts/${contractId}`);
    await expect(page.getByTestId("contract-finance-review-link")).toHaveAttribute(
      "href",
      `/admin/quotes/${quoteId}`,
    );

    // The salesperson who owns the opportunity asks Tài chính to review again. Only the
    // project PM, the opportunity owner or the tender author may assign department work.
    await loginInBrowserAs(page, TEST_USERS.sale);
    await page.addInitScript(() => localStorage.setItem("nicon_lang", "vi"));
    await page.goto(`/admin/contracts/${contractId}`);
    const createLink = page.getByTestId("contract-finance-review-link");
    await expect(createLink).toHaveAttribute(
      "href",
      `/admin/work-packages?create=1&purpose=FinanceCommercialReview&projectId=${projectId}&opportunityId=${opportunityId}&quoteId=${quoteId}&quoteCode=${encodeURIComponent(quote.code)}`,
    );
    await createLink.click();
    await expect(page).toHaveURL(/purpose=FinanceCommercialReview/);
    const createDialog = page.getByRole("dialog");
    await expect(createDialog).toContainText(quote.code);
    await createDialog
      .getByTestId("work-package-name")
      .fill(`Rà soát lại thương mại ${quote.code}`);
    await createDialog.getByTestId("work-package-lead").getByRole("combobox").click();
    await page.getByRole("option", { name: accountant.name }).click();
    const createdPackageResponse = page.waitForResponse(
      (response) =>
        /\/api\/work-packages(?:\?.*)?$/.test(response.url()) &&
        response.request().method() === "POST",
    );
    await createDialog.getByRole("button", { name: "Tạo nhóm công việc" }).click();
    const createdPackage = await createdPackageResponse;
    expect(createdPackage.status(), await createdPackage.text()).toBe(201);
    const createdPackageBody = (await createdPackage.json()) as {
      purpose: string;
      sourceQuoteId: number | null;
    };
    expect(createdPackageBody.purpose).toBe("FinanceCommercialReview");
    expect(createdPackageBody.sourceQuoteId).toBe(quoteId);
  } finally {
    // Hard delete is fixture cleanup, an administrator task, not a sales step.
    const cleanup = { Authorization: `Bearer ${await loginAs(TEST_USERS.superAdmin)}` };
    if (contractId) await hardDeleteBusinessRoot(api, cleanup, `/api/contracts/${contractId}`);
    if (quoteId) {
      // Open department work blocks archiving the quote.
      execSql(`SET QUOTED_IDENTIFIER ON;
        UPDATE department_work_packages SET Status='Cancelled'
          WHERE SourceQuoteId=${quoteId} AND Status IN ('Planned','Active');`);
      await hardDeleteBusinessRoot(api, cleanup, `/api/quotes/${quoteId}`);
    }
    if (opportunityId)
      await hardDeleteBusinessRoot(api, cleanup, `/api/opportunities/${opportunityId}`);
    if (projectId)
      await hardDeleteBusinessRoot(api, cleanup, `/api/operational-projects/${projectId}`);
    if (customerId) await hardDeleteBusinessRoot(api, cleanup, `/api/customers/${customerId}`);
  }
});
