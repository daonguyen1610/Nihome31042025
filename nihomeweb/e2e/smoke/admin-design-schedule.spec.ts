import { postDesignProject } from "../fixtures/designProjects";
import { expect, test, TEST_USERS } from "../fixtures/auth";
import { createOwnCustomer } from "../fixtures/designProjects";

const uid = () => Math.random().toString(36).slice(2, 8);

const expectOk = async (
  response: { ok: () => boolean; status: () => number; text: () => Promise<string> },
  action: string,
) => {
  const body = await response.text();
  expect(response.ok(), `${action} (${response.status()}): ${body}`).toBeTruthy();
  return body ? (JSON.parse(body) as Record<string, unknown>) : {};
};

test.describe("Detail Design Schedule — assigned Design Lead flow", () => {
  test("assigned Design Lead initializes, creates, updates, and filters schedule tasks", async ({
    page,
    api,
    loginAs,
    loginInBrowserAs,
    baseURL,
  }, testInfo) => {
    test.slow();

    const adminToken = await loginAs(TEST_USERS.superAdmin);
    const adminHeaders = { Authorization: `Bearer ${adminToken}` };
    const usersResponse = await api.get("/api/users?take=200", {
      headers: adminHeaders,
    });
    const users = (await expectOk(usersResponse, "load Design Lead")) as {
      items?: Array<{ id: number; phoneNumber: string; fullName: string }>;
    };
    const designLead = users.items?.find(
      (user) => user.phoneNumber === TEST_USERS.designLead.phoneNumber,
    );
    const architect = users.items?.find(
      (user) => user.phoneNumber === TEST_USERS.architect.phoneNumber,
    );
    const mep = users.items?.find(
      (user) => user.phoneNumber === TEST_USERS.mepEngineer.phoneNumber,
    );
    expect(designLead?.id).toBeGreaterThan(0);
    expect(architect?.id).toBeGreaterThan(0);
    expect(mep?.id).toBeGreaterThan(0);

    const customerId = await createOwnCustomer(api, adminHeaders, "schedule");
    const suffix = uid();
    const projectName = `E2E schedule ${suffix}`;
    const operationalProject = (await expectOk(
      await api.post("/api/operational-projects", {
        headers: adminHeaders,
        data: {
          name: `${projectName} operational`,
          customerId,
          projectManagerUserId: designLead!.id,
          startDate: "2026-04-01",
          endDate: "2026-06-30",
        },
      }),
      "create operational project",
    )) as { id: number };
    const designProject = (await expectOk(
      await postDesignProject(api, {
        headers: adminHeaders,
        data: {
          name: projectName,
          customerId,
          operationalProjectId: operationalProject.id,
          designLeadUserId: designLead!.id,
          startDate: "2026-04-01",
          deadline: "2026-06-30",
        },
      }),
      "create design project",
    )) as { id: number };

    const architectMember = (await expectOk(
      await api.post(`/api/operational-projects/${operationalProject.id}/team/members`, {
        headers: { ...adminHeaders, "Idempotency-Key": `e2e-schedule-architect-${suffix}` },
        data: {
          designProjectId: designProject.id,
          userId: architect!.id,
          position: "Kiến trúc sư chủ trì phương án",
          startedAt: "2026-04-01T00:00:00Z",
          roles: [{ roleCode: "Architect", scope: "Discipline", scopeValue: "architecture" }],
        },
      }),
      "add architect member",
    )) as { id: number };

    const ccMember = (await expectOk(
      await api.post(`/api/operational-projects/${operationalProject.id}/team/members`, {
        headers: { ...adminHeaders, "Idempotency-Key": `e2e-schedule-cc-${suffix}` },
        data: {
          designProjectId: designProject.id,
          userId: mep!.id,
          position: "NICON – MEP coordination reviewer",
          startedAt: "2026-04-01T00:00:00Z",
          roles: [{ roleCode: "MepEngineer", scope: "Module", scopeValue: "Design" }],
        },
      }),
      "add MEP follower",
    )) as { id: number; rowVersion: string };

    const inactiveCcUser = (await expectOk(
      await api.post("/api/users", {
        headers: { ...adminHeaders, "Idempotency-Key": `e2e-schedule-user-${suffix}` },
        data: {
          phoneNumber: `09${Date.now().toString().slice(-8)}`,
          fullName: `NICON MEP coordinator ${suffix}`,
          email: `nicon-cc-${suffix}@example.com`,
          password: "Demo@123!",
          role: "MEP_ENGINEER",
        },
      }),
      "create isolated CC account",
    )) as { id: number; fullName: string };
    const inactiveCcMember = (await expectOk(
      await api.post(`/api/operational-projects/${operationalProject.id}/team/members`, {
        headers: { ...adminHeaders, "Idempotency-Key": `e2e-schedule-account-cc-${suffix}` },
        data: {
          designProjectId: designProject.id,
          userId: inactiveCcUser.id,
          position: "NICON – MEP coordination reviewer",
          startedAt: "2026-04-01T00:00:00Z",
          roles: [{ roleCode: "MepEngineer", scope: "Module", scopeValue: "Design" }],
        },
      }),
      "add isolated CC member",
    )) as { id: number };

    const designLeadToken = await loginAs(TEST_USERS.designLead);
    const designLeadHeaders = {
      Authorization: `Bearer ${designLeadToken}`,
      "Idempotency-Key": `e2e-schedule-init-${suffix}`,
    };
    const initialized = await api.post(
      `/api/operational-projects/${operationalProject.id}/design-schedule/initialize`,
      {
        headers: designLeadHeaders,
        data: {
          designProjectId: designProject.id,
          phases: [
            { code: "Concept", weight: 34 },
            { code: "BasicDesign", weight: 33 },
            { code: "ShopDrawing", weight: 33 },
          ],
        },
      },
    );
    expect(
      initialized.ok(),
      `Design Lead initialize (${initialized.status()}): ${await initialized.text()}`,
    ).toBeTruthy();

    await loginInBrowserAs(page, TEST_USERS.designLead);
    await page.goto(`${baseURL}/admin/design-projects/${designProject.id}`, {
      waitUntil: "networkidle",
    });
    await page.evaluate(() => document.querySelector('[aria-label*="Notifications ("]')?.remove());

    const tabs = page
      .getByRole("tablist")
      .filter({ has: page.getByRole("tab", { name: /^(Tổng quan|Overview)$/ }) })
      .getByRole("tab");
    await expect(tabs.nth(1)).toHaveText(/^(Lập kế hoạch công việc|Plan work)$/);
    await tabs.nth(1).click();
    await expect(page).toHaveURL(/\?tab=schedule$/);
    const schedule = page.getByTestId("design-schedule-tab");
    await expect(schedule).toBeVisible();
    const createTaskButton = page
      .getByRole("button", { name: /Thêm công việc hoặc mốc|Add task or milestone/i })
      .first();
    await expect(createTaskButton).toBeVisible();

    await createTaskButton.click();
    const dialog = page.getByRole("dialog").filter({ has: page.locator("#schedule-task-code") });
    await expect(dialog).toBeVisible();
    // An empty save points at the field to fix (the code is optional and numbered automatically).
    await dialog.getByRole("button", { name: /^(Thêm công việc|Add task)$/i }).click();
    await expect(dialog.locator("#schedule-task-name")).toBeFocused();
    await expect(dialog.locator("#schedule-task-name")).toHaveAttribute("aria-invalid", "true");
    await expect(dialog.locator("#schedule-task-code")).not.toHaveAttribute("aria-invalid", "true");
    // The first task of an empty phase is offered the whole phase weight.
    await expect(dialog.locator("#task-weight")).toHaveValue("100");
    await dialog.locator("#schedule-task-code").fill(`ARC-${suffix}`);
    await dialog.locator("#schedule-task-name").fill(`Architecture coordination ${suffix}`);

    const cc = dialog.getByTestId("people-checklist");
    await cc
      .locator("label")
      .filter({ hasText: architect!.fullName })
      .getByRole("checkbox")
      .check();
    await cc
      .locator("label")
      .filter({ hasText: designLead!.fullName })
      .getByRole("checkbox")
      .check();
    await expect(cc.getByRole("button", { name: /^(Bỏ chọn|Deselect):/ })).toHaveCount(2);

    const selectTriggers = dialog.locator('button[role="combobox"]');
    await selectTriggers.nth(4).click();
    await page.getByRole("option", { name: /^Thiết kế$|^Design$/i }).click();
    await selectTriggers.nth(5).click();
    await page.getByRole("option", { name: /^Kiến trúc$|^Architecture$/i }).click();
    await selectTriggers.nth(6).click();
    await page
      .getByRole("option", { name: /Kiến trúc sư chủ trì phương án|Architecture lead/i })
      .click();
    await selectTriggers.nth(7).click();
    await page
      .locator('[data-people-picker="true"][data-state="open"]')
      .getByRole("option", { name: designLead!.fullName })
      .click();
    await expect(cc.getByRole("button", { name: /^(Bỏ chọn|Deselect):/ })).toHaveCount(0);
    await cc.locator("label").filter({ hasText: mep!.fullName }).getByRole("checkbox").check();
    await cc
      .locator("label")
      .filter({ hasText: inactiveCcUser.fullName })
      .getByRole("checkbox")
      .check();
    await dialog.locator("#task-planned-start").fill("2026-04-01");
    await dialog.locator("#task-planned-end").fill("2026-04-15");
    await dialog.getByRole("button", { name: /^(Thêm công việc|Add task)$/i }).click();

    await expect(dialog).toBeHidden();
    const tasksSection = schedule
      .getByRole("heading", { name: /Danh sách công việc và mốc|Tasks and milestones/i })
      .locator("xpath=ancestor::section[1]");
    const taskRow = tasksSection
      .locator("article")
      .filter({ hasText: `Architecture coordination ${suffix}` });
    await expect(taskRow).toBeVisible();
    await taskRow.getByRole("button", { name: /Sửa công việc|Edit task/i }).click();

    await expect(dialog).toBeVisible();
    await dialog.locator("#task-actual-start").fill("2026-04-02");
    await dialog.locator("#task-progress").fill("25");
    await dialog.locator("#task-status").click();
    await page.getByRole("option", { name: /Đang thực hiện|In progress/i }).click();
    await dialog.getByRole("button", { name: /Lưu|Save/i }).click();

    await expect(dialog).toBeHidden();
    await expect(taskRow).toContainText(/25%\s*[\/·]\s*100%/);
    await expect(taskRow).toContainText(/Đang thực hiện|In progress/i);

    const filters = schedule.locator("section").filter({ hasText: /Bộ lọc|Filters/i });
    await filters.locator('button[role="combobox"]').nth(5).click();
    await page.getByRole("option", { name: /Hoàn thành|Completed/i }).click();
    await expect(schedule.getByText(/Không có công việc nào khớp|No tasks match/i)).toBeVisible();
    await filters.getByRole("button", { name: /Xóa bộ lọc|Clear filters/i }).click();
    await expect(taskRow).toBeVisible();

    await filters.locator('button[role="combobox"]').nth(3).click();
    await page.getByRole("option", { name: /^MEP$/i }).click();
    await expect(schedule.getByText(/Không có công việc nào khớp|No tasks match/i)).toBeVisible();
    await filters.getByRole("button", { name: /Xóa bộ lọc|Clear filters/i }).click();
    await expect(taskRow).toBeVisible();

    await taskRow.getByRole("button", { name: /Sửa công việc|Edit task/i }).click();
    await expect(dialog).toBeVisible();
    const currentScheduleResponse = await api.get(
      `/api/operational-projects/${operationalProject.id}/design-schedule?pageSize=100`,
      { headers: { Authorization: `Bearer ${designLeadToken}` } },
    );
    const currentSchedule = (await expectOk(currentScheduleResponse, "load current schedule")) as {
      tasks: {
        items: Array<{
          id: number;
          code: string;
          name: string;
          departmentCode: string;
          assigneeMemberId: number;
          approverMemberId: number;
          isMilestone: boolean;
          plannedStart: string;
          plannedEnd: string;
          actualStart?: string | null;
          actualEnd?: string | null;
          status: string;
          progressPercent: number;
          weight: number;
          predecessorTaskIds: number[];
          ccMemberIds: number[];
          rowVersion: string;
        }>;
      };
    };
    const currentTask = currentSchedule.tasks.items.find((item) => item.code === `ARC-${suffix}`);
    expect(currentTask?.id).toBeGreaterThan(0);
    expect([...currentTask!.ccMemberIds].sort((a, b) => a - b)).toEqual(
      [ccMember.id, inactiveCcMember.id].sort((a, b) => a - b),
    );
    const competingName = `Competing update ${suffix}`;
    const competingUpdate = await api.put(
      `/api/operational-projects/${operationalProject.id}/design-schedule/tasks/${currentTask!.id}`,
      {
        data: {
          code: currentTask!.code,
          name: competingName,
          departmentCode: currentTask!.departmentCode,
          assigneeMemberId: currentTask!.assigneeMemberId,
          approverMemberId: currentTask!.approverMemberId,
          isMilestone: currentTask!.isMilestone,
          plannedStart: currentTask!.plannedStart.slice(0, 10),
          plannedEnd: currentTask!.plannedEnd.slice(0, 10),
          actualStart: currentTask!.actualStart?.slice(0, 10) ?? null,
          actualEnd: currentTask!.actualEnd?.slice(0, 10) ?? null,
          status: currentTask!.status,
          progressPercent: currentTask!.progressPercent,
          weight: currentTask!.weight,
          predecessorTaskIds: currentTask!.predecessorTaskIds,
          ccMemberIds: currentTask!.ccMemberIds,
          isCritical: false,
          rowVersion: currentTask!.rowVersion,
        },
        headers: {
          Authorization: `Bearer ${designLeadToken}`,
          "Idempotency-Key": `e2e-schedule-competing-${suffix}`,
          "If-Match": `"${currentTask!.rowVersion}"`,
        },
      },
    );
    expect(
      competingUpdate.ok(),
      `competing update (${competingUpdate.status()}): ${await competingUpdate.text()}`,
    ).toBeTruthy();
    await dialog.locator("#schedule-task-name").fill(`Stale edit ${suffix}`);
    const staleSave = page.waitForResponse(
      (response) =>
        response.request().method() === "PUT" &&
        response.url().includes(`/design-schedule/tasks/${currentTask!.id}`),
    );
    await dialog.getByRole("button", { name: /Lưu|Save/i }).click();
    expect((await staleSave).status()).toBe(409);
    await expect(dialog.getByRole("alert")).toContainText(
      /người khác cập nhật|Someone else updated/i,
    );
    await dialog
      .getByRole("button", { name: /Tải lại dữ liệu mới nhất|Reload latest data/i })
      .click();
    await expect(dialog.locator("#schedule-task-name")).toHaveValue(competingName);
    await expect(dialog.getByRole("alert")).toContainText(
      /Đã tải (?:toàn bộ dữ liệu|phiên bản) mới nhất|latest server values are loaded/i,
    );
    await page.keyboard.press("Escape");
    await expect(dialog).toBeHidden();

    const ended = await api.put(
      `/api/operational-projects/${operationalProject.id}/team/members/${ccMember.id}`,
      {
        headers: { ...adminHeaders, "Idempotency-Key": `e2e-schedule-end-cc-${suffix}` },
        data: {
          designProjectId: designProject.id,
          userId: mep!.id,
          position: "NICON – MEP coordination reviewer",
          startedAt: "2026-04-01T00:00:00Z",
          endedAt: new Date().toISOString(),
          roles: [{ roleCode: "MepEngineer", scope: "Module", scopeValue: "Design" }],
          rowVersion: ccMember.rowVersion,
        },
      },
    );
    expect((await expectOk(ended, "end saved CC membership")).isActive).toBe(false);
    const deactivated = await api.patch(`/api/users/${inactiveCcUser.id}/toggle-active`, {
      headers: adminHeaders,
    });
    expect((await expectOk(deactivated, "deactivate isolated CC account")).isActive).toBe(false);
    const teamAfterDeactivation = await expectOk(
      await api.get(
        `/api/operational-projects/${operationalProject.id}/team?designProjectId=${designProject.id}`,
        {
          headers: adminHeaders,
        },
      ),
      "read membership and account states separately",
    );
    expect(
      teamAfterDeactivation.members.find(
        (member: { id: number }) => member.id === inactiveCcMember.id,
      ),
    ).toMatchObject({ isActive: true, isUserActive: false, endedAt: null });
    await page.reload({ waitUntil: "networkidle" });
    const historicalRow = schedule.locator("article").filter({ hasText: competingName });
    await historicalRow.getByRole("button", { name: /Sửa công việc|Edit task/i }).click();
    const historicalCc = dialog.getByTestId("people-checklist");
    const removeHistoricalCc = historicalCc.getByRole("button").filter({ hasText: mep!.fullName });
    await expect(removeHistoricalCc).toBeVisible();
    await expect(removeHistoricalCc).toContainText(/Không còn hoạt động|Inactive/i);
    await expect(historicalCc).toContainText(
      /Chưa có nhân sự đang hoạt động|No active people are eligible/i,
    );
    // Layout bounds are only meaningful once the open zoom/slide animation finishes;
    // mid-animation the dialog is still translated and scaled.
    await dialog.evaluate((element) =>
      Promise.all(element.getAnimations().map((animation) => animation.finished)),
    );
    for (const width of [390, 768, 1440]) {
      await page.setViewportSize({ width, height: 900 });
      const bounds = await dialog.boundingBox();
      expect(bounds).not.toBeNull();
      expect(bounds!.x).toBeGreaterThanOrEqual(0);
      expect(bounds!.x + bounds!.width).toBeLessThanOrEqual(width);
      const contentWidth = await dialog.evaluate((element) => ({
        scroll: element.scrollWidth,
        client: element.clientWidth,
      }));
      if (contentWidth.scroll > contentWidth.client) {
        const grids = await dialog.evaluate((element) =>
          Array.from(element.querySelectorAll<HTMLElement>("*"))
            .filter((node) => getComputedStyle(node).display === "grid")
            .map((node) => ({
              classes: node.className,
              width: node.getBoundingClientRect().width,
              columns: getComputedStyle(node).gridTemplateColumns,
              minWidth: getComputedStyle(node).minWidth,
            })),
        );
        await testInfo.attach(`grid-layout-${width}`, {
          body: JSON.stringify(grids, null, 2),
          contentType: "application/json",
        });
      }
      expect(contentWidth.scroll).toBeLessThanOrEqual(contentWidth.client);
      await removeHistoricalCc.scrollIntoViewIfNeeded();
      await page.screenshot({ path: testInfo.outputPath(`inactive-cc-${width}.png`) });
    }
    await page.setViewportSize({ width: 1280, height: 720 });
    await expect(
      historicalCc.locator("label").filter({ hasText: mep!.fullName }).getByRole("checkbox"),
    ).toHaveCount(0);
    await removeHistoricalCc.click();
    await expect(removeHistoricalCc).toHaveCount(0);
    const removeDeactivatedCc = historicalCc
      .getByRole("button")
      .filter({ hasText: inactiveCcUser.fullName });
    await expect(removeDeactivatedCc).toContainText(/Không còn hoạt động|Inactive/i);
    await expect(
      historicalCc
        .locator("label")
        .filter({ hasText: inactiveCcUser.fullName })
        .getByRole("checkbox"),
    ).toHaveCount(0);
    await removeDeactivatedCc.click();
    await expect(removeDeactivatedCc).toHaveCount(0);
    await dialog.locator("#schedule-task-name").fill(`Recovered CC ${suffix}`);
    await dialog.getByRole("button", { name: /Lưu|Save/i }).click();
    await expect(dialog).toBeHidden();
    await expect(
      tasksSection.locator("article").filter({ hasText: `Recovered CC ${suffix}` }),
    ).toBeVisible();

    await page.setViewportSize({ width: 390, height: 844 });
    await expect(schedule).toBeVisible();
    await expect
      .poll(() =>
        page.evaluate(
          () => document.documentElement.scrollWidth <= document.documentElement.clientWidth,
        ),
      )
      .toBe(true);
    expect(architectMember.id).toBeGreaterThan(0);

    await page.setViewportSize({ width: 768, height: 1024 });
    await createTaskButton.focus();
    await page.keyboard.press("Enter");
    await expect(dialog).toBeVisible();
    await dialog.locator("#schedule-task-code").focus();
    await page.keyboard.type(`KEY-${suffix}`);
    await expect(dialog.locator("#schedule-task-code")).toHaveValue(`KEY-${suffix}`);
    await page.keyboard.press("Escape");
    await expect(dialog).toBeHidden();
    await expect
      .poll(() =>
        page.evaluate(
          () => document.documentElement.scrollWidth <= document.documentElement.clientWidth,
        ),
      )
      .toBe(true);

    await loginInBrowserAs(page, TEST_USERS.bgd);
    await page.goto(`${baseURL}/admin/design-projects/${designProject.id}?tab=schedule`, {
      waitUntil: "networkidle",
    });
    await page.evaluate(() => document.querySelector('[aria-label*="Notifications ("]')?.remove());
    const readOnlySchedule = page.getByTestId("design-schedule-tab");
    await expect(readOnlySchedule).toBeVisible();
    await expect(readOnlySchedule.getByText(/Chỉ xem|Read only/i).first()).toBeVisible();
    await expect(
      readOnlySchedule.getByRole("button", {
        name: /Thêm công việc hoặc mốc|Add task or milestone/i,
      }),
    ).toHaveCount(0);
    await expect(
      readOnlySchedule.getByRole("button", { name: /Chỉnh sửa giai đoạn|Edit phase/i }),
    ).toHaveCount(0);
    await expect(
      readOnlySchedule.getByRole("button", { name: /Chỉnh sửa công việc|Edit task/i }),
    ).toHaveCount(0);

    await loginInBrowserAs(page, TEST_USERS.accountant);
    await page.goto(`${baseURL}/admin/design-projects/${designProject.id}?tab=schedule`, {
      waitUntil: "networkidle",
    });
    await page.evaluate(() => document.querySelector('[aria-label*="Notifications ("]')?.remove());
    await expect(page.getByRole("heading", { name: "403" })).toBeVisible();
    await expect(page.getByText(/Truy cập bị từ chối|Access denied/i)).toBeVisible();
    await expect(readOnlySchedule).toHaveCount(0);

    await loginInBrowserAs(page, TEST_USERS.bgd);
    await page.goto(`${baseURL}/admin/design-projects/${designProject.id}?tab=schedule`, {
      waitUntil: "networkidle",
    });
    await page.evaluate(() => document.querySelector('[aria-label*="Notifications ("]')?.remove());
    await expect(readOnlySchedule).toBeVisible();

    const languageToggle = page.getByRole("button", { name: "Change language" });
    await languageToggle.focus();
    await page.keyboard.press("Enter");
    await page.getByRole("menuitem", { name: "中文" }).focus();
    await page.keyboard.press("Enter");
    await expect(
      readOnlySchedule.getByRole("heading", { name: "项目任务与截止日期" }),
    ).toBeVisible();
    await expect(readOnlySchedule).not.toContainText("designProjects.schedule.");

    await languageToggle.focus();
    await page.keyboard.press("Enter");
    await page.getByRole("menuitem", { name: "日本語" }).focus();
    await page.keyboard.press("Enter");
    await expect(
      readOnlySchedule.getByRole("heading", { name: "プロジェクトのタスクと期限" }),
    ).toBeVisible();
    await expect(readOnlySchedule).not.toContainText("designProjects.schedule.");
    await expect
      .poll(() =>
        page.evaluate(
          () => document.documentElement.scrollWidth <= document.documentElement.clientWidth,
        ),
      )
      .toBe(true);
  });
});
