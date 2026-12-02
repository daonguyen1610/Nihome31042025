import { expect, test, TEST_USERS } from "../fixtures/auth";

test("admin sets the due-soon window of My work and a wrong value is refused", async ({
  page,
  loginInBrowserAs,
}) => {
  await page.addInitScript(() => localStorage.setItem("nicon_lang", "vi"));
  await loginInBrowserAs(page, TEST_USERS.superAdmin);
  await page.goto("/admin/settings?tab=general&section=my-work");

  const field = page.getByLabel("Số ngày báo sắp đến hạn");
  await expect(field).toBeVisible();
  const section = page.locator("section").filter({ has: field });
  const save = section.getByRole("button", { name: "Lưu thay đổi", exact: true });

  await field.fill("120");
  await save.click();
  await expect(page.getByRole("alert").filter({ hasText: "từ 1 đến 90" })).toBeVisible();

  await field.fill("7");
  await save.click();
  await expect(page.getByText("Đã lưu số ngày báo sắp đến hạn.").first()).toBeVisible();

  await page.reload();
  await expect(page.getByLabel("Số ngày báo sắp đến hạn")).toHaveValue("7");

  // Put the default back so other specs see the usual 3 days.
  await page.getByLabel("Số ngày báo sắp đến hạn").fill("3");
  await save.click();
  await expect(page.getByText("Đã lưu số ngày báo sắp đến hạn.").first()).toBeVisible();
});
