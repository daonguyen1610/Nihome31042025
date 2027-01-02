import { expect, test, TEST_USERS, actorId } from "../fixtures/auth";
import { createOwnCustomer } from "../fixtures/designProjects";
import { hardDeleteBusinessRoot } from "../fixtures/hardDelete";
import { addProjectMember, endAddedProjectMembers } from "../fixtures/seededUsers";

test.afterEach(endAddedProjectMembers);

test("creating from the project supplier registry keeps Downstream direction", async ({
  api,
  page,
  loginAs,
  loginInBrowserAs,
}) => {
  const headers = { Authorization: `Bearer ${await loginAs(TEST_USERS.superAdmin)}` };
  const customerId = await createOwnCustomer(
    api,
    headers,
    "NICON – Hợp đồng cung cấp thép Long Thành",
  );
  let projectId: number | undefined;
  try {
    const response = await api.post("/api/operational-projects", {
      headers,
      data: {
        projectManagerUserId: actorId(headers),
        customerId,
        name: "NICON – Lập hợp đồng cung ứng từ dự án",
      },
    });
    expect(response.status(), await response.text()).toBe(201);
    projectId = (await response.json()).id;
    await addProjectMember(api, headers, projectId!, TEST_USERS.procurement, "Observer", "Buyer");
    await page.addInitScript(() => localStorage.setItem("nicon_lang", "en"));
    await loginInBrowserAs(page, TEST_USERS.procurement);
    await page.goto(`/admin/procurement-control/purchasing?projectId=${projectId}&tab=contracts`);
    await page.getByRole("link", { name: "Create supplier contract", exact: true }).click();
    const dialog = page.getByRole("dialog");
    await expect(dialog).toContainText(/Downstream|Purchase/);
    await expect(dialog.locator("#c-project-form")).toContainText(
      "NICON – Lập hợp đồng cung ứng từ dự án",
    );
    await expect(dialog.locator("#c-customer-form")).toHaveValue(
      "NICON – Hợp đồng cung cấp thép Long Thành",
    );
    await expect(dialog.locator("#c-customer-form")).toHaveAttribute("readonly", "");
  } finally {
    if (projectId) {
      await endAddedProjectMembers();
      await hardDeleteBusinessRoot(api, headers, `/api/operational-projects/${projectId}`);
    }
    await hardDeleteBusinessRoot(api, headers, `/api/customers/${customerId}`);
  }
});
