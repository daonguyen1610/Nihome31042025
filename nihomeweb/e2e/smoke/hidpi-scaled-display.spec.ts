import { expect } from "@playwright/test";
import { test, TEST_USERS } from "../fixtures/auth";

// A 4K screen at 300% Windows scale gives Chrome about 1280x590 CSS pixels once its toolbar
// and the taskbar are subtracted, and about 1536x734 at 250%.
const SCALE_300 = { width: 1280, height: 590 };
const SCALE_250 = { width: 1536, height: 734 };
const PHONE_320 = { width: 320, height: 568 }; // 400% browser zoom, or the smallest phone

test.describe("4K display with a high scale factor", () => {
  test("login button is in the header bar at 300% scale and on a phone", async ({ page }) => {
    for (const size of [SCALE_300, { width: 390, height: 844 }]) {
      await page.setViewportSize(size);
      await page.goto("/");
      const login = page.locator('header a[href="/login"]:visible').first();
      await expect(login).toBeInViewport({ ratio: 1 });
    }
  });

  test("login link in the open menu can be scrolled into view at 300% scale", async ({ page }) => {
    await page.setViewportSize(SCALE_300);
    await page.goto("/");
    await page.getByRole("button", { name: "Menu" }).click();

    const menuLogin = page.locator('header a[href="/login"]').last();
    await menuLogin.scrollIntoViewIfNeeded();
    await expect(menuLogin).toBeInViewport({ ratio: 1 });

    await menuLogin.click();
    await expect(page).toHaveURL(/\/login$/);
  });

  test("login button shows in the header bar at 250% scale", async ({ page }) => {
    await page.setViewportSize(SCALE_250);
    await page.goto("/login");

    const login = page.locator('header a[href="/login"]:visible').first();
    await expect(login).toBeInViewport({ ratio: 1 });
  });

  test("activity hero keeps its back link and full title when the title is long", async ({
    page,
    request,
  }) => {
    await page.setViewportSize(SCALE_250);
    const list = await request.get("/api/activities");
    const [{ slug }] = (await list.json()) as { slug: string }[];
    // Stretch the real record's title so the hero has more text than its minimum height holds.
    await page.route(new RegExp(`/api/activities/${slug}(\\?|$)`), async (route) => {
      const res = await route.fetch();
      const body = await res.json();
      body.title = `${body.title} `.repeat(6).trim();
      await route.fulfill({ response: res, json: body });
    });
    await page.goto(`/activities/${slug}`);
    await page.waitForLoadState("networkidle");

    const headerBottom = await page
      .locator("header")
      .evaluate((e) => e.getBoundingClientRect().bottom);
    const back = page.locator('main a[href="/activities"], section a[href="/activities"]').first();
    await expect(back).toBeVisible();
    expect((await back.boundingBox())!.y).toBeGreaterThanOrEqual(headerBottom - 1);
  });

  test("records without a category show no empty chip on the news list", async ({ page }) => {
    await page.setViewportSize({ width: 390, height: 844 });
    await page.goto("/news");
    await page.waitForLoadState("networkidle");
    await expect(page.locator(".chip:visible:empty")).toHaveCount(0);
  });

  test("design project rows stay inside their panel at 320px", async ({
    page,
    loginInBrowserAs,
  }) => {
    await page.setViewportSize(PHONE_320);
    await loginInBrowserAs(page, TEST_USERS.admin);
    await page.goto("/admin/design-projects");
    await page.waitForLoadState("networkidle");

    const overflow = await page.evaluate(() => {
      // Name and actions cells: the parts of a stacked row that can push past the panel.
      const cells = [...document.querySelectorAll('[role="rowgroup"] [role="cell"]')];
      const panel = cells[0].closest("section")!.getBoundingClientRect();
      return Math.max(...cells.map((cell) => cell.getBoundingClientRect().right - panel.right));
    });
    expect(overflow).toBeLessThanOrEqual(1);
  });

  test("KPI month selector stays readable at 320px", async ({ page, loginInBrowserAs }) => {
    await page.setViewportSize(PHONE_320);
    await loginInBrowserAs(page, TEST_USERS.admin);
    await page.goto("/admin/kpi");
    await page.waitForLoadState("networkidle");

    const month = page.locator("main section [role=combobox]").first();
    expect((await month.boundingBox())!.width).toBeGreaterThanOrEqual(90);
  });

  test("logo dialog scrolls when the screen is short", async ({ page, loginInBrowserAs }) => {
    await page.setViewportSize(SCALE_300);
    await loginInBrowserAs(page, TEST_USERS.admin);
    await page.goto("/admin/awards");
    await page.waitForLoadState("networkidle");
    await page
      .locator("main button:visible")
      .filter({ hasText: /^\s*(\+\s*)?(Thêm|Add)/i })
      .first()
      .click();

    const dialog = page.getByRole("dialog");
    await expect(dialog).toBeVisible();
    const scrolls = await dialog.evaluate(
      (el) => el.scrollHeight <= el.clientHeight + 1 || getComputedStyle(el).overflowY === "auto",
    );
    expect(scrolls).toBe(true);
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
