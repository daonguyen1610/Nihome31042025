import { expect, test, TEST_USERS } from "../fixtures/auth";

test("settings groups its panels into tabs with no menu inside a tab", async ({
  page,
  loginInBrowserAs,
}) => {
  await page.addInitScript(() => localStorage.setItem("nicon_lang", "en"));
  await loginInBrowserAs(page, TEST_USERS.superAdmin);

  // Old per-panel links land on the tab that holds the section.
  await page.goto("/admin/settings?tab=slideshow");
  await expect(page).toHaveURL(/tab=content&section=slideshow/);
  await expect(page.getByRole("tab", { name: "Map and slideshow", exact: true })).toHaveAttribute(
    "aria-selected",
    "true",
  );
  for (const heading of ["Google Maps embed", "Slideshow & media"]) {
    await expect(page.getByRole("heading", { name: heading, exact: true })).toBeVisible();
  }
  await expect(page.getByRole("navigation", { name: "Settings sections" })).toHaveCount(0);
  expect(await page.getByRole("tab").count()).toBeLessThanOrEqual(6);

  await page.getByRole("tab", { name: "File uploads", exact: true }).click();
  await expect(page).toHaveURL(/\?tab=files$/);
  await expect(
    page.getByRole("heading", { name: "Contract file size limit", exact: true }),
  ).toBeVisible();

  await page.getByRole("tab", { name: "General settings", exact: true }).click();
  await expect(
    page.getByRole("heading", { name: "Time zone and currency", exact: true }),
  ).toBeVisible();
  await expect(
    page.getByRole("heading", { name: "Schedule alert threshold", exact: true }),
  ).toBeVisible();

  await page.getByRole("tab", { name: "Google Drive", exact: true }).click();
  await expect(page).toHaveURL(/\?tab=drive$/);
  await expect(page.getByRole("heading", { name: "Google Drive connection" })).toBeVisible();

  await page.goto("/admin/settings?tab=limits&section=resource-request-lead");
  const notice = page.getByLabel("Days of notice", { exact: true });
  await expect(notice).toHaveAccessibleDescription(/From 7 to 90 days/);
  const noticeSection = page.locator("section").filter({ has: notice });
  await expect(noticeSection.getByText("From 7 to 90 days", { exact: true })).toBeVisible();

  await page.setViewportSize({ width: 390, height: 844 });
  await page.goto("/admin/settings");
  await expect(page.getByRole("heading", { name: "Settings", exact: true })).toBeVisible();
  expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(390);
});
