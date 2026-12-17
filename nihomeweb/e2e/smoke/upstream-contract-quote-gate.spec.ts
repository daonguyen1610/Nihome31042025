import { expect, test, TEST_USERS, actorId } from "../fixtures/auth";
import { hardDeleteBusinessRoot } from "../fixtures/hardDelete";
import { passGate1 } from "../fixtures/opportunityGate";
import { submitAndApproveQuote } from "../fixtures/quoteApproval";
import { approveProjectBoq } from "../fixtures/projectBoq";

test("customer contract form permits an agreed value without a quote", async ({
  loginInBrowserAs,
  page,
}) => {
  await loginInBrowserAs(page, TEST_USERS.sale);
  await page.addInitScript(() => localStorage.setItem("nicon_lang", "vi"));

  for (const width of [390, 768]) {
    await page.setViewportSize({ width, height: 844 });
    await page.goto("/admin/contracts?direction=Upstream", { waitUntil: "networkidle" });
    await page.getByRole("button", { name: "Thêm hợp đồng" }).first().click();

    const dialog = page.getByRole("dialog");
    await expect(dialog.getByText(/Báo giá nguồn/)).toBeVisible();
    await expect(
      dialog.getByText(/Không bắt buộc khi khách hàng đã thống nhất giá trị/),
    ).toBeVisible();
    await expect(dialog.getByRole("link", { name: "Mở Báo giá" })).toHaveAttribute(
      "href",
      "/admin/quotes",
    );
    expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(
      width,
    );
    await page.keyboard.press("Escape");
  }
});

test("Opportunity offers a direct contract and optionally prefills an approved quote", async ({
  api,
  loginAs,
  loginInBrowserAs,
  page,
}) => {
  test.setTimeout(90_000);
  const headers = { Authorization: `Bearer ${await loginAs(TEST_USERS.sale)}` };
  const suffix = Math.random().toString(36).slice(2, 10);
  let customerId = 0;
  let projectId = 0;
  let opportunityId = 0;
  let quoteId = 0;
  let quoteCode = "";

  try {
    const customerResponse = await api.post("/api/customers", {
      headers,
      data: {
        ownerUserId: actorId(headers),
        type: "Individual",
        name: `Customer quote gate ${suffix}`,
        sourceCode: "marketing",
        primaryContact: {
          fullName: "Nguyễn Minh Châu",
          phone: `0912${Math.floor(100000 + Math.random() * 899999)}`,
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
        name: `Văn phòng Minh Châu ${suffix}`,
        customerId,
      },
    });
    expect(projectResponse.status(), await projectResponse.text()).toBe(201);
    projectId = (await projectResponse.json()).id as number;

    const opportunityResponse = await api.post("/api/opportunities", {
      headers,
      data: {
        ownerUserId: actorId(headers),
        name: `Cải tạo văn phòng Minh Châu ${suffix}`,
        customerId,
        operationalProjectId: projectId,
        estimatedValue: 750_000_000,
        winProbability: 45,
      },
    });
    expect(opportunityResponse.status(), await opportunityResponse.text()).toBe(201);
    opportunityId = (await opportunityResponse.json()).id as number;
    passGate1(opportunityId);
    for (const targetStage of ["Qualification", "Proposal", "Negotiation"]) {
      const response = await api.patch(`/api/opportunities/${opportunityId}/stage`, {
        headers,
        data: { targetStage },
      });
      expect(response.status(), await response.text()).toBe(200);
    }

    await loginInBrowserAs(page, TEST_USERS.sale);
    await page.goto(`/admin/opportunities/${opportunityId}`, { waitUntil: "networkidle" });
    await page.getByTestId("opportunity-create-contract").click();
    await expect(page).toHaveURL(new RegExp(`opportunityId=${opportunityId}`));
    await expect(page).not.toHaveURL(/fromQuote=/);
    await page.goto(`/admin/opportunities/${opportunityId}`, { waitUntil: "networkidle" });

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
    let quote = (await quoteResponse.json()) as { id: number; code: string; rowVersion: string };
    quoteId = quote.id;
    quoteCode = quote.code;
    quote = await submitAndApproveQuote(
      api,
      headers,
      [
        { Authorization: `Bearer ${await loginAs(TEST_USERS.salesManager)}` },
        { Authorization: `Bearer ${await loginAs(TEST_USERS.bgd)}` },
      ],
      quoteId,
      quote.rowVersion,
    );

    // Finance sign-off has its own spec; here only the send dialog is under test.
    const quotePattern = new RegExp(`/api/(?:v1/)?quotes/${quoteId}$`);
    await page.route(quotePattern, async (route) => {
      const response = await route.fetch();
      await route.fulfill({
        response,
        json: { ...(await response.json()), financeReviewApproved: true },
      });
    });
    await page.goto(`/admin/quotes/${quoteId}`, { waitUntil: "networkidle" });
    await page.getByRole("button", { name: "Gửi khách" }).click();
    const emailDialog = page.getByRole("dialog");
    await expect(emailDialog.getByLabel("Email khách hàng")).toBeVisible();
    await expect(emailDialog.getByLabel("Tiêu đề email")).toHaveValue(/QT-/);
    await expect(emailDialog.getByLabel("Nội dung email sắp gửi")).toHaveValue(/Tổng giá trị/);
    await emailDialog.getByLabel("Email khách hàng").fill("bad@domain");
    await expect(emailDialog.getByText(/Email khách hàng không hợp lệ/)).toBeVisible();
    await expect(emailDialog.getByRole("button", { name: "Gửi khách" })).toBeDisabled();
    await emailDialog.getByLabel("Email khách hàng").fill("minhchau@example.com");
    await expect(emailDialog.getByRole("button", { name: "Gửi khách" })).toBeEnabled();
    await page.keyboard.press("Escape");
    await page.unroute(quotePattern);
    await page.goto(`/admin/opportunities/${opportunityId}`, { waitUntil: "networkidle" });

    const quoteListPattern = /\/api\/quotes\?/;
    await page.route(quoteListPattern, async (route) => {
      const response = await route.fetch();
      const body = (await response.json()) as { items: Array<{ id: number; validUntil: string }> };
      await route.fulfill({
        response,
        json: {
          ...body,
          items: body.items.map((item) =>
            item.id === quoteId ? { ...item, validUntil: "2000-01-01T00:00:00Z" } : item,
          ),
        },
      });
    });
    await page.reload({ waitUntil: "networkidle" });
    await expect(page.getByTestId("opportunity-create-contract")).toBeVisible();

    await page.unroute(quoteListPattern);
    await page.reload({ waitUntil: "networkidle" });
    await page.getByTestId("opportunity-create-contract").click();
    await expect(page).toHaveURL(new RegExp(`fromQuote=${quoteId}`));
    await expect(page.getByRole("dialog").getByText(quoteCode, { exact: true })).toBeVisible();
  } finally {
    if (quoteId) await hardDeleteBusinessRoot(api, headers, `/api/quotes/${quoteId}`);
    if (opportunityId)
      await hardDeleteBusinessRoot(api, headers, `/api/opportunities/${opportunityId}`);
    if (projectId)
      await hardDeleteBusinessRoot(api, headers, `/api/operational-projects/${projectId}`);
    if (customerId) await hardDeleteBusinessRoot(api, headers, `/api/customers/${customerId}`);
  }
});
