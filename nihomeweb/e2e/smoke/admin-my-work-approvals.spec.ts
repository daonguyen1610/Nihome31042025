import { expect, test, TEST_USERS } from "../fixtures/auth";

// The server rules for who sees which record are covered by the integration tests;
// this spec checks how the tab shows what the server returns.
test("waiting records are grouped by source with a count and open the record", async ({
  page,
  loginInBrowserAs,
}) => {
  await page.addInitScript(() => localStorage.setItem("nicon_lang", "vi"));
  await page.route("**/api/my-work/approvals", async (route) => {
    await route.fulfill({
      json: {
        items: [
          {
            source: "Quote",
            id: 41,
            code: "QT-2026-0041",
            title: "Nhà xưởng Hưng Phát",
            projectCode: "PJ-0007",
            submittedAt: "2026-12-01T03:00:00Z",
            submittedByName: "Nguyễn Văn An",
            stepName: "Trưởng phòng Cung ứng duyệt",
            isConfirmation: false,
            linkUrl: "/admin/quotes/41",
          },
          {
            source: "TaskConfirmation",
            id: 9,
            code: "WP-0003 · 1.1",
            title: "Soát bản vẽ mặt bằng tầng 2",
            projectCode: "PJ-0007",
            submittedAt: "2026-12-01T04:00:00Z",
            submittedByName: "Trần Thị Lan",
            isConfirmation: true,
            linkUrl: "/admin/work-packages/3?taskId=9",
          },
        ],
      },
    });
  });
  await loginInBrowserAs(page, TEST_USERS.pm);
  await page.goto("/admin/my-work");

  const tab = page.getByRole("tab", { name: /Chờ tôi duyệt \(2\)/ });
  await expect(tab).toBeVisible();
  await tab.click();

  await expect(page.getByRole("heading", { name: /Báo giá \(1\)/ })).toBeVisible();
  await expect(page.getByRole("heading", { name: /Chờ tôi xác nhận \(1\)/ })).toBeVisible();
  const quote = page.getByRole("link", { name: /QT-2026-0041/ });
  await expect(quote).toContainText("Bước: Trưởng phòng Cung ứng duyệt");
  await expect(quote).toContainText("Gửi bởi Nguyễn Văn An");
  await expect(quote).toHaveAttribute("href", "/admin/quotes/41");
});

test("an empty list says nothing is waiting", async ({ page, loginInBrowserAs }) => {
  await page.addInitScript(() => localStorage.setItem("nicon_lang", "vi"));
  await page.route("**/api/my-work/approvals", (route) => route.fulfill({ json: { items: [] } }));
  await loginInBrowserAs(page, TEST_USERS.pm);
  await page.goto("/admin/my-work");

  await page.getByRole("tab", { name: /Chờ tôi duyệt/ }).click();

  await expect(page.getByText("Hiện không có hồ sơ nào chờ bạn duyệt.")).toBeVisible();
});

test("a failed load shows the error and retries", async ({ page, loginInBrowserAs }) => {
  await page.addInitScript(() => localStorage.setItem("nicon_lang", "vi"));
  // The server fails until the person presses Thử lại, however often the page loads the list.
  let retried = false;
  await page.route("**/api/my-work/approvals", async (route) => {
    if (!retried) await route.fulfill({ status: 500, json: { message: "Lỗi máy chủ" } });
    else await route.fulfill({ json: { items: [] } });
  });
  await loginInBrowserAs(page, TEST_USERS.pm);
  await page.goto("/admin/my-work");

  await page.getByRole("tab", { name: /Chờ tôi duyệt/ }).click();
  await expect(page.getByRole("alert")).toBeVisible();
  retried = true;
  await page.getByRole("button", { name: "Thử lại" }).click();

  await expect(page.getByText("Hiện không có hồ sơ nào chờ bạn duyệt.")).toBeVisible();
});

// No mock here: the tab reads the live endpoint and the seeded translations.
test("the tab loads from the live server", async ({ page, loginInBrowserAs }) => {
  await page.addInitScript(() => localStorage.setItem("nicon_lang", "vi"));
  await loginInBrowserAs(page, TEST_USERS.pm);
  const loaded = page.waitForResponse(
    (response) => response.url().endsWith("/api/my-work/approvals") && response.status() === 200,
  );
  await page.goto("/admin/my-work");
  await loaded;

  await page.getByRole("tab", { name: /Chờ tôi duyệt \(\d+\)/ }).click();

  await expect(
    page.getByText("Chỉ hiện hồ sơ mà bạn được quyền duyệt ngay lúc này."),
  ).toBeVisible();
  await expect(page.getByRole("alert")).toHaveCount(0);
});
