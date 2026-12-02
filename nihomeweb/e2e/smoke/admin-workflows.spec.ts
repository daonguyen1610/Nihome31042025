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

    // The approver is the only thing a step needs.
    await dialog.getByTestId("wf-step-0").getByRole("combobox").click();
    await page.getByRole("option", { name: "Trưởng bộ phận · Cung ứng", exact: true }).click();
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
        steps: { name: string; approverRoleCode: string }[];
      }[]
    ).find((item) => item.action === action)!;
    expect(created.module).toBe("e2e.workflow");
    expect(created.steps).toEqual([
      expect.objectContaining({
        name: "Trưởng bộ phận · Cung ứng duyệt",
        approverRoleCode: "DEPT_HEAD:PROCUREMENT",
      }),
    ]);

    // The quote workflow states how the app applies it.
    await page
      .getByRole("row", { name: /Duyệt báo giá/ })
      .getByRole("button", { name: "Sửa" })
      .click();
    const quoteDialog = page.getByRole("dialog");
    await expect(quoteDialog).toContainText("người gửi chọn người duyệt cho từng bước");

    // A step name that names the previous approver is cleared when the approver changes,
    // so the step is not saved telling the wrong role to approve. Not saved here.
    const quoteStep = quoteDialog.getByTestId("wf-step-0");
    await expect(quoteStep.getByRole("textbox").first()).toHaveValue(/Trưởng phòng Cung ứng/);
    await quoteStep.getByRole("combobox").click();
    await page.getByRole("option", { name: "Ban Giám đốc", exact: true }).click();
    await expect(quoteStep.getByRole("textbox").first()).toHaveValue("");
    await expect(quoteStep.getByRole("textbox").first()).toHaveAttribute(
      "placeholder",
      "Ban Giám đốc duyệt",
    );
    // A step nobody can approve is refused, naming the step and what to do. Not saved.
    await quoteDialog.getByRole("button", { name: "Lưu luồng duyệt" }).click();
    await expect(quoteDialog.getByRole("alert").last()).toContainText(
      "Bước 1 (Ban Giám đốc): vai trò chưa có quyền xem và duyệt báo giá",
    );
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
    await page.getByRole("option", { name: "Department Head · Procurement", exact: true }).click();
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
    expect(created.steps.map((step) => step.name)).toEqual(["Trưởng bộ phận · Cung ứng duyệt"]);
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
  const step = (order: number, approverRoleCode: string) => ({
    order,
    name: `Bước ${order}`,
    approverRoleCode,
    slaHours: 24,
    requireAllApprovers: false,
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

test("Ký hợp đồng has Pháp chế and Kế toán in step 1; the tender stage flow takes no co-approver", async ({
  page,
  loginInBrowserAs,
}) => {
  // NICON decision D1: Kế toán reviews a contract in the same step as Pháp chế.
  await loginInBrowserAs(page, TEST_USERS.admin);
  await page.addInitScript(() => localStorage.setItem("nicon_lang", "vi"));
  await page.goto("/admin/workflows", { waitUntil: "networkidle" });

  const sign = page.getByRole("row", { name: /Ký hợp đồng/ }).first();
  await expect(sign.getByText(/\+ Kế toán/)).toBeVisible();
  await sign.getByRole("button", { name: "Sửa" }).click();
  const dialog = page.getByRole("dialog");
  await expect(dialog.getByLabel("Vai trò cùng duyệt 1")).toHaveText(/Kế toán/);
  await expect(dialog.getByRole("button", { name: "Thêm vai trò cùng duyệt" })).toHaveCount(3);
  await dialog.getByRole("button", { name: "Huỷ" }).click();

  await page
    .getByRole("row", { name: /Duyệt chuyển bước gói thầu/ })
    .getByRole("button", { name: "Sửa" })
    .click();
  await expect(dialog.getByTestId("wf-step-1")).toBeVisible();
  await expect(dialog.getByRole("button", { name: "Thêm vai trò cùng duyệt" })).toHaveCount(0);
});
