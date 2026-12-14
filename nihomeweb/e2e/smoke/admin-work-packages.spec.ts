import { randomUUID } from "node:crypto";
import { expect, test, TEST_USERS } from "../fixtures/auth";
import { execSql } from "../fixtures/db";
import { hardDeleteBusinessRoot } from "../fixtures/hardDelete";

test("project, contract and internal work package tabs render without browser errors", async ({
  page,
  loginInBrowserAs,
}) => {
  const errors: string[] = [];
  page.on("pageerror", (error) => errors.push(error.message));
  page.on("console", (message) => {
    if (message.type() === "error" && !/WebSocket|\[vite\]/i.test(message.text()))
      errors.push(message.text());
  });

  await loginInBrowserAs(page, TEST_USERS.superAdmin);
  await page.setViewportSize({ width: 390, height: 844 });
  const response = await page.goto("/admin/work-packages");
  expect(response?.status()).toBeLessThan(400);
  await expect(page.getByTestId("work-packages-page")).toBeVisible({ timeout: 15_000 });
  await expect(page.getByRole("link", { name: /Theo dự án|Project work/i })).toBeVisible();

  // Work is filed under the project, never a contract (NICON, 19/11/2026).
  await expect(page.getByRole("link", { name: /Theo hợp đồng|Contract work/i })).toHaveCount(0);

  await page.getByRole("link", { name: /Công việc nội bộ|Internal work/i }).click();
  await expect(page).toHaveURL(/\/admin\/work-packages\/internal/);
  await expect(page.getByTestId("work-packages-page")).toBeVisible();
  expect(errors).toEqual([]);
});

test("ordinary task accepts multiple private attachments on mobile and tablet", async ({
  page,
  api,
  loginAs,
  loginInBrowserAs,
}) => {
  const headers = { Authorization: `Bearer ${await loginAs(TEST_USERS.superAdmin)}` };
  const writeHeaders = () => ({ ...headers, "Idempotency-Key": randomUUID() });
  const options = await (await api.get("/api/work-packages/options", { headers })).json();
  const department = options.departments.find(
    (item: { code: string }) => item.code === "PROCUREMENT",
  );
  const lead = options.users.find(
    (item: { roleGroupId: number; canLead: boolean }) =>
      item.roleGroupId === department.id && item.canLead,
  );
  const assignee = options.users.find(
    (item: { roleGroupId: number; userId: number }) =>
      item.roleGroupId === department.id && item.userId !== lead.userId,
  );
  const projects = await (
    await api.get("/api/operational-projects?pageSize=1", { headers })
  ).json();
  const created = await api.post("/api/work-packages", {
    headers: writeHeaders(),
    data: {
      kind: "Project",
      purpose: "General",
      name: `Hồ sơ lắp đặt điện NICON ${Date.now()}`,
      operationalProjectId: projects.items[0].id,
      departmentRoleGroupId: department.id,
      leadUserId: lead.userId,
    },
  });
  expect(created.status(), await created.text()).toBe(201);
  const workPackage = await created.json();
  try {
    const taskResponse = await api.post(`/api/work-packages/${workPackage.id}/tasks`, {
      headers: writeHeaders(),
      data: {
        wbsCode: "MEP-01",
        title: "Kiểm tra bản vẽ và biên bản vật tư điện",
        assigneeUserId: assignee.userId,
        approverUserId: lead.userId,
        plannedStart: "2026-10-23T00:00:00Z",
        plannedEnd: "2026-10-30T00:00:00Z",
      },
    });
    expect(taskResponse.status(), await taskResponse.text()).toBe(201);
    const task = await taskResponse.json();

    await loginInBrowserAs(page, TEST_USERS.superAdmin);
    await page.setViewportSize({ width: 390, height: 844 });
    await page.goto(`/admin/work-packages/${workPackage.id}`);
    const row = page.getByTestId("work-task-row").filter({ hasText: task.title });

    // The title opens the details over the package; notification links land on the same dialog.
    const detail = page.getByRole("dialog");
    await row.getByRole("link", { name: task.title }).click();
    await expect(detail.getByTestId("work-task-detail")).toBeVisible();
    await expect(page).toHaveURL(new RegExp(`\\?taskId=${task.id}$`));
    await page.keyboard.press("Escape");
    await expect(detail).toHaveCount(0);
    await expect(page).toHaveURL(new RegExp(`/admin/work-packages/${workPackage.id}$`));
    await page.goto(`/admin/work-packages/${workPackage.id}?taskId=${task.id}`);
    await expect(detail.getByRole("heading", { name: task.title })).toBeVisible();
    await page.keyboard.press("Escape");
    await expect(detail).toHaveCount(0);

    await row.getByRole("button", { name: /^(Thao tác|Actions)$/i }).click();
    await page.getByRole("menuitem", { name: /^(Sửa|Edit)$/i }).click();
    const form = page.getByRole("dialog");
    await form.locator('input[type="file"]').setInputFiles([
      {
        name: "ban-ve-dien.pdf",
        mimeType: "application/pdf",
        buffer: Buffer.from("NICON drawing"),
      },
      {
        name: "bien-ban-vat-tu.xlsx",
        mimeType: "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
        buffer: Buffer.from("NICON material record"),
      },
      {
        name: "ban-ve-dien.png",
        mimeType: "image/png",
        buffer: Buffer.from(
          "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAusB9Wl2n1cAAAAASUVORK5CYII=",
          "base64",
        ),
      },
    ]);
    await expect(form).toContainText("ban-ve-dien.pdf");
    await expect(form).toContainText("bien-ban-vat-tu.xlsx");
    await expect(form).toContainText("ban-ve-dien.png");
    await form.getByRole("button", { name: /Lưu thay đổi|Save changes/i }).click();
    await expect(form).toHaveCount(0);

    await row.getByRole("button", { name: /Tệp đính kèm|Attachments/i }).click();
    const attachmentDialog = page.getByRole("dialog");
    await expect(attachmentDialog).toContainText("ban-ve-dien.pdf");
    await expect(attachmentDialog).toContainText("bien-ban-vat-tu.xlsx");
    await expect(attachmentDialog).toContainText("ban-ve-dien.png");
    for (const width of [390, 768]) {
      await page.setViewportSize({ width, height: 900 });
      expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(
        true,
      );
      await expect
        .poll(async () => {
          const box = await attachmentDialog.boundingBox();
          return box ? box.x >= 0 && box.x + box.width <= width : false;
        })
        .toBe(true);
    }
    const imageRow = attachmentDialog.locator("li").filter({ hasText: "ban-ve-dien.png" });
    await imageRow.getByRole("button", { name: /Xem trước|Preview/i }).click();
    const previewDialog = page.getByRole("dialog").last();
    await expect(previewDialog.getByRole("img", { name: "ban-ve-dien.png" })).toBeVisible();
    await previewDialog
      .getByRole("button", { name: /^(Đóng|Close)$/i })
      .last()
      .click();
    await expect(attachmentDialog).toBeVisible();
    const attachments = await (
      await api.get(`/api/work-packages/${workPackage.id}/tasks/${task.id}/attachments`, {
        headers,
      })
    ).json();
    expect(attachments).toHaveLength(3);
  } finally {
    const detail = await api.get(`/api/work-packages/${workPackage.id}`, { headers });
    if (detail.ok()) {
      const work = await detail.json();
      for (const task of work.tasks) {
        const response = await api.get(
          `/api/work-packages/${workPackage.id}/tasks/${task.id}/attachments`,
          { headers },
        );
        if (response.ok()) {
          for (const attachment of await response.json()) {
            await api.delete(
              `/api/work-packages/${workPackage.id}/tasks/${task.id}/attachments/${attachment.id}`,
              { headers },
            );
          }
        }
      }
    }
    await hardDeleteBusinessRoot(api, headers, `/api/work-packages/${workPackage.id}`);
  }
});

test("legal package explains the permit step and disables completion until it is issued", async ({
  page,
  api,
  loginAs,
  loginInBrowserAs,
}) => {
  const headers = { Authorization: `Bearer ${await loginAs(TEST_USERS.superAdmin)}` };
  const list = await api.get(
    "/api/work-packages?purpose=LegalPermitting&status=Active&pageSize=100",
    {
      headers,
    },
  );
  expect(list.status()).toBe(200);
  type Task = { id: number; wbsCode: string; status: string; hasSubtasks: boolean };
  type Permit = {
    workTaskId?: number | null;
    status: string;
    issuedAt?: string | null;
    issuedFilePath?: string | null;
  };
  const items = (await list.json()).items as Array<{
    id: number;
    operationalProjectId?: number | null;
    tasks: Task[];
  }>;
  let fixture: { packageId: number; wbsCode: string } | undefined;
  for (const item of items) {
    const task = item.tasks.find(
      (candidate) => !candidate.hasSubtasks && ["Planned", "InProgress"].includes(candidate.status),
    );
    if (!task || !item.operationalProjectId) continue;
    const permits = await api.get(
      `/api/permits?operationalProjectId=${item.operationalProjectId}&pageSize=200`,
      { headers },
    );
    expect(permits.status()).toBe(200);
    const permit = ((await permits.json()).items as Permit[]).find(
      (candidate) => candidate.workTaskId === task.id,
    );
    const ready =
      permit?.status === "Issued" && Boolean(permit.issuedAt) && Boolean(permit.issuedFilePath);
    if (!ready) {
      fixture = { packageId: item.id, wbsCode: task.wbsCode };
      break;
    }
  }
  expect(
    fixture,
    "an active legal package with a task blocked by an unissued permit is required",
  ).toBeTruthy();

  await loginInBrowserAs(page, TEST_USERS.superAdmin);
  await page.addInitScript(() => localStorage.setItem("nicon_lang", "en"));
  await page.setViewportSize({ width: 1440, height: 1000 });
  await page.goto(`/admin/work-packages/${fixture!.packageId}`);
  const path = page.getByTestId("work-package-path");
  await expect(path).toBeVisible();
  await expect(path).toContainText("Path to close");
  await expect(path).toContainText("Issue the permit for");
  await expect(path.getByRole("link", { name: "Open permit" })).toBeVisible();
  await expect(path.getByRole("link", { name: "View task" })).toBeVisible();

  const row = page.getByTestId("work-task-row").filter({ hasText: fixture!.wbsCode }).first();
  await expect(row.getByRole("button", { name: /^Complete$/ })).toBeDisabled();
  await expect(row.getByRole("link", { name: /^(Permit|No permit)/ })).toBeVisible();

  await page.setViewportSize({ width: 390, height: 844 });
  await page.reload();
  await expect(page.getByTestId("work-package-path")).toBeVisible();
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true);
});

for (const width of [390, 768])
  test(`ordinary work subtasks render as a hierarchy at ${width}px`, async ({
    page,
    api,
    loginAs,
    loginInBrowserAs,
  }) => {
    const headers = { Authorization: `Bearer ${await loginAs(TEST_USERS.superAdmin)}` };
    const writeHeaders = () => ({ ...headers, "Idempotency-Key": randomUUID() });
    const options = await (await api.get("/api/work-packages/options", { headers })).json();
    const department = options.departments.find(
      (item: { code: string }) => item.code === "PROCUREMENT",
    );
    const lead = options.users.find(
      (item: { roleGroupId: number; canLead: boolean }) =>
        item.roleGroupId === department.id && item.canLead,
    );
    const assignee = options.users.find(
      (item: { roleGroupId: number; userId: number }) =>
        item.roleGroupId === department.id && item.userId !== lead.userId,
    );
    expect(lead).toBeTruthy();
    expect(assignee).toBeTruthy();
    const projects = await (
      await api.get("/api/operational-projects?pageSize=1", { headers })
    ).json();
    const created = await api.post("/api/work-packages", {
      headers: writeHeaders(),
      data: {
        kind: "Project",
        purpose: "General",
        name: `Điều phối vật tư dự án NICON ${Date.now()}`,
        operationalProjectId: projects.items[0].id,
        departmentRoleGroupId: department.id,
        leadUserId: lead.userId,
      },
    });
    expect(created.status(), await created.text()).toBe(201);
    const workPackage = await created.json();
    try {
      const parentResponse = await api.post(`/api/work-packages/${workPackage.id}/tasks`, {
        headers: writeHeaders(),
        data: {
          wbsCode: "VT-01",
          title: "Tổng hợp yêu cầu vật tư thi công",
          assigneeUserId: assignee.userId,
          approverUserId: lead.userId,
          plannedStart: "2026-10-23T00:00:00Z",
          plannedEnd: "2026-10-30T00:00:00Z",
        },
      });
      expect(parentResponse.status(), await parentResponse.text()).toBe(201);
      const parent = await parentResponse.json();
      const childResponse = await api.post(`/api/work-packages/${workPackage.id}/tasks`, {
        headers: writeHeaders(),
        data: {
          parentTaskId: parent.id,
          wbsCode: "VT-01.1",
          title: "Kiểm tra khối lượng vật tư",
          assigneeUserId: assignee.userId,
          approverUserId: lead.userId,
          plannedStart: "2026-10-23T00:00:00Z",
          plannedEnd: "2026-10-30T00:00:00Z",
        },
      });
      expect(childResponse.status(), await childResponse.text()).toBe(201);
      const child = await childResponse.json();
      const canceledChildResponse = await api.post(`/api/work-packages/${workPackage.id}/tasks`, {
        headers: writeHeaders(),
        data: {
          parentTaskId: parent.id,
          wbsCode: "VT-01.2",
          title: "Ngừng kiểm tra vật tư dự phòng",
          assigneeUserId: assignee.userId,
          approverUserId: lead.userId,
          plannedStart: "2026-10-23T00:00:00Z",
          plannedEnd: "2026-10-30T00:00:00Z",
        },
      });
      expect(canceledChildResponse.status(), await canceledChildResponse.text()).toBe(201);
      const canceledChild = await canceledChildResponse.json();
      const currentPackage = await (
        await api.get(`/api/work-packages/${workPackage.id}`, { headers })
      ).json();
      const activated = await api.put(`/api/work-packages/${workPackage.id}`, {
        headers: {
          ...writeHeaders(),
          "If-Match": `"${currentPackage.rowVersion}"`,
        },
        data: {
          name: currentPackage.name,
          status: "Active",
          rowVersion: currentPackage.rowVersion,
        },
      });
      expect(activated.status(), await activated.text()).toBe(200);
      const started = await api.put(
        `/api/work-packages/${workPackage.id}/tasks/${child.id}/progress`,
        {
          headers: writeHeaders(),
          data: {
            status: "InProgress",
            progressPercent: 25,
            rowVersion: child.rowVersion,
          },
        },
      );
      expect(started.status(), await started.text()).toBe(200);
      const canceled = await api.put(
        `/api/work-packages/${workPackage.id}/tasks/${canceledChild.id}/progress`,
        {
          headers: writeHeaders(),
          data: {
            status: "Cancelled",
            progressPercent: 0,
            rowVersion: canceledChild.rowVersion,
          },
        },
      );
      expect(canceled.status(), await canceled.text()).toBe(200);
      await loginInBrowserAs(page, TEST_USERS.superAdmin);
      await page.setViewportSize({ width, height: 844 });
      await page.goto(`/admin/work-packages/${workPackage.id}`);
      const rows = page.getByTestId("work-task-row");
      await expect(rows).toHaveCount(3);
      await expect(rows.nth(0)).toContainText("Tổng hợp yêu cầu vật tư thi công");
      await expect(rows.nth(0)).toContainText(/Tự tổng hợp từ con|Rolled up from subtasks/);
      await expect(rows.nth(1)).toContainText("Kiểm tra khối lượng vật tư");
      await rows
        .nth(0)
        .getByRole("button", { name: /^(Thao tác|Actions)$/i })
        .click();
      await page.getByRole("menuitem", { name: /Thêm công việc con|Add subtask/ }).click();
      const addTaskDialog = page.getByRole("dialog");
      await expect(addTaskDialog).toContainText("VT-01");
      await addTaskDialog.getByRole("button", { name: /Hủy|Huỷ|Cancel/ }).click();

      const parentRow = page.getByTestId("work-task-row").filter({
        hasText: "Tổng hợp yêu cầu vật tư thi công",
      });
      const completeButton = parentRow.getByRole("button", { name: /Hoàn thành|Complete/ });
      await completeButton.click();
      const confirmation = page.getByRole("alertdialog");
      await expect(confirmation).toContainText("Các công việc đang thực hiện");
      await expect(confirmation).toContainText("Kiểm tra khối lượng vật tư");
      await expect(confirmation).not.toContainText("Ngừng kiểm tra vật tư dự phòng");
      await confirmation.getByRole("button", { name: /Hủy|Huỷ|Cancel/ }).click();
      await expect(confirmation).toHaveCount(0);

      await completeButton.click();
      const completionResponse = page.waitForResponse(
        (response) =>
          response.url().includes(`/api/work-packages/${workPackage.id}/tasks/`) &&
          response.url().endsWith("/progress") &&
          response.request().method() === "PUT",
      );
      await page
        .getByRole("alertdialog")
        .getByRole("button", { name: /Hoàn thành|Complete/ })
        .click();
      expect((await completionResponse).status()).toBe(200);

      const completed = await (
        await api.get(`/api/work-packages/${workPackage.id}`, { headers })
      ).json();
      const completedTasks = new Map(
        completed.tasks.map((task: { id: number; status: string }) => [task.id, task.status]),
      );
      expect(completedTasks.get(parent.id)).toBe("Completed");
      expect(completedTasks.get(child.id)).toBe("Completed");
      expect(completedTasks.get(canceledChild.id)).toBe("Cancelled");
    } finally {
      await hardDeleteBusinessRoot(api, headers, `/api/work-packages/${workPackage.id}`);
    }
  });

test("project package picker offers every active receiving department", async ({
  page,
  api,
  loginAs,
  loginInBrowserAs,
}) => {
  const headers = { Authorization: `Bearer ${await loginAs(TEST_USERS.superAdmin)}` };
  const response = await api.get("/api/work-packages/departments", { headers });
  expect(response.status()).toBe(200);
  const departments: { id: number; code: string }[] = await response.json();
  expect(departments.length).toBeGreaterThan(2);

  await loginInBrowserAs(page, TEST_USERS.superAdmin);
  await page.addInitScript(() => localStorage.setItem("nicon_lang", "vi"));
  await page.goto("/admin/work-packages");
  await page.getByRole("button", { name: "Tạo nhóm công việc" }).click();
  const dialog = page.getByRole("dialog");
  await dialog.getByTestId("work-package-department").click();
  await expect(page.getByRole("option")).toHaveCount(departments.length);
});

test("package manager can edit package metadata in the browser", async ({
  page,
  api,
  loginAs,
  loginInBrowserAs,
}) => {
  const headers = { Authorization: `Bearer ${await loginAs(TEST_USERS.superAdmin)}` };
  const list = await api.get("/api/work-packages?purpose=LegalPermitting&pageSize=100", {
    headers,
  });
  expect(list.status()).toBe(200);
  const { items } = await list.json();
  const packageId = items.find((item: { status: string }) => item.status === "Active")?.id;
  expect(packageId, "active seeded legal package required").toBeTruthy();
  const currentResponse = await api.get(`/api/work-packages/${packageId}`, { headers });
  expect(currentResponse.status()).toBe(200);
  const original = await currentResponse.json();
  const updatedName = `${original.name} - kiểm thử sửa`;

  try {
    await loginInBrowserAs(page, TEST_USERS.superAdmin);
    await page.addInitScript(() => localStorage.setItem("nicon_lang", "vi"));
    await page.setViewportSize({ width: 390, height: 844 });
    await page.goto(`/admin/work-packages/${packageId}`);
    await page.getByTestId("work-package-edit").click();
    const dialog = page.getByRole("dialog");
    await dialog.locator('input[maxlength="300"]').fill(updatedName);
    await dialog.getByRole("button", { name: "Lưu thay đổi" }).click();
    await expect(dialog).toHaveCount(0);
    await expect(page.getByRole("heading", { name: updatedName })).toBeVisible();
    const saved = await api.get(`/api/work-packages/${packageId}`, { headers });
    expect((await saved.json()).name).toBe(updatedName);
  } finally {
    const latestResponse = await api.get(`/api/work-packages/${packageId}`, { headers });
    if (latestResponse.ok()) {
      const latest = await latestResponse.json();
      if (latest.name !== original.name) {
        const restored = await api.put(`/api/work-packages/${packageId}`, {
          headers: { ...headers, "Idempotency-Key": randomUUID() },
          data: {
            name: original.name,
            description: original.description,
            contractId: original.contractId,
            status: original.status,
            plannedStart: original.plannedStart,
            plannedEnd: original.plannedEnd,
            rowVersion: latest.rowVersion,
          },
        });
        expect(restored.status()).toBe(200);
      }
    }
  }
});

test("a project package cannot be linked to a contract", async ({
  page,
  api,
  loginAs,
  loginInBrowserAs,
}) => {
  const headers = { Authorization: `Bearer ${await loginAs(TEST_USERS.superAdmin)}` };
  const contractsResponse = await api.get("/api/contracts?direction=Upstream&pageSize=100", {
    headers,
  });
  expect(contractsResponse.status()).toBe(200);
  const contracts = (await contractsResponse.json()).items as {
    id: number;
    operationalProjectId: number | null;
  }[];
  const contract = contracts.find((item) => item.operationalProjectId);
  expect(contract, "a seeded upstream contract linked to a project is required").toBeTruthy();
  const optionsResponse = await api.get("/api/work-packages/options", { headers });
  expect(optionsResponse.status()).toBe(200);
  const options = await optionsResponse.json();
  const lead = options.users.find(
    (user: { canLead: boolean; roleGroupId: number }) => user.canLead && user.roleGroupId,
  );
  expect(lead, "an active department lead is required").toBeTruthy();
  const base = {
    purpose: "General",
    operationalProjectId: contract!.operationalProjectId,
    departmentRoleGroupId: lead.roleGroupId,
    leadUserId: lead.userId,
  };

  // The API refuses a contract link, with a reason the user can act on.
  const linked = await api.post("/api/work-packages", {
    headers: { ...headers, "Idempotency-Key": randomUUID() },
    data: { ...base, kind: "Project", name: "Gắn hợp đồng", contractId: contract!.id },
  });
  expect(linked.status()).toBe(400);
  expect(await linked.text()).toContain("không gắn với hợp đồng");

  const created = await api.post("/api/work-packages", {
    headers: { ...headers, "Idempotency-Key": randomUUID() },
    data: { ...base, kind: "Project", name: `Phối hợp hồ sơ dự án NICON ${Date.now()}` },
  });
  expect(created.status(), await created.text()).toBe(201);
  const packageId = (await created.json()).id as number;

  try {
    await loginInBrowserAs(page, TEST_USERS.superAdmin);
    await page.goto(`/admin/work-packages/${packageId}`);
    await page.getByTestId("work-package-edit").click();
    const dialog = page.getByRole("dialog");
    await expect(dialog).toBeVisible();
    await expect(dialog.getByText(/Hợp đồng|Contract/)).toHaveCount(0);
    await dialog.getByRole("button", { name: /Lưu|Save/ }).click();
    await expect(dialog).toHaveCount(0);
    const saved = await api.get(`/api/work-packages/${packageId}`, { headers });
    expect(await saved.json()).toMatchObject({ contractId: null, kind: "Project" });
  } finally {
    await hardDeleteBusinessRoot(api, headers, `/api/work-packages/${packageId}`);
  }
});

test("editing a task excludes descendants from predecessor choices", async ({
  page,
  api,
  loginAs,
  loginInBrowserAs,
}) => {
  const headers = { Authorization: `Bearer ${await loginAs(TEST_USERS.superAdmin)}` };
  const list = await api.get("/api/work-packages?purpose=LegalPermitting&pageSize=100", {
    headers,
  });
  expect(list.status()).toBe(200);
  const { items } = await list.json();
  type Task = {
    id: number;
    status: string;
    predecessorTaskIds: number[];
    wbsCode: string;
    title: string;
  };
  // Legal packages opened when a contract is activated start without tasks, so look
  // for an active one that has an editable task another task depends on.
  let packageId: number | undefined;
  let detail: { tasks: Task[] } | undefined;
  let task: Task | undefined;
  for (const item of items as { id: number; status: string }[]) {
    if (item.status !== "Active") continue;
    const detailResponse = await api.get(`/api/work-packages/${item.id}`, { headers });
    expect(detailResponse.status()).toBe(200);
    const candidateDetail = (await detailResponse.json()) as { tasks: Task[] };
    task = candidateDetail.tasks.find(
      (candidate) =>
        ["Planned", "InProgress"].includes(candidate.status) &&
        candidateDetail.tasks.some((other) => other.predecessorTaskIds.includes(candidate.id)),
    );
    if (task) {
      packageId = item.id;
      detail = candidateDetail;
      break;
    }
  }
  expect(
    task,
    "an active legal package with an editable task another task depends on is required",
  ).toBeTruthy();
  const descendant = detail!.tasks.find((candidate) =>
    candidate.predecessorTaskIds.includes(task!.id),
  )!;

  await loginInBrowserAs(page, TEST_USERS.superAdmin);
  await page.addInitScript(() => localStorage.setItem("nicon_lang", "vi"));
  await page.setViewportSize({ width: 768, height: 900 });
  await page.goto(`/admin/work-packages/${packageId}`);
  await page
    .locator(`#task-${task!.id}`)
    .getByRole("button", { name: /^(Thao tác|Actions)$/ })
    .click();
  await page.getByRole("menuitem", { name: /^(Sửa|Edit)$/ }).click();
  const dialog = page.getByRole("dialog");
  await expect(dialog.getByText(`${descendant.wbsCode} · ${descendant.title}`)).toHaveCount(0);
  await expect(dialog.getByText("Người theo dõi (CC)")).toBeVisible();
});

test("work package workspace remains usable at mobile and tablet widths", async ({
  page,
  loginInBrowserAs,
}) => {
  await loginInBrowserAs(page, TEST_USERS.superAdmin);

  for (const width of [390, 768]) {
    await page.setViewportSize({ width, height: 844 });
    await page.goto("/admin/work-packages");
    await expect(page.getByTestId("work-packages-page")).toBeVisible({ timeout: 15_000 });
    const dimensions = await page.locator("html").evaluate((element) => ({
      clientWidth: element.clientWidth,
      scrollWidth: element.scrollWidth,
    }));
    expect(dimensions.scrollWidth).toBeLessThanOrEqual(dimensions.clientWidth);
  }
});

test("back from a work package detail restores the package list", async ({
  page,
  loginInBrowserAs,
}) => {
  await loginInBrowserAs(page, TEST_USERS.superAdmin);
  await page.goto("/admin/work-packages");
  await expect(page.getByTestId("work-packages-page")).toBeVisible({ timeout: 15_000 });

  const firstPackage = page.getByTestId("work-package-card").first();
  await expect(firstPackage.or(page.getByText("Chưa có nhóm công việc phù hợp."))).toBeVisible();
  test.skip(
    (await firstPackage.count()) === 0,
    "The seeded environment has no work package to open",
  );
  await firstPackage.click();
  await expect(page).toHaveURL(/\/admin\/work-packages\/\d+$/);

  await page.getByTestId("work-package-back").click();

  await expect(page).toHaveURL(/\/admin\/work-packages$/);
  await expect(page.getByRole("heading", { name: /Nhóm công việc|Work packages/i })).toBeVisible();
  await expect(page.getByTestId("work-package-back")).toHaveCount(0);
});

for (const width of [390, 1440]) {
  test(`work package filters combine and survive reload at ${width}px`, async ({
    page,
    api,
    loginAs,
    loginInBrowserAs,
  }, testInfo) => {
    const headers = { Authorization: `Bearer ${await loginAs(TEST_USERS.superAdmin)}` };
    const response = await api.get("/api/work-packages?kind=Project&pageSize=100", { headers });
    expect(response.status()).toBe(200);
    const { items } = await response.json();
    expect(items.length, "seeded project packages required").toBeGreaterThan(0);
    const fixture = items[0];
    await page.setViewportSize({ width, height: 900 });
    await loginInBrowserAs(page, TEST_USERS.superAdmin);
    await page.goto("/admin/work-packages");
    const openFilters = async () => {
      const toggle = page.getByRole("button", { name: /^Bộ lọc/ });
      if ((await toggle.getAttribute("aria-expanded")) === "false") await toggle.click();
    };
    await openFilters();
    const expectFiltered = async (action: () => Promise<unknown>, key: string, value: string) => {
      const loaded = page.waitForResponse((res) => {
        const url = new URL(res.url());
        return url.pathname === "/api/work-packages" && url.searchParams.get(key) === value;
      });
      await action();
      const result = await loaded;
      expect(result.status()).toBe(200);
      const body = await result.json();
      await expect(page.getByTestId("work-package-card")).toHaveCount(body.items.length);
      return body.items;
    };
    const departments = await expectFiltered(
      () => page.locator("#wp-department").selectOption(String(fixture.departmentRoleGroupId)),
      "departmentRoleGroupId",
      String(fixture.departmentRoleGroupId),
    );
    expect(departments.length).toBeGreaterThan(0);
    expect(
      departments.every(
        (item: { departmentRoleGroupId: number }) =>
          item.departmentRoleGroupId === fixture.departmentRoleGroupId,
      ),
    ).toBe(true);
    await expectFiltered(
      () => page.locator("#wp-status").selectOption(fixture.status),
      "status",
      fixture.status,
    );
    await expectFiltered(
      () => page.locator("#wp-purpose").selectOption(fixture.purpose),
      "purpose",
      fixture.purpose,
    );
    await expectFiltered(
      () => page.locator("#wp-project").selectOption(String(fixture.operationalProjectId)),
      "operationalProjectId",
      String(fixture.operationalProjectId),
    );
    await expectFiltered(
      () => page.locator("#wp-search").fill(fixture.code),
      "search",
      fixture.code,
    );
    await expect(page.getByTestId("work-package-card")).toHaveCount(1);
    await page.reload();
    await openFilters();
    await expect(page.locator("#wp-department")).toHaveValue(String(fixture.departmentRoleGroupId));
    await expect(page.locator("#wp-status")).toHaveValue(fixture.status);
    await expect(page.locator("#wp-purpose")).toHaveValue(fixture.purpose);
    await expect(page.locator("#wp-project")).toHaveValue(String(fixture.operationalProjectId));
    await expect(page.getByTestId("work-package-card")).toHaveCount(1);
    await page.screenshot({
      path: testInfo.outputPath(`work-package-filters-${width}.png`),
      fullPage: true,
    });
    await expectFiltered(
      () => page.locator("#wp-search").fill("NICON_NO_MATCH_74918"),
      "search",
      "NICON_NO_MATCH_74918",
    );
    await expect(page.getByText("Chưa có nhóm công việc phù hợp.")).toBeVisible();
    await page.getByRole("link", { name: /Công việc nội bộ|Internal work/i }).click();
    await openFilters();
    await expect(page.locator("#wp-project")).toHaveCount(0);
    await expect(page.locator("#wp-department")).toHaveValue(String(fixture.departmentRoleGroupId));
    await expect(page).not.toHaveURL(/projectId=/);
    await page.getByRole("button", { name: "Bỏ bộ lọc", exact: true }).click();
    await expect(page).toHaveURL(/\/admin\/work-packages\/internal$/);
    await expect(page.locator("#wp-department")).toHaveValue("");
    await expect(page.locator("#wp-status")).toHaveValue("");
    await expect(page.locator("#wp-purpose")).toHaveValue("");
    await expect(page.locator("#wp-search")).toHaveValue("");
    const dimensions = await page
      .locator("html")
      .evaluate((element) => ({ width: element.clientWidth, scroll: element.scrollWidth }));
    expect(dimensions.scroll).toBeLessThanOrEqual(dimensions.width);
  });
}

test("work packages open as a status board and switch to cards", async ({
  page,
  loginInBrowserAs,
}) => {
  await page.addInitScript(() => localStorage.setItem("nicon_lang", "vi"));
  await loginInBrowserAs(page, TEST_USERS.superAdmin);
  await page.goto("/admin/work-packages");
  await expect(page.getByRole("button", { name: "Kanban", exact: true })).toHaveAttribute(
    "aria-pressed",
    "true",
  );
  const board = page.getByRole("region", { name: /^Nhóm công việc theo trạng thái/ });
  await expect(board).toBeVisible();
  // One column per status that holds a package, and a card sits only in the column of its status.
  await expect(
    board.getByRole("region", { name: /^(Dự kiến|Đang thực hiện|Hoàn thành) \(/ }).first(),
  ).toBeVisible();
  await expect(page.getByTestId("work-package-card").first()).toBeVisible();
  await page.getByRole("button", { name: "Thẻ", exact: true }).click();
  await expect(page).toHaveURL(/view=cards/);
  await expect(board).toHaveCount(0);
  await expect(page.getByTestId("work-package-card").first()).toBeVisible();
  await page.reload();
  await expect(page.getByRole("button", { name: "Thẻ", exact: true })).toHaveAttribute(
    "aria-pressed",
    "true",
  );
  // Clearing the filters keeps the chosen view.
  await page.goto("/admin/work-packages?view=cards&status=Active");
  await page.getByRole("button", { name: "Bỏ bộ lọc", exact: true }).click();
  await expect(page).not.toHaveURL(/status=/);
  await expect(page).toHaveURL(/view=cards/);
  await page.getByRole("button", { name: "Kanban", exact: true }).click();
  await expect(page).not.toHaveURL(/view=/);
  await expect(board).toBeVisible();
  // A status filter leaves only its own column.
  await page.goto("/admin/work-packages?status=Active");
  await expect(board.getByRole("region")).toHaveCount(1);
  await expect(board.getByRole("region", { name: /^Đang thực hiện \(/ })).toBeVisible();
});

test("department filter works without project-catalog permission", async ({
  page,
  api,
  loginAs,
  loginInBrowserAs,
}) => {
  const headers = { Authorization: `Bearer ${await loginAs(TEST_USERS.superAdmin)}` };
  const code = `WORK_FILTER_${Date.now()}`;
  const role = await api.post("/api/admin/rbac/roles", {
    headers,
    data: {
      code,
      name: "NICON lọc công việc nội bộ",
      permissions: ["dashboard.view", "work.packages.view"],
    },
  });
  expect(role.status()).toBe(201);
  const { id: roleId } = await role.json();
  const user = {
    phoneNumber: `09${String(Date.now()).slice(-8)}`,
    password: "Admin@123",
    role: code,
  };
  let userId: number | undefined;
  try {
    const created = await api.post("/api/users", {
      headers,
      data: {
        ...user,
        fullName: "NICON kiểm tra bộ lọc phòng ban",
        email: `${code.toLowerCase()}@e2e.nihome.local`,
      },
    });
    expect(created.status()).toBe(201);
    userId = (await created.json()).id;
    const denied: string[] = [];
    page.on("response", (response) => {
      if (response.status() === 403) denied.push(response.url());
    });
    await loginInBrowserAs(page, user);
    await page.goto("/admin/work-packages?kind=Internal");
    await page.getByRole("button", { name: /^Bộ lọc/ }).click();
    await expect(page.locator("#wp-department option").nth(1)).toBeAttached();
    await expect(page.locator("#wp-project")).toHaveCount(0);
    const departmentId = await page.locator("#wp-department option").nth(1).getAttribute("value");
    const loaded = page.waitForResponse(
      (response) =>
        new URL(response.url()).pathname === "/api/work-packages" &&
        new URL(response.url()).searchParams.get("departmentRoleGroupId") === departmentId,
    );
    await page.locator("#wp-department").selectOption(departmentId!);
    expect((await loaded).status()).toBe(200);
    expect(denied).toEqual([]);
  } finally {
    if (Number.isInteger(userId)) {
      execSql(`UPDATE users SET RoleEntityId = NULL WHERE Id = ${userId}`);
      execSql(`DELETE FROM refresh_tokens WHERE UserId = ${userId}`);
      execSql(`DELETE FROM users WHERE Id = ${userId}`);
    }
    expect((await api.delete(`/api/admin/rbac/roles/${roleId}`, { headers })).status()).toBe(200);
  }
});

test("project filter loads all catalog pages without requesting an extra page", async ({
  page,
  api,
  loginAs,
  loginInBrowserAs,
}) => {
  const headers = { Authorization: `Bearer ${await loginAs(TEST_USERS.superAdmin)}` };
  const response = await api.get("/api/operational-projects?page=1&pageSize=100", { headers });
  expect(response.status()).toBe(200);
  const catalog = await response.json();
  expect(Number.isInteger(catalog.total)).toBe(true);
  const requestedPages: number[] = [];
  page.on("request", (request) => {
    const url = new URL(request.url());
    if (url.pathname === "/api/operational-projects" && url.searchParams.get("pageSize") === "100")
      requestedPages.push(Number(url.searchParams.get("page")));
  });
  await loginInBrowserAs(page, TEST_USERS.superAdmin);
  await page.goto("/admin/work-packages");
  await page.getByRole("button", { name: /^Bộ lọc/ }).click();
  await expect(page.locator("#wp-project option")).toHaveCount(catalog.total + 1);
  const expectedPages = Array.from(
    { length: Math.max(1, Math.ceil(catalog.total / 100)) },
    (_, index) => index + 1,
  );
  expect(requestedPages).toEqual(expectedPages);
});
