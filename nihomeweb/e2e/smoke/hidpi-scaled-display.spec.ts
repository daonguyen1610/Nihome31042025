import { expect } from "@playwright/test";
import { test, TEST_USERS } from "../fixtures/auth";

// A 4K screen at 300% Windows scale gives Chrome about 1280x590 CSS pixels once its toolbar
// and the taskbar are subtracted, and about 1536x734 at 250%.
const SCALE_300 = { width: 1280, height: 590 };
const SCALE_250 = { width: 1536, height: 734 };

test.describe("4K display with a high scale factor", () => {
  test("login button stays reachable in the header at 300% scale", async ({ page }) => {
    await page.setViewportSize(SCALE_300);
    await page.goto("/");
    await page.getByRole("button", { name: "Menu" }).click();

    const login = page.locator('header a[href="/login"]:visible').first();
    await login.scrollIntoViewIfNeeded();
    const box = await login.boundingBox();
    expect(box, "login link is rendered").not.toBeNull();
    expect(box!.y + box!.height).toBeLessThanOrEqual(SCALE_300.height);

    await login.click();
    await expect(page).toHaveURL(/\/login$/);
  });

  test("login button shows in the header bar at 250% scale", async ({ page }) => {
    await page.setViewportSize(SCALE_250);
    await page.goto("/login");

    const login = page.locator('header a[href="/login"]:visible').first();
    await expect(login).toBeInViewport();
  });

  test("customers list does not scroll sideways at 300% scale", async ({
    page,
    loginInBrowserAs,
  }) => {
    await page.setViewportSize(SCALE_300);
    await loginInBrowserAs(page, TEST_USERS.admin);
    await page.goto("/admin/customers");
    await page.waitForLoadState("networkidle");

    const overflow = await page.evaluate(
      () => document.documentElement.scrollWidth - window.innerWidth,
    );
    expect(overflow).toBe(0);
  });
});
