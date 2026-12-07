import { expect, test, TEST_USERS } from "../fixtures/auth";
import { seededUserId } from "../fixtures/seededUsers";

/**
 * KPI against the live stack: the administrator's configuration refuses a bad weight total,
 * the head of Kinh doanh scores a salesperson, HCNS sees which months are ready to lock, and a
 * salesperson only sees their own KPI and can complain about it. Nothing here locks a month,
 * and the complaint is answered at the end, so the Development samples stay usable.
 */

/** The month before the current one, which the Development KPI samples leave open. */
const previousMonth = () => {
  const now = new Date();
  const date = new Date(now.getFullYear(), now.getMonth() - 1, 1);
  return { year: date.getFullYear(), month: date.getMonth() + 1 };
};

test("KPI configuration lists the positions and refuses weights that do not add up to 100%", async ({
  page,
  loginInBrowserAs,
  baseURL,
}) => {
  await loginInBrowserAs(page, TEST_USERS.superAdmin);
  await page.goto(`${baseURL}/admin/kpi/configuration`, { waitUntil: "networkidle" });

  await expect(
    page.getByRole("heading", { name: /Cấu hình KPI|KPI configuration|KPI 配置|KPI設定/i }),
  ).toBeVisible();
  await expect(
    page.getByRole("tab", { name: /Cài đặt chung|General settings|通用设置|共通設定/i }),
  ).toBeVisible();
  // On a phone the tab row scrolls, so the third tab can be reached and the page does not widen.
  await page.setViewportSize({ width: 390, height: 844 });
  const criteriaTab = page.getByRole("tab", {
    name: /Tiêu chí quản lý đánh giá|Manager review criteria|主管评价标准|上長評価の基準/i,
  });
  await criteriaTab.scrollIntoViewIfNeeded();
  const box = await criteriaTab.boundingBox();
  expect(box && box.x >= 0 && box.x + box.width <= 390).toBeTruthy();
  expect(
    await page.evaluate(
      () => document.documentElement.scrollWidth <= document.documentElement.clientWidth,
    ),
  ).toBe(true);
  await page.setViewportSize({ width: 1280, height: 800 });
  await page
    .getByRole("main")
    .getByRole("button", { name: /^(Kinh doanh|Sales|销售|営業)/ })
    .click();
  const revenueWeight = page.getByRole("spinbutton", {
    name: /Doanh thu hợp đồng ký mới: Trọng số \(%\)|New contract revenue: Weight \(%\)/i,
  });
  await expect(revenueWeight).toBeVisible();
  const original = await revenueWeight.inputValue();
  await revenueWeight.fill(String(Number(original) + 10));
  await expect(
    page.getByText(/Tổng trọng số đang áp dụng: 110%|Active weight total: 110%/i),
  ).toBeVisible();

  const refused = page.waitForResponse(
    (response) =>
      response.request().method() === "PUT" &&
      /\/api\/(?:v1\/)?kpi\/positions\/\d+$/.test(response.url()),
  );
  await page.getByRole("button", { name: /Lưu vị trí|Save position|保存岗位|職位を保存/i }).click();
  const response = await refused;
  expect(response.status()).toBe(400);
  expect((await response.json()).code).toBe("KPI_WEIGHT_TOTAL_INVALID");
  await expect(
    page
      .getByText(
        /Tổng trọng số các chỉ số đang áp dụng phải bằng 100%|Active indicator weights must add up to 100%/i,
      )
      .first(),
  ).toBeVisible();
  // The typed value stays so the administrator can correct it.
  await expect(revenueWeight).toHaveValue(String(Number(original) + 10));
});

test("the head of Kinh doanh scores a salesperson and the total combines both parts", async ({
  page,
  api,
  loginAs,
  loginInBrowserAs,
  baseURL,
}) => {
  const { year, month } = previousMonth();
  const adminHeaders = { Authorization: `Bearer ${await loginAs(TEST_USERS.superAdmin)}` };
  const saleId = await seededUserId(api, adminHeaders, TEST_USERS.sale);
  const headHeaders = { Authorization: `Bearer ${await loginAs(TEST_USERS.salesManager)}` };
  const calculated = await api.post("/api/kpi/calculate", {
    headers: { ...headHeaders, "Idempotency-Key": crypto.randomUUID() },
    data: { year, month, userId: saleId },
  });
  if (calculated.status() === 400) {
    const code = (await calculated.json()).code;
    test.skip(code === "KPI_PERIOD_LOCKED", "The previous month is already locked on this stack.");
  }
  expect(calculated.status(), await calculated.text()).toBe(200);

  await loginInBrowserAs(page, TEST_USERS.salesManager);
  await page.goto(`${baseURL}/admin/kpi?year=${year}&month=${month}`, { waitUntil: "networkidle" });
  await page
    .getByRole("combobox", { name: /Chọn người|Select person|选择人员|担当者を選択/i })
    .click();
  await page.getByRole("option", { name: /Nguyễn Minh Anh/ }).click();
  await expect(
    page.getByRole("heading", { name: /Quản lý trực tiếp đánh giá|Line manager review/i }),
  ).toBeVisible();

  const criteria = page.getByRole("spinbutton", { name: /\(\d+%\)$/ });
  await expect(criteria).toHaveCount(5);
  for (let index = 0; index < 5; index += 1) await criteria.nth(index).fill("80");
  await page.getByLabel(/Nhận xét|Comment/i).fill("Chủ động bám khách, cần cập nhật CRM sớm hơn.");
  const saved = page.waitForResponse(
    (response) =>
      response.request().method() === "PUT" &&
      /\/api\/(?:v1\/)?kpi\/periods\/\d+\/\d+\/review$/.test(response.url()),
  );
  await page.getByRole("button", { name: /Lưu đánh giá|Save review|保存评价|評価を保存/i }).click();
  const body = await (await saved).json();
  expect(body.managerScore).toBe(80);
  await expect(
    page.getByText(/Đã lưu đánh giá của quản lý|Manager review saved/i).first(),
  ).toBeVisible();
  await expect(page.getByText(/Quản lý đánh giá \(30%\)|Manager review \(30%\)/i)).toBeVisible();
  if (body.quantitativeScore != null) {
    expect(body.totalScore).toBeCloseTo(body.quantitativeScore * 0.7 + 80 * 0.3, 1);
  }
});

test("HCNS sees which employees are ready to lock and why the others are not", async ({
  page,
  loginInBrowserAs,
  baseURL,
}) => {
  const { year, month } = previousMonth();
  await loginInBrowserAs(page, TEST_USERS.hr);
  // With no month in the link, HCNS opens the month that has just ended.
  await page.goto(`${baseURL}/admin/kpi`, { waitUntil: "networkidle" });

  const period = `${String(month).padStart(2, "0")}/${year}`;
  const panel = page.getByRole("region", {
    name: new RegExp(`(Khóa kỳ KPI tháng|Lock KPI for) ${period}`, "i"),
  });
  await expect(panel).toBeVisible();
  await expect(panel.getByText(/Hạn khóa|Lock by/i)).toBeVisible();
  await expect(panel.getByRole("table")).toBeVisible();
  // Each month still blocked lists why; which reasons depends on what the stack has done this month.
  await expect(
    panel.getByText(/Sẵn sàng \d+, còn vướng [1-9]|Ready \d+, blocked [1-9]/i),
  ).toBeVisible();
  await expect(panel.getByRole("table").getByRole("listitem").first()).toBeVisible();
  await expect(
    panel.getByRole("button", { name: /Khóa \d+ kỳ sẵn sàng|Lock \d+ ready months/i }),
  ).toBeVisible();
});

test("a salesperson sees only their own KPI, without configuration or the lock panel", async ({
  page,
  loginInBrowserAs,
  baseURL,
}) => {
  await loginInBrowserAs(page, TEST_USERS.sale);
  await page.goto(`${baseURL}/admin/kpi`, { waitUntil: "networkidle" });

  await expect(
    page.getByRole("heading", { name: /Đánh giá KPI|KPI performance|KPI 绩效|KPI評価/i }),
  ).toBeVisible();
  await expect(
    page.getByRole("combobox", { name: /Chọn người|Select person|选择人员|担当者を選択/i }),
  ).toBeHidden();
  await expect(page.getByRole("region", { name: /Khóa kỳ KPI tháng|Lock KPI for/i })).toBeHidden();

  await page.goto(`${baseURL}/admin/kpi/configuration`, { waitUntil: "networkidle" });
  await expect(page.getByRole("heading", { name: "403" })).toBeVisible();
});

test("a salesperson's complaint blocks the lock until HCNS answers it", async ({
  page,
  api,
  loginAs,
  loginInBrowserAs,
  baseURL,
}) => {
  const now = new Date();
  const year = now.getFullYear();
  const month = now.getMonth() + 1;
  const saleHeaders = { Authorization: `Bearer ${await loginAs(TEST_USERS.sale)}` };
  const calculated = await api.post("/api/kpi/calculate", {
    headers: { ...saleHeaders, "Idempotency-Key": crypto.randomUUID() },
    data: { year, month },
  });
  expect(calculated.status(), await calculated.text()).toBe(200);

  await loginInBrowserAs(page, TEST_USERS.sale);
  await page.goto(`${baseURL}/admin/kpi?year=${year}&month=${month}`, { waitUntil: "networkidle" });
  await page
    .getByLabel(/Nội dung khiếu nại|^Complaint$/i)
    .fill("Hợp đồng nhà xưởng Tân Phát ký ngày 28 chưa được tính.");
  const filed = page.waitForResponse(
    (response) =>
      response.request().method() === "POST" &&
      /\/api\/(?:v1\/)?kpi\/periods\/\d+\/\d+\/complaints$/.test(response.url()),
  );
  await page.getByRole("button", { name: /Gửi khiếu nại|Send complaint/i }).click();
  const body = await (await filed).json();
  expect(body.lockBlockers).toContain("KPI_LOCK_COMPLAINT_OPEN");
  await expect(
    page.getByText(/Nhân viên còn khiếu nại chưa xử lý|The employee has an open complaint/i),
  ).toBeVisible();

  // The notification link opens the salesperson's month for HCNS.
  const adminHeaders = { Authorization: `Bearer ${await loginAs(TEST_USERS.superAdmin)}` };
  const saleId = await seededUserId(api, adminHeaders, TEST_USERS.sale);
  const hrHeaders = { Authorization: `Bearer ${await loginAs(TEST_USERS.hr)}` };
  await loginInBrowserAs(page, TEST_USERS.hr);
  await page.goto(`${baseURL}/admin/kpi?year=${year}&month=${month}&userId=${saleId}`, {
    waitUntil: "networkidle",
  });
  await expect(
    page.getByText("Hợp đồng nhà xưởng Tân Phát ký ngày 28 chưa được tính.").first(),
  ).toBeVisible();

  // HCNS answers it, so the month can still be locked later on this stack.
  const complaint = body.complaints.find((item: { status: string }) => item.status === "Open");
  const resolved = await api.post(`/api/kpi/complaints/${complaint.id}/resolve`, {
    headers: hrHeaders,
    data: { resolution: "Đã kiểm tra, hợp đồng được tính sau khi tính lại." },
  });
  expect(resolved.status(), await resolved.text()).toBe(200);
  expect((await resolved.json()).lockBlockers).not.toContain("KPI_LOCK_COMPLAINT_OPEN");
});
