import { actorId, expect, test, TEST_USERS } from "../fixtures/auth";
import { createOwnCustomer, postDesignProject } from "../fixtures/designProjects";

test("Design overview opens its customer and contract and respects CRM permissions", async ({
  page,
  api,
  loginAs,
  loginInBrowserAs,
}, testInfo) => {
  const headers = { Authorization: `Bearer ${await loginAs(TEST_USERS.superAdmin)}` };
  const leadHeaders = { Authorization: `Bearer ${await loginAs(TEST_USERS.designLead)}` };
  const leadId = actorId(leadHeaders);
  const customerId = await createOwnCustomer(api, headers, "design source");
  const projectResponse = await api.post("/api/operational-projects", {
    headers,
    data: { customerId, name: "E2E design source navigation", projectManagerUserId: leadId },
  });
  expect(projectResponse.ok(), await projectResponse.text()).toBeTruthy();
  const operationalProjectId = (await projectResponse.json()).id as number;
  const contract = await api.post("/api/contracts", {
    headers,
    data: {
      customerId,
      operationalProjectId,
      ownerUserId: actorId(headers),
      direction: "Upstream",
      type: "DesignAndBuild",
      value: 1_000_000,
    },
  });
  expect(contract.ok(), await contract.text()).toBeTruthy();
  const dossier = await postDesignProject(api, {
    headers,
    data: {
      customerId,
      operationalProjectId,
      contractId: (await contract.json()).id,
      designLeadUserId: leadId,
    },
  });
  expect(dossier.ok(), await dossier.text()).toBeTruthy();
  const projectId = (await dossier.json()).id as number;
  const detailResponse = await api.get(`/api/design-projects/${projectId}`, { headers });
  expect(detailResponse.status()).toBe(200);
  const detail = await detailResponse.json();
  await loginInBrowserAs(page, TEST_USERS.superAdmin);
  await page.addInitScript(() => localStorage.setItem("nicon_lang", "en"));
  await page.goto(`/admin/design-projects/${projectId}?tab=overview`);
  const customerLink = page.locator(`a[href="/admin/customers?open=${detail.customerId}"]`);
  const contractLink = page.locator(`a[href="/admin/contracts/${detail.contractId}"]`);
  await expect(customerLink).toContainText(detail.customerName);
  await expect(contractLink).toContainText(detail.contractNumber);
  await page.screenshot({ path: testInfo.outputPath("design-source-navigation.png") });
  await customerLink.click();
  await expect(page.getByRole("dialog")).toContainText(detail.customerName);
  await page.goto(`/admin/design-projects/${projectId}?tab=overview`);
  await contractLink.click();
  await expect(page).toHaveURL(new RegExp(`/admin/contracts/${detail.contractId}$`));
  await expect(
    page.getByRole("heading", { name: detail.contractNumber, exact: true }),
  ).toBeVisible();

  const permissions = await api.get("/api/users/me/permissions", { headers: leadHeaders });
  expect(permissions.status()).toBe(200);
  const granted = (await permissions.json()).permissions as string[];
  expect(granted).not.toContain("crm.customers.view");
  expect(granted).not.toContain("crm.contracts.view");
  await loginInBrowserAs(page, TEST_USERS.designLead);
  await page.goto(`/admin/design-projects/${projectId}?tab=overview`);
  await expect(page.getByRole("heading", { level: 1, name: detail.name })).toBeVisible();
  await expect(page.getByText(detail.projectCode, { exact: true })).toBeVisible();
  await expect(page.locator('a[href^="/admin/customers?open="]')).toHaveCount(0);
  await expect(page.locator('a[href^="/admin/contracts/"]')).toHaveCount(0);
});
