import { test, expect, TEST_USERS } from "../fixtures/auth";

/**
 * Design first, contract later: the create dialog asks for the operational
 * project directly instead of failing silently when no contract is chosen.
 */
test("design project dialog requires an operational project when no contract is linked", async ({
  loginInBrowserAs,
  page,
}) => {
  await loginInBrowserAs(page, TEST_USERS.admin);
  await page.addInitScript(() => localStorage.setItem("nicon_lang", "vi"));
  await page.setViewportSize({ width: 390, height: 844 });
  await page.goto("/admin/design-projects");
  await page
    .getByRole("button", { name: /Tạo hồ sơ thiết kế|New design dossier/i })
    .first()
    .click();

  const dialog = page.getByRole("dialog", { name: "Tạo hồ sơ thiết kế" });
  const projectField = page.getByTestId("design-project-operational-project");
  await expect(projectField).toBeVisible();
  await expect(projectField).toContainText(/Dự án|Operational project/);
  await expect(dialog.getByText("Chủ nhiệm thiết kế", { exact: true })).toBeVisible();
  await dialog.getByRole("combobox", { name: "Khách hàng" }).click();
  await page.getByRole("option").first().click();

  let posted = false;
  page.on("request", (request) => {
    if (request.method() === "POST" && new URL(request.url()).pathname === "/api/design-projects")
      posted = true;
  });
  await dialog.getByRole("button", { name: "Tạo hồ sơ thiết kế" }).click();
  await expect(page.getByTestId("design-project-form-error")).toHaveText(
    "Vui lòng chọn Dự án, hoặc chọn Hợp đồng đã gắn Dự án.",
  );
  expect(posted).toBe(false);

  // The taller form still fits a phone: the dialog scrolls instead of
  // pushing its header off screen.
  const box = await dialog.boundingBox();
  expect(box!.y).toBeGreaterThanOrEqual(0);
  expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(390);
});

test("Design Lead cannot create the project root from the Design list", async ({
  loginInBrowserAs,
  page,
}) => {
  await loginInBrowserAs(page, TEST_USERS.designLead);
  await page.addInitScript(() => localStorage.setItem("nicon_lang", "vi"));
  await page.goto("/admin/design-projects", { waitUntil: "networkidle" });

  await expect(page.getByRole("heading", { name: /Hồ Sơ Thiết Kế|Design dossier/i })).toBeVisible();
  await expect(
    page.getByRole("button", { name: /Tạo hồ sơ thiết kế|New design dossier/i }),
  ).toHaveCount(0);
});

test("Project Manager can view shared projects but cannot create the Sales root", async ({
  loginInBrowserAs,
  page,
}) => {
  await loginInBrowserAs(page, TEST_USERS.pm);
  await page.goto("/admin/operational-projects", { waitUntil: "networkidle" });

  await expect(
    page.getByRole("heading", { name: /dự án|Operational project management/i }),
  ).toBeVisible();
  await expect(
    page.getByRole("button", { name: /Tạo dự án|New operational project/i }),
  ).toHaveCount(0);
  await page.goto("/admin/operational-projects?create=1", { waitUntil: "networkidle" });
  await expect(page.getByRole("dialog")).toHaveCount(0);
});

test("a direct create form asks for a project name through the project selector", async ({
  page,
  loginInBrowserAs,
}) => {
  await page.addInitScript(() => localStorage.setItem("nicon_lang", "en"));
  await loginInBrowserAs(page, TEST_USERS.admin);
  await page.goto("/admin/design-projects");
  await page
    .getByRole("button", { name: /New design dossier|Create design dossier|Tạo hồ sơ thiết kế/i })
    .first()
    .click();
  const dialog = page.getByRole("dialog");
  await expect(dialog.getByRole("combobox", { name: /^Project name/i })).toBeVisible();
  await expect(dialog.locator("#design-project-name")).toHaveCount(0);
});
