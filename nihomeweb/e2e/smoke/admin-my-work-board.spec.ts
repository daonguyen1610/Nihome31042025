import { randomUUID } from "node:crypto";
import { expect, test, TEST_USERS } from "../fixtures/auth";
import { hardDeleteBusinessRoot } from "../fixtures/hardDelete";

// Seeded actors: the Trưởng bộ phận Thiết kế assigns, the KTS does the work. Every task given to
// someone else waits for the assigner in Chờ xác nhận, project or internal (Góp ý v2 item 4). A task
// the Trưởng bộ phận gives to themselves has nobody else to confirm it, so completing it is Xong.
test("assignee moves a card to Chờ xác nhận, only the assigner moves it to Xong", async ({
  page,
  api,
  loginAs,
  loginInBrowserAs,
}) => {
  await page.addInitScript(() => localStorage.setItem("nicon_lang", "vi"));
  const login = async (user: { phoneNumber: string; password: string }) => {
    const response = await api.post("/api/auth/login", {
      data: { phoneNumber: user.phoneNumber, password: user.password },
    });
    expect(response.status()).toBe(200);
    const body = await response.json();
    return { id: body.userId as number, headers: { Authorization: `Bearer ${body.accessToken}` } };
  };
  const assigner = await login(TEST_USERS.designLead);
  const assignee = await login(TEST_USERS.architect);
  const adminHeaders = { Authorization: `Bearer ${await loginAs(TEST_USERS.superAdmin)}` };
  const write = () => ({ ...assigner.headers, "Idempotency-Key": randomUUID() });

  const options = await (
    await api.get("/api/work-packages/options", { headers: assigner.headers })
  ).json();
  const department = options.users.find(
    (item: { userId: number }) => item.userId === assigner.id,
  ).roleGroupId;
  const projects = await (
    await api.get("/api/operational-projects?pageSize=1", { headers: adminHeaders })
  ).json();
  const today = new Date().toISOString().slice(0, 10);
  const stamp = Date.now();
  const taskTitle = `Soát bản vẽ mặt bằng tầng 2 ${stamp}`;
  const trainingTitle = `Tự học quy trình BIM ${stamp}`;
  const ownTitle = `Lập kế hoạch đào tạo BIM quý tới ${stamp}`;
  const packageIds: number[] = [];

  /** A package with one task, for the KTS unless `own`, set Đang thực hiện so the task can move. */
  const addWork = async (
    kind: "Project" | "Internal",
    name: string,
    title: string,
    own = false,
  ) => {
    // Only the project PM or sales hands project work to a department; that step is setup here.
    const created = await api.post("/api/work-packages", {
      headers: kind === "Project" ? { ...adminHeaders, "Idempotency-Key": randomUUID() } : write(),
      data: {
        kind,
        purpose: "General",
        name: `${name} ${stamp}`,
        operationalProjectId: kind === "Project" ? projects.items[0].id : undefined,
        departmentRoleGroupId: department,
        leadUserId: assigner.id,
      },
    });
    expect(created.status(), await created.text()).toBe(201);
    const id = (await created.json()).id as number;
    packageIds.push(id);
    const task = await api.post(`/api/work-packages/${id}/tasks`, {
      headers: write(),
      data: {
        wbsCode: "BIM-01",
        title,
        departmentRoleGroupId: department,
        assigneeUserId: own ? assigner.id : assignee.id,
        approverUserId: own ? undefined : assigner.id,
        plannedStart: `${today}T00:00:00Z`,
        plannedEnd: `${today}T00:00:00Z`,
      },
    });
    expect(task.status(), await task.text()).toBe(201);
    const manager = kind === "Project" ? adminHeaders : assigner.headers;
    const current = await (await api.get(`/api/work-packages/${id}`, { headers: manager })).json();
    const activated = await api.put(`/api/work-packages/${id}`, {
      headers: {
        ...manager,
        "Idempotency-Key": randomUUID(),
        "If-Match": `"${current.rowVersion}"`,
      },
      data: { name: current.name, status: "Active", rowVersion: current.rowVersion },
    });
    expect(activated.status(), await activated.text()).toBe(200);
  };

  try {
    await addWork("Project", "Hồ sơ thiết kế kỹ thuật", taskTitle);
    await addWork("Internal", "Đào tạo nội bộ BIM", trainingTitle);
    await addWork("Internal", "Kế hoạch phòng Thiết kế", ownTitle, true);

    const column = (name: string) => page.getByRole("region", { name: new RegExp(`^${name} \\(`) });
    const card = (name: string, title = taskTitle) =>
      column(name)
        .getByTestId(/^board-card-WorkTask-/)
        .filter({ hasText: title });
    const openMenu = (from: string, title = taskTitle) =>
      card(from, title)
        .getByRole("button", { name: /^Chuyển cột cho thẻ/ })
        .click();
    const move = async (from: string, target: string, title = taskTitle) => {
      await openMenu(from, title);
      await page.getByRole("menuitem", { name: `Chuyển sang ${target}` }).click();
    };
    const openBoard = async () => {
      // The address the board tab had still opens it.
      await page.goto("/admin/my-work?tab=board");
    };

    // The KTS: Mới -> Đang làm -> Chờ xác nhận, and cannot confirm its own work.
    await loginInBrowserAs(page, TEST_USERS.architect);
    await openBoard();
    await expect(card("Mới")).toHaveCount(1);
    // Work that needs confirmation cannot skip to Xong: the server would always refuse it.
    await openMenu("Mới");
    await expect(page.getByRole("menuitem", { name: "Chuyển sang Đang làm" })).toBeVisible();
    await expect(page.getByRole("menuitem", { name: "Chuyển sang Xong" })).toHaveCount(0);
    await page.keyboard.press("Escape");
    // By keyboard: focus the card's button, open the menu, choose with Enter.
    await card("Mới")
      .getByRole("button", { name: /^Chuyển cột cho thẻ/ })
      .focus();
    await page.keyboard.press("Enter");
    await page.getByRole("menuitem", { name: "Chuyển sang Đang làm" }).focus();
    await page.keyboard.press("Enter");
    await expect(card("Đang làm")).toHaveCount(1);
    await move("Đang làm", "Chờ xác nhận");
    await expect(card("Chờ xác nhận")).toHaveCount(1);
    // Only the approver may close work in Chờ xác nhận, so the card offers no Xong here.
    await openMenu("Chờ xác nhận");
    await expect(page.getByRole("menuitem", { name: "Chuyển sang Đang làm" })).toBeVisible();
    await expect(page.getByRole("menuitem", { name: "Chuyển sang Xong" })).toHaveCount(0);
    await page.keyboard.press("Escape");
    await expect(card("Xong")).toHaveCount(0);

    // Internal work given to the KTS also waits for the assigner. By drag and drop.
    // Tall enough that dragTo never scrolls mid-drag, which would cancel the drag.
    await page.setViewportSize({ width: 1280, height: 1100 });
    await card("Mới", trainingTitle).dragTo(column("Đang làm"));
    await expect(card("Đang làm", trainingTitle)).toHaveCount(1);
    await card("Đang làm", trainingTitle).dragTo(column("Chờ xác nhận"));
    await expect(card("Chờ xác nhận", trainingTitle)).toHaveCount(1);

    // The Trưởng bộ phận who gave the tasks confirms them.
    await page.context().clearCookies();
    await loginInBrowserAs(page, TEST_USERS.designLead);
    await openBoard();
    await expect(card("Chờ xác nhận")).toHaveCount(1);
    const confirmDone = async (from: string, title = taskTitle) => {
      await move(from, "Xong", title);
      await page.getByRole("alertdialog").getByRole("button", { name: "Xác nhận" }).click();
    };
    // Return needs a reason; the card goes back to Đang làm.
    await openMenu("Chờ xác nhận");
    await page.getByRole("menuitem", { name: "Trả lại" }).click();
    const returnDialog = page.getByRole("dialog", { name: "Trả lại đầu việc" });
    await expect(returnDialog.getByRole("button", { name: "Trả lại" })).toBeDisabled();
    await returnDialog.getByLabel("Lý do trả lại").fill("Bản vẽ thiếu chú thích.");
    await returnDialog.getByRole("button", { name: "Trả lại" }).click();
    await expect(card("Đang làm")).toHaveCount(1);
    await expect(card("Chờ xác nhận")).toHaveCount(0);
    // Confirming ends the work, so it asks first.
    await confirmDone("Chờ xác nhận", trainingTitle);
    await expect(card("Xong", trainingTitle)).toHaveCount(1);

    // Their own task skips Chờ xác nhận: completing it is the end.
    await move("Mới", "Đang làm", ownTitle);
    await openMenu("Đang làm", ownTitle);
    await expect(page.getByRole("menuitem", { name: "Chuyển sang Chờ xác nhận" })).toHaveCount(0);
    await page.keyboard.press("Escape");
    await move("Đang làm", "Xong", ownTitle);
    await expect(card("Xong", ownTitle)).toHaveCount(1);
  } finally {
    for (const id of packageIds)
      await hardDeleteBusinessRoot(api, adminHeaders, `/api/work-packages/${id}`);
  }
});
