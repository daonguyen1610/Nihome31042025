import { test, expect, TEST_USERS } from "../fixtures/auth";

/**
 * SPA smoke for NIH-225 — workflow config admin page. Full API and RBAC
 * behaviour is covered by nihomebackend.integration.tests/WorkflowsControllerTests;
 * this spec only verifies the deployed SPA renders the page for SUPER_ADMIN
 * without JS errors and that the search + create button surface correctly.
 */
test("SPA renders /admin/workflows without console errors for SUPER_ADMIN", async ({
  page,
  loginInBrowserAs,
  baseURL,
}) => {
  const jsErrors: string[] = [];
  page.on("pageerror", (err) => jsErrors.push(err.message));

  await loginInBrowserAs(page, TEST_USERS.superAdmin);
  await page.goto(`${baseURL}/admin/workflows`, { waitUntil: "networkidle" });

  await expect(
    page.getByRole("heading", {
      name: /Cấu hình luồng duyệt|Approval workflows|审批流程配置|承認フロー設定/i,
    }),
  ).toBeVisible();

  await expect(page.locator("#wf-search")).toBeVisible();

  expect(jsErrors, `Unexpected JS errors: ${jsErrors.join("\n")}`).toHaveLength(0);
});

// Non-technical administrators pick the business action by name; technical codes only
// appear for an action outside the list, and an unnamed step is named after its approver.
test("an approval workflow is set up by business action and approver, without codes", async ({
  page,
  api,
  loginAs,
  loginInBrowserAs,
}) => {
  const headers = { Authorization: `Bearer ${await loginAs(TEST_USERS.admin)}` };
  const action = `kiem-tra-${Date.now()}`;
  await loginInBrowserAs(page, TEST_USERS.admin);
  await page.addInitScript(() => localStorage.setItem("nicon_lang", "vi"));
  await page.goto("/admin/workflows", { waitUntil: "networkidle" });

  try {
    await page.getByRole("button", { name: "Thêm luồng duyệt" }).first().click();
    const dialog = page.getByRole("dialog");
    await expect(dialog.locator("#wf-module")).toHaveCount(0);

    // Saving without a business action says what to choose.
    await dialog.getByRole("button", { name: "Lưu luồng duyệt" }).click();
    await expect(dialog.getByRole("alert")).toContainText("Chọn nghiệp vụ cần duyệt");

    // One workflow per business action: the quote approval already has one.
    await dialog.getByTestId("wf-business").click();
    await expect(
      page.getByRole("option", { name: /Báo giá – duyệt nội bộ.*đã có luồng/ }),
    ).toHaveAttribute("data-disabled", "");
    await page.getByRole("option", { name: "Nghiệp vụ khác (nhập mã kỹ thuật)" }).click();
    await dialog.locator("#wf-module").fill("e2e.workflow");
    await dialog.locator("#wf-action").fill(action);
    await dialog.locator("#wf-name").fill("Kiểm tra luồng duyệt");

    // A step needs a name and the roles that may approve it.
    const step = dialog.getByTestId("wf-step-0");
    await step.getByLabel("Tên bước").fill("Ban Giám đốc duyệt");
    await step.getByRole("tab", { name: "Vai trò" }).click();
    await step.getByRole("checkbox", { name: "Ban Giám đốc" }).click();
    await expect(step.getByRole("button", { name: "Bỏ Ban Giám đốc" })).toBeVisible();
    const saved = page.waitForResponse(
      (response) =>
        response.request().method() === "POST" && response.url().endsWith("/api/workflows"),
    );
    await dialog.getByRole("button", { name: "Lưu luồng duyệt" }).click();
    expect((await saved).status()).toBe(201);

    const created = (
      (await (await api.get("/api/workflows?includeInactive=true", { headers })).json()) as {
        action: string;
        module: string;
        steps: { name: string; approverRoles: string[] }[];
      }[]
    ).find((item) => item.action === action)!;
    expect(created.module).toBe("e2e.workflow");
    expect(created.steps).toEqual([
      expect.objectContaining({
        name: "Ban Giám đốc duyệt",
        approverRoles: ["BGD"],
      }),
    ]);

    // The quote workflow states how the app applies it.
    await page
      .getByRole("row", { name: /Duyệt báo giá/ })
      .getByRole("button", { name: "Sửa" })
      .click();
    const quoteDialog = page.getByRole("dialog");
    await expect(quoteDialog).toContainText(
      "người gửi chọn một người trong các vai trò của từng bước",
    );

    // The default chain is two steps: the Kinh doanh head, then the Board. Not saved here.
    await expect(quoteDialog.getByTestId("wf-step-0")).toContainText("Trưởng bộ phận");
    await expect(quoteDialog.getByTestId("wf-step-1")).toContainText("Ban Giám đốc");
    await quoteDialog.getByRole("button", { name: "Huỷ" }).click();
  } finally {
    const all = (await (
      await api.get("/api/workflows?includeInactive=true", { headers })
    ).json()) as {
      id: number;
      action: string;
    }[];
    for (const item of all.filter((entry) => entry.action === action))
      await api.delete(`/api/workflows/${item.id}`, { headers });
  }
});

// Forms collect source-language content only: an unnamed step is saved in Vietnamese even
// when the administrator works in English.
test("an unnamed step is saved under its approver in Vietnamese, whatever the UI language", async ({
  page,
  api,
  loginAs,
  loginInBrowserAs,
}) => {
  const headers = { Authorization: `Bearer ${await loginAs(TEST_USERS.admin)}` };
  const action = `source-${Date.now()}`;
  await loginInBrowserAs(page, TEST_USERS.admin);
  await page.addInitScript(() => localStorage.setItem("nicon_lang", "en"));
  await page.goto("/admin/workflows", { waitUntil: "networkidle" });

  try {
    await page.getByRole("button", { name: "New workflow" }).first().click();
    const dialog = page.getByRole("dialog");
    await dialog.getByTestId("wf-business").click();
    await page.getByRole("option", { name: "Other action (enter technical codes)" }).click();
    await dialog.locator("#wf-module").fill("e2e.workflow");
    await dialog.locator("#wf-action").fill(action);
    await dialog.locator("#wf-name").fill("Source language check");
    await dialog.getByTestId("wf-step-0").getByRole("combobox").click();
    await page.getByRole("option", { name: /^Purchase contract: procurement check/ }).click();
    const saved = page.waitForResponse(
      (response) =>
        response.request().method() === "POST" && response.url().endsWith("/api/workflows"),
    );
    await dialog.getByRole("button", { name: "Save workflow" }).click();
    expect((await saved).status()).toBe(201);

    const created = (
      (await (await api.get("/api/workflows?includeInactive=true", { headers })).json()) as {
        action: string;
        steps: { name: string }[];
      }[]
    ).find((item) => item.action === action)!;
    expect(created.steps.map((step) => step.name)).toEqual([
      "Duyệt hợp đồng mua: kiểm tra Cung ứng",
    ]);
  } finally {
    const all = (await (
      await api.get("/api/workflows?includeInactive=true", { headers })
    ).json()) as { id: number; action: string }[];
    for (const item of all.filter((entry) => entry.action === action))
      await api.delete(`/api/workflows/${item.id}`, { headers });
  }
});

// N-06: an approval chain has at most 3 steps (Lập → Kiểm tra → Phê duyệt), except the tender
// stage flow, which has one step per tender stage.
test("a chain stops at 3 steps and says why, except the tender stage flow", async ({
  page,
  api,
  loginAs,
  loginInBrowserAs,
}) => {
  const headers = { Authorization: `Bearer ${await loginAs(TEST_USERS.admin)}` };
  const action = `toi-da-${Date.now()}`;
  const step = (order: number, role: string) => ({
    order,
    name: `Bước ${order}`,
    approverRoles: [role],
    approverRoleGroups: [],
    slaHours: 24,
  });
  const created = await api.post("/api/workflows", {
    headers,
    data: {
      module: "e2e.workflow",
      action,
      name: `Chuỗi ba bước ${action}`,
      isActive: true,
      sortOrder: 99,
      steps: [step(1, "LEGAL_OFFICER"), step(2, "DEPT_HEAD:CRM"), step(3, "BGD")],
    },
  });
  expect(created.status()).toBe(201);
  await loginInBrowserAs(page, TEST_USERS.admin);
  await page.addInitScript(() => localStorage.setItem("nicon_lang", "vi"));
  await page.goto("/admin/workflows", { waitUntil: "networkidle" });

  try {
    await page
      .getByRole("row", { name: new RegExp(`Chuỗi ba bước ${action}`) })
      .getByRole("button", { name: "Sửa" })
      .click();
    const dialog = page.getByRole("dialog");
    await expect(dialog.getByTestId("wf-step-2")).toBeVisible();
    const addStep = dialog.getByRole("button", { name: "Thêm bước" });
    await expect(addStep).toBeDisabled();
    await expect(dialog.getByText("Đã đủ 3 bước")).toBeVisible();
    await dialog.getByRole("button", { name: "Huỷ" }).click();

    await page
      .getByRole("row", { name: /Duyệt chuyển bước gói thầu/ })
      .getByRole("button", { name: "Sửa" })
      .click();
    await expect(dialog.getByTestId("wf-step-3")).toBeVisible();
    await expect(dialog.getByRole("button", { name: "Thêm bước" })).toBeEnabled();
    await expect(dialog.getByText("Đã đủ 3 bước")).toHaveCount(0);
  } finally {
    const all = (await (
      await api.get("/api/workflows?includeInactive=true", { headers })
    ).json()) as { id: number; action: string }[];
    for (const item of all.filter((entry) => entry.action === action))
      await api.delete(`/api/workflows/${item.id}`, { headers });
  }
});

test("Ký hợp đồng step 1 lists the Pháp chế and Kế toán roles; no step has a co-approver button", async ({
  page,
  loginInBrowserAs,
}) => {
  await loginInBrowserAs(page, TEST_USERS.admin);
  await page.addInitScript(() => localStorage.setItem("nicon_lang", "vi"));
  await page.goto("/admin/workflows", { waitUntil: "networkidle" });

  const sign = page.getByRole("row", { name: /Ký hợp đồng/ }).first();
  await sign.getByRole("button", { name: "Sửa" }).click();
  const dialog = page.getByRole("dialog");
  const first = dialog.getByTestId("wf-step-0");
  await expect(first.getByRole("button", { name: "Bỏ Phụ trách Pháp lý" })).toBeVisible();
  await expect(first.getByRole("button", { name: "Bỏ Kế toán" })).toBeVisible();
  await expect(dialog.getByRole("button", { name: /cùng duyệt/ })).toHaveCount(0);
  await dialog.getByRole("button", { name: "Huỷ" }).click();
});
