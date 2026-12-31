import { expect, test, TEST_USERS, actorId } from "../fixtures/auth";
import { hardDeleteBusinessRoot } from "../fixtures/hardDelete";
import { passGate1 } from "../fixtures/opportunityGate";

test("quote creation starts with the customer and directs the selected project's pending Gate 1", async ({
  api,
  loginAs,
  loginInBrowserAs,
  page,
}) => {
  const headers = { Authorization: `Bearer ${await loginAs(TEST_USERS.superAdmin)}` };
  const suffix = Math.random().toString(36).slice(2, 10);
  const marker = `Picker ${suffix}`;
  let customerId = 0;
  let projectId = 0;
  let opportunityId = 0;
  let pendingProjectId = 0;
  let pendingOpportunityId = 0;

  try {
    const customerResponse = await api.post("/api/customers", {
      headers,
      data: {
        ownerUserId: actorId(headers),
        type: "Individual",
        name: `Khách hàng ${marker}`,
        sourceCode: "marketing",
        primaryContact: {
          fullName: "Nguyễn Minh An",
          phone: `0913${Math.floor(100000 + Math.random() * 899999)}`,
          isPrimary: true,
        },
      },
    });
    expect(customerResponse.status(), await customerResponse.text()).toBe(201);
    customerId = (await customerResponse.json()).id as number;
    const projectResponse = await api.post("/api/operational-projects", {
      headers: { ...headers, "Idempotency-Key": crypto.randomUUID() },
      data: {
        projectManagerUserId: actorId(headers),
        name: `Dự án cải tạo văn phòng ${marker}`,
        customerId,
      },
    });
    expect(projectResponse.status(), await projectResponse.text()).toBe(201);
    projectId = (await projectResponse.json()).id as number;
    const opportunityResponse = await api.post("/api/opportunities", {
      headers,
      data: {
        ownerUserId: actorId(headers),
        name: `Cải tạo văn phòng ${marker}`,
        customerId,
        operationalProjectId: projectId,
        estimatedValue: 2_500_000_000,
        winProbability: 45,
      },
    });
    expect(opportunityResponse.status(), await opportunityResponse.text()).toBe(201);
    opportunityId = (await opportunityResponse.json()).id as number;
    passGate1(opportunityId);

    const pendingProject = await api.post("/api/operational-projects", {
      headers: { ...headers, "Idempotency-Key": crypto.randomUUID() },
      data: {
        projectManagerUserId: actorId(headers),
        name: `Dự án chờ duyệt ${marker}`,
        customerId,
      },
    });
    expect(pendingProject.status(), await pendingProject.text()).toBe(201);
    pendingProjectId = (await pendingProject.json()).id as number;
    const pendingOpportunity = await api.post("/api/opportunities", {
      headers,
      data: {
        ownerUserId: actorId(headers),
        name: `Cơ hội chờ duyệt ${marker}`,
        customerId,
        operationalProjectId: pendingProjectId,
      },
    });
    expect(pendingOpportunity.status(), await pendingOpportunity.text()).toBe(201);
    pendingOpportunityId = (await pendingOpportunity.json()).id as number;

    await loginInBrowserAs(page, TEST_USERS.superAdmin);
    await page.addInitScript(() => localStorage.setItem("nicon_lang", "vi"));
    await page.setViewportSize({ width: 390, height: 844 });
    await page.goto("/admin/quotes", { waitUntil: "networkidle" });
    await page.getByRole("button", { name: "Tải báo giá lên", exact: true }).click();
    await page.getByRole("button", { name: "Lập từ suất đầu tư hoặc BOQ", exact: true }).click();

    const opportunity = page.getByTestId("quote-create-opportunity");
    await expect(opportunity).toBeDisabled();
    await page.getByTestId("quote-create-customer").click();
    await page.getByRole("option").filter({ hasText: marker }).click();
    await expect(opportunity).toContainText(`Dự án cải tạo văn phòng ${marker}`);
    expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(
      390,
    );
    await page.getByTestId("quote-create-project").click();
    await page
      .getByRole("option")
      .filter({ hasText: `Dự án chờ duyệt ${marker}` })
      .click();
    await expect(opportunity).not.toContainText(`Dự án cải tạo văn phòng ${marker}`);
    const gate = page.getByRole("link", { name: /chưa qua Cổng 1/ });
    await expect(gate).toHaveAttribute(
      "href",
      `/admin/opportunities/${pendingOpportunityId}?tab=assessment`,
    );
    await gate.click();
    await expect(page).toHaveURL(`/admin/opportunities/${pendingOpportunityId}?tab=assessment`);
  } finally {
    if (pendingOpportunityId)
      await hardDeleteBusinessRoot(api, headers, `/api/opportunities/${pendingOpportunityId}`);
    if (opportunityId)
      await hardDeleteBusinessRoot(api, headers, `/api/opportunities/${opportunityId}`);
    if (pendingProjectId)
      await hardDeleteBusinessRoot(api, headers, `/api/operational-projects/${pendingProjectId}`);
    if (projectId)
      await hardDeleteBusinessRoot(api, headers, `/api/operational-projects/${projectId}`);
    if (customerId) await hardDeleteBusinessRoot(api, headers, `/api/customers/${customerId}`);
  }
});
