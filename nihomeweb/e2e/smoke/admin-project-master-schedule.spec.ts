import { postDesignProject } from "../fixtures/designProjects";
import { approveContractReview, uploadSignedContractScan } from "../fixtures/contracts";
import { actorId, expect, test, TEST_USERS } from "../fixtures/auth";
import { createOwnCustomer } from "../fixtures/designProjects";
import { personOption } from "../fixtures/people";
import { addProjectMember, endAddedProjectMembers } from "../fixtures/seededUsers";
import type { APIRequestContext, APIResponse } from "@playwright/test";

const uid = () => Math.random().toString(36).slice(2, 8);

const expectJson = async <T>(response: APIResponse, action: string): Promise<T> => {
  const body = await response.text();
  expect(response.ok(), `${action} (${response.status()}): ${body}`).toBeTruthy();
  return (body ? JSON.parse(body) : {}) as T;
};

interface SeededUser {
  id: number;
  phoneNumber: string;
  fullName: string;
}

interface ScheduleRevision {
  id: number;
  version: number;
  status: string;
  approverUserId?: number | null;
  rowVersion: string;
  items: Array<{
    nodeId: string;
    wbsCode: string;
    title: string;
    plannedStart: string;
    plannedEnd: string;
  }>;
}

interface ScheduleResponse {
  operationalProjectId: number;
  hasSignedUpstreamContract: boolean;
  publishedRevisionId?: number | null;
  approverOptions: Array<{ userId: number; name: string }>;
  revisions: ScheduleRevision[];
}

const scheduleUrl = (projectId: number) => `/api/operational-projects/${projectId}/master-schedule`;

const login = async (
  api: APIRequestContext,
  user: { phoneNumber: string; password: string },
): Promise<string> => {
  const response = await api.post("/api/auth/login", {
    data: { phoneNumber: user.phoneNumber, password: user.password },
  });
  return (await expectJson<{ accessToken: string }>(response, "login")).accessToken;
};

const loadUsers = async (api: APIRequestContext, headers: Record<string, string>) => {
  const users = await expectJson<{ items: SeededUser[] }>(
    await api.get("/api/users?take=200", { headers }),
    "load users",
  );
  const byPhone = (phone: string) => {
    const found = users.items.find((user) => user.phoneNumber === phone);
    expect(found, `seeded user ${phone}`).toBeTruthy();
    return found!;
  };
  return {
    salesManager: byPhone(TEST_USERS.salesManager.phoneNumber),
    pm: byPhone(TEST_USERS.pm.phoneNumber),
    designLead: byPhone(TEST_USERS.designLead.phoneNumber),
    architect: byPhone(TEST_USERS.architect.phoneNumber),
  };
};

const createOperationalProject = async (
  api: APIRequestContext,
  headers: Record<string, string>,
  customerId: number,
  name: string,
  projectManagerUserId: number,
): Promise<number> => {
  const project = await expectJson<{ id: number }>(
    await api.post("/api/operational-projects", {
      headers,
      data: {
        name,
        customerId,
        projectManagerUserId,
        startDate: "2026-06-01",
        endDate: "2026-12-31",
      },
    }),
    "create operational project",
  );
  return project.id;
};

const saveRevision = async (
  api: APIRequestContext,
  headers: Record<string, string>,
  projectId: number,
  changeReason: string,
  items: unknown[],
): Promise<ScheduleResponse> =>
  expectJson<ScheduleResponse>(
    await api.post(`${scheduleUrl(projectId)}/revisions`, {
      headers: { ...headers, "Idempotency-Key": `schedule-create-${uid()}` },
      data: { changeReason, items },
    }),
    "create schedule revision",
  );

const submitRevision = async (
  api: APIRequestContext,
  headers: Record<string, string>,
  projectId: number,
  revision: ScheduleRevision,
  approverUserId: number,
): Promise<ScheduleResponse> => {
  const preview = await expectJson<{ previewToken: string }>(
    await api.get(
      `${scheduleUrl(projectId)}/revisions/${revision.id}/email-preview?action=Submit&recipientUserId=${approverUserId}`,
      { headers },
    ),
    "preview approval email",
  );
  return expectJson<ScheduleResponse>(
    await api.post(`${scheduleUrl(projectId)}/revisions/${revision.id}/submit`, {
      headers: { ...headers, "Idempotency-Key": `schedule-submit-${uid()}` },
      data: { approverUserId, rowVersion: revision.rowVersion, previewToken: preview.previewToken },
    }),
    "submit schedule revision",
  );
};

const reviewRevision = async (
  api: APIRequestContext,
  headers: Record<string, string>,
  projectId: number,
  revision: ScheduleRevision,
  decision: "Approve" | "Reject",
  comment?: string,
): Promise<ScheduleResponse> => {
  const previewToken =
    decision === "Approve"
      ? (
          await expectJson<{ previewToken: string }>(
            await api.get(
              `${scheduleUrl(projectId)}/revisions/${revision.id}/email-preview?action=Publish`,
              { headers },
            ),
            "preview publication email",
          )
        ).previewToken
      : undefined;
  return expectJson<ScheduleResponse>(
    await api.post(`${scheduleUrl(projectId)}/revisions/${revision.id}/review`, {
      headers: { ...headers, "Idempotency-Key": `schedule-review-${uid()}` },
      data: { decision, comment, rowVersion: revision.rowVersion, previewToken },
    }),
    `review schedule revision ${decision}`,
  );
};

test("meeting draft survives a failed refetch on focus", async ({
  api,
  loginInBrowserAs,
  page,
}) => {
  const headers = { Authorization: `Bearer ${await login(api, TEST_USERS.superAdmin)}` };
  const users = await loadUsers(api, headers);
  const customerId = await createOwnCustomer(api, headers, "meeting-draft");
  const projectId = await createOperationalProject(
    api,
    headers,
    customerId,
    `Họp tuần ${uid()}`,
    users.pm.id,
  );
  await loginInBrowserAs(page, TEST_USERS.pm);
  await page.goto(`/admin/operational-projects/${projectId}?tab=meetings`);
  await page.getByRole("button", { name: "Ghi biên bản", exact: true }).click();
  const title = page.getByRole("dialog", { name: "Ghi biên bản" }).getByLabel("Tiêu đề");
  const draft = "Rà soát tiến độ ép cọc";
  await title.fill(draft);

  await page.route(
    `**/operational-projects/${projectId}/meetings`,
    async (route) => {
      if (route.request().method() !== "GET") return route.fallback();
      await route.fulfill({ status: 500, json: {} });
    },
    { times: 1 },
  );
  await page.evaluate(() => window.dispatchEvent(new Event("visibilitychange")));
  await expect(
    page
      .locator("#project-meetings .erp-surface [role=alert]")
      .getByText("Đã xảy ra lỗi. Vui lòng thử lại sau."),
  ).toBeVisible();
  await expect(title).toHaveValue(draft);
});

test.describe("Master schedule — MoM one-way planning contract", () => {
  test.afterEach(endAddedProjectMembers);
  test("real project email is previewed before approval request is sent", async ({
    api,
    loginInBrowserAs,
    page,
  }) => {
    const adminToken = await login(api, TEST_USERS.superAdmin);
    const adminHeaders = { Authorization: `Bearer ${adminToken}` };
    const users = await loadUsers(api, adminHeaders);
    const customerId = await createOwnCustomer(api, adminHeaders, "schedule-preview");
    const projectId = await createOperationalProject(
      api,
      adminHeaders,
      customerId,
      `Tiến độ xem trước ${uid()}`,
      users.pm.id,
    );
    await saveRevision(api, adminHeaders, projectId, "Khách xác nhận ngày khởi công", [
      {
        nodeId: crypto.randomUUID(),
        wbsCode: "1",
        title: "Khởi công",
        plannedStart: "2026-06-01",
        plannedEnd: "2026-06-02",
        sortOrder: 0,
      },
    ]);
    await loginInBrowserAs(page, TEST_USERS.superAdmin);
    await page.goto(`/admin/operational-projects/${projectId}?tab=schedule`);
    const schedule = page.locator("#project-master-schedule");
    await expect(schedule).toBeVisible();
    await schedule.getByRole("combobox").last().click();
    await page.getByRole("option", { name: users.salesManager.fullName }).click();
    await schedule.getByRole("button", { name: "Gửi duyệt" }).click();
    const dialog = page.getByRole("dialog", { name: "Xem email trước khi gửi" });
    await expect(dialog).toBeVisible();
    await expect(dialog.frameLocator("iframe").locator("body")).toContainText(
      "Khách xác nhận ngày khởi công",
    );
    await expect(dialog).toContainText("Yêu cầu duyệt tiến độ tổng thể");
    await dialog.getByRole("button", { name: "Tiếp tục" }).click();
    await expect(schedule).toContainText("Chờ duyệt");
  });

  test("CRM approves the master schedule, departments stay inside its frame, and a client change notifies them", async ({
    api,
    loginInBrowserAs,
    page,
  }) => {
    test.slow();
    const adminToken = await login(api, TEST_USERS.superAdmin);
    const adminHeaders = { Authorization: `Bearer ${adminToken}` };
    const salesManagerToken = await login(api, TEST_USERS.salesManager);
    const salesManagerHeaders = { Authorization: `Bearer ${salesManagerToken}` };
    const pmToken = await login(api, TEST_USERS.pm);
    const pmHeaders = { Authorization: `Bearer ${pmToken}` };
    const architectToken = await login(api, TEST_USERS.architect);
    const users = await loadUsers(api, adminHeaders);
    const suffix = uid();
    const customerId = await createOwnCustomer(api, adminHeaders, "master-schedule");

    const projectId = await createOperationalProject(
      api,
      adminHeaders,
      customerId,
      `E2E master schedule ${suffix}`,
      users.pm.id,
    );

    // Pre-contract: eligible approvers are CRM Sales Managers, never the project PM.
    // Earlier runs may leave extra Sales Manager accounts in the shared database.
    const initial = await expectJson<ScheduleResponse>(
      await api.get(scheduleUrl(projectId), { headers: adminHeaders }),
      "load empty master schedule",
    );
    expect(initial.hasSignedUpstreamContract).toBe(false);
    const initialApproverIds = initial.approverOptions.map((option) => option.userId);
    expect(initialApproverIds).toContain(users.salesManager.id);
    expect(initialApproverIds).not.toContain(users.pm.id);

    const parentNode = crypto.randomUUID();
    const childNode = crypto.randomUUID();
    const createResponse = await saveRevision(
      api,
      adminHeaders,
      projectId,
      "Khách chốt tiến độ tổng thể",
      [
        {
          nodeId: parentNode,
          wbsCode: "1",
          title: "Phần móng và kết cấu",
          plannedStart: "2026-06-01",
          plannedEnd: "2026-06-30",
          sortOrder: 0,
        },
        {
          nodeId: childNode,
          parentNodeId: parentNode,
          wbsCode: "1.1",
          title: "Ép cọc",
          plannedStart: "2026-06-01",
          plannedEnd: "2026-06-10",
          sortOrder: 1,
        },
      ],
    );
    const revision1 = createResponse.revisions[0];
    expect(revision1.status).toBe("Draft");

    // A child WBS outside its parent's frame is rejected at the source.
    const invalidParent = await api.put(`${scheduleUrl(projectId)}/revisions/${revision1.id}`, {
      headers: { ...adminHeaders, "Idempotency-Key": `schedule-invalid-${suffix}` },
      data: {
        changeReason: "Sai khung",
        items: [
          {
            nodeId: parentNode,
            wbsCode: "1",
            title: "Phần móng và kết cấu",
            plannedStart: "2026-06-01",
            plannedEnd: "2026-06-30",
            sortOrder: 0,
          },
          {
            nodeId: childNode,
            parentNodeId: parentNode,
            wbsCode: "1.1",
            title: "Ép cọc",
            plannedStart: "2026-06-11",
            plannedEnd: "2026-07-01",
            sortOrder: 1,
          },
        ],
      },
    });
    expect(invalidParent.status()).toBe(400);
    expect(await invalidParent.text()).toContain("khung của hạng mục cha");

    const submitted = await submitRevision(
      api,
      adminHeaders,
      projectId,
      revision1,
      users.salesManager.id,
    );
    const pending = submitted.revisions.find((revision) => revision.id === revision1.id)!;
    expect(pending.status).toBe("PendingApproval");
    expect(pending.approverUserId).toBe(users.salesManager.id);

    // Only the assigned approver may decide — not the PM, not an administrator.
    const pmReview = await api.post(`${scheduleUrl(projectId)}/revisions/${revision1.id}/review`, {
      headers: { ...pmHeaders, "Idempotency-Key": `schedule-wrong-${suffix}` },
      data: { decision: "Approve", rowVersion: pending.rowVersion },
    });
    expect(pmReview.status()).toBe(403);
    expect(await pmReview.text()).toContain("Chỉ người duyệt được chỉ định");

    const adminReview = await api.post(
      `${scheduleUrl(projectId)}/revisions/${revision1.id}/review`,
      {
        headers: { ...adminHeaders, "Idempotency-Key": `schedule-admin-wrong-${suffix}` },
        data: { decision: "Approve", rowVersion: pending.rowVersion },
      },
    );
    expect(adminReview.status()).toBe(403);

    // The CRM department head may hand the review to another eligible watcher
    // while the revision is pending.
    const secondReviewerPhone = `09${Date.now().toString().slice(-8)}`;
    // NICON N-05: the head of Kinh doanh is DEPT_HEAD with the CRM department.
    const crmDepartmentId = (
      (await (await api.get("/api/admin/rbac/role-groups", { headers: adminHeaders })).json()) as {
        id: number;
        code: string;
      }[]
    ).find((group) => group.code === "CRM")!.id;

    const secondReviewer = await expectJson<{ id: number }>(
      await api.post("/api/users", {
        headers: { ...adminHeaders, "Idempotency-Key": `schedule-reviewer-${suffix}` },
        data: {
          phoneNumber: secondReviewerPhone,
          fullName: `Trưởng phòng Kinh doanh ${suffix}`,
          email: `schedule-reviewer-${suffix}@nihome.test`,
          password: "Demo@123!",
          role: "DEPT_HEAD",
          departmentId: crmDepartmentId,
        },
      }),
      "create second CRM manager",
    );
    const secondReviewerToken = await login(api, {
      phoneNumber: secondReviewerPhone,
      password: "Demo@123!",
    });
    const reassigned = await submitRevision(
      api,
      adminHeaders,
      projectId,
      pending,
      secondReviewer.id,
    );
    const pendingReassigned = reassigned.revisions.find(
      (revision) => revision.id === revision1.id,
    )!;
    expect(pendingReassigned.status).toBe("PendingApproval");
    expect(pendingReassigned.approverUserId).toBe(secondReviewer.id);

    const previousApproverReview = await api.post(
      `${scheduleUrl(projectId)}/revisions/${revision1.id}/review`,
      {
        headers: { ...salesManagerHeaders, "Idempotency-Key": `schedule-previous-${suffix}` },
        data: { decision: "Approve", rowVersion: pendingReassigned.rowVersion },
      },
    );
    expect(previousApproverReview.status()).toBe(403);

    const published = await reviewRevision(
      api,
      { Authorization: `Bearer ${secondReviewerToken}` },
      projectId,
      pendingReassigned,
      "Approve",
      "Tiến độ tổng thể phù hợp hợp đồng.",
    );
    expect(published.revisions.find((revision) => revision.id === revision1.id)!.status).toBe(
      "Published",
    );
    expect(published.publishedRevisionId).toBe(revision1.id);

    // Design and construction work must now reference a published node and
    // remain inside its dates.
    const designProject = await expectJson<{ id: number }>(
      await postDesignProject(api, {
        headers: adminHeaders,
        data: {
          name: `E2E master schedule design ${suffix}`,
          customerId,
          operationalProjectId: projectId,
          projectManagerUserId: users.designLead.id,
          designLeadUserId: users.designLead.id,
          startDate: "2026-06-01",
          deadline: "2026-06-30",
        },
      }),
      "create design project",
    );

    let team = await expectJson<{ members: Array<{ id: number; userId: number }> }>(
      await api.get(
        `/api/operational-projects/${projectId}/team?designProjectId=${designProject.id}`,
        { headers: adminHeaders },
      ),
      "load project team",
    );
    let architectMember = team.members.find((member) => member.userId === users.architect.id);
    if (!architectMember) {
      await expectJson(
        await api.post(`/api/operational-projects/${projectId}/team/members`, {
          headers: { ...adminHeaders, "Idempotency-Key": `schedule-architect-${suffix}` },
          data: {
            designProjectId: designProject.id,
            userId: users.architect.id,
            position: "Kiến trúc sư triển khai hồ sơ",
            startedAt: "2026-06-01T00:00:00Z",
            roles: [{ roleCode: "Architect", scope: "Discipline", scopeValue: "architecture" }],
          },
        }),
        "add architect to the project team",
      );
      team = await expectJson(
        await api.get(
          `/api/operational-projects/${projectId}/team?designProjectId=${designProject.id}`,
          { headers: adminHeaders },
        ),
        "reload project team",
      );
      architectMember = team.members.find((member) => member.userId === users.architect.id)!;
    }
    const leadMember = team.members.find((member) => member.userId === users.designLead.id);
    expect(leadMember, "Design Lead project member").toBeTruthy();

    const schedule = await expectJson<{ phases: Array<{ id: number; code: string }> }>(
      await api.post(`/api/operational-projects/${projectId}/design-schedule/initialize`, {
        headers: { ...adminHeaders, "Idempotency-Key": `schedule-phases-${suffix}` },
        data: {
          designProjectId: designProject.id,
          phases: [
            { code: "Concept", weight: 34 },
            { code: "BasicDesign", weight: 33 },
            { code: "ShopDrawing", weight: 33 },
          ],
        },
      }),
      "initialize design schedule",
    );
    const phaseId = schedule.phases[0].id;
    const designTask = (overrides: Record<string, unknown>) =>
      api.post(`/api/operational-projects/${projectId}/design-schedule/phases/${phaseId}/tasks`, {
        headers: { ...adminHeaders, "Idempotency-Key": `schedule-design-${uid()}` },
        data: {
          code: `MS-${uid()}`,
          name: "Triển khai hồ sơ theo tiến độ tổng thể",
          departmentCode: "design",
          assigneeMemberId: architectMember!.id,
          approverMemberId: leadMember!.id,
          isMilestone: false,
          status: "NotStarted",
          progressPercent: 0,
          weight: 1,
          isCritical: true,
          predecessorTaskIds: [],
          ccMemberIds: [],
          ...overrides,
        },
      });

    const missingNode = await designTask({
      plannedStart: "2026-06-02",
      plannedEnd: "2026-06-05",
    });
    expect(missingNode.status()).toBe(400);
    expect(await missingNode.text()).toContain("Cần liên kết đầu việc");

    const insideFrame = await designTask({
      projectScheduleNodeId: childNode,
      plannedStart: "2026-06-02",
      plannedEnd: "2026-06-05",
    });
    expect(insideFrame.ok(), await insideFrame.text()).toBeTruthy();
    const otherDesignTaskTitle = "Kiểm tra mặt bằng bố trí cọc";
    const otherDesignTask = await designTask({
      name: otherDesignTaskTitle,
      projectScheduleNodeId: childNode,
      plannedStart: "2026-06-03",
      plannedEnd: "2026-06-04",
    });
    expect(otherDesignTask.ok(), await otherDesignTask.text()).toBeTruthy();

    const outsideFrame = await designTask({
      projectScheduleNodeId: childNode,
      plannedStart: "2026-06-08",
      plannedEnd: "2026-06-15",
    });
    // A design task may end after its item only with a written reason.
    expect(outsideFrame.status()).toBe(400);
    expect(await outsideFrame.json()).toMatchObject({
      code: "SCHEDULE_OVERRUN_REASON_REQUIRED",
      params: { wbsCode: "1.1", daysOver: 5 },
    });

    const constructionInside = await api.post("/api/construction-tasks", {
      headers: adminHeaders,
      data: {
        designProjectId: designProject.id,
        name: "Thi công ép cọc theo WBS 1.1",
        plannedStart: "2026-06-02",
        plannedEnd: "2026-06-06",
        ownerUserId: users.pm.id,
        projectScheduleNodeId: childNode,
      },
    });
    expect(constructionInside.ok(), await constructionInside.text()).toBeTruthy();

    const constructionOutside = await api.post("/api/construction-tasks", {
      headers: adminHeaders,
      data: {
        designProjectId: designProject.id,
        name: "Thi công vượt khung WBS 1.1",
        plannedStart: "2026-06-06",
        plannedEnd: "2026-06-14",
        ownerUserId: users.pm.id,
        projectScheduleNodeId: childNode,
      },
    });
    expect(constructionOutside.status()).toBe(400);
    expect(await constructionOutside.text()).toContain(
      "Ngày thi công phải nằm trong khung WBS 1.1",
    );

    // The client changes the requirement: a new revision updates the original
    // schedule and the linked departments are notified with the delta.
    const change = await saveRevision(
      api,
      adminHeaders,
      projectId,
      "Khách dời mốc ép cọc thêm 2 ngày",
      [
        {
          nodeId: parentNode,
          wbsCode: "1",
          title: "Phần móng và kết cấu",
          plannedStart: "2026-06-01",
          plannedEnd: "2026-06-30",
          sortOrder: 0,
        },
        {
          nodeId: childNode,
          parentNodeId: parentNode,
          wbsCode: "1.1",
          title: "Ép cọc",
          plannedStart: "2026-06-01",
          plannedEnd: "2026-06-12",
          sortOrder: 1,
        },
      ],
    );
    const revision2 = change.revisions.find((revision) => revision.version === 2)!;
    expect(revision2.status).toBe("Draft");
    expect(revision2.changeReason).toContain("Khách dời mốc");

    const submitted2 = await submitRevision(
      api,
      adminHeaders,
      projectId,
      revision2,
      users.salesManager.id,
    );
    const pending2 = submitted2.revisions.find((revision) => revision.id === revision2.id)!;
    expect(pending2.status).toBe("PendingApproval");

    await loginInBrowserAs(page, TEST_USERS.salesManager);
    await page.goto(`/admin/operational-projects/${projectId}?tab=schedule`);
    await page
      .locator("#project-master-schedule")
      .getByRole("button", {
        name: "Duyệt và phát hành",
      })
      .click();
    const publishPreview = page.getByRole("dialog", { name: "Xem email trước khi gửi" });
    await expect(publishPreview).toBeVisible();
    await expect(publishPreview.frameLocator("iframe").locator("body")).toContainText("2026-06-12");
    await publishPreview.getByRole("button", { name: "Tiếp tục" }).click();
    await expect(page.locator("#project-master-schedule")).toContainText("Đã phát hành");
    // The older published revision stays selectable as history but is marked so
    // departments can tell it apart from the frame now in force.
    const revisionSelect = page.locator("#project-master-schedule").getByRole("combobox").first();
    await expect(revisionSelect).toContainText(`v${revision2.version}`);
    await revisionSelect.click();
    await expect(
      page.getByRole("option", {
        name: `v${revision1.version} · Đã phát hành · bản cũ`,
      }),
    ).toBeVisible();
    await page.keyboard.press("Escape");
    const published2 = await expectJson<ScheduleResponse>(
      await api.get(scheduleUrl(projectId), { headers: adminHeaders }),
      "load published schedule after browser review",
    );
    expect(published2.revisions.find((revision) => revision.id === revision2.id)!.status).toBe(
      "Published",
    );
    expect(published2.publishedRevisionId).toBe(revision2.id);
    expect(published2.revisions.find((revision) => revision.id === revision1.id)!.status).toBe(
      "Published",
    );

    // The updated frame constrains new work immediately.
    const staleFrame = await designTask({
      projectScheduleNodeId: childNode,
      plannedStart: "2026-06-08",
      plannedEnd: "2026-06-14",
    });
    expect(staleFrame.status()).toBe(400);
    expect(await staleFrame.json()).toMatchObject({ params: { itemEnd: "2026-06-12" } });

    const notifications = await expectJson<Array<{ templateCode?: string; body?: string }>>(
      await api.get("/api/notifications?take=50", {
        headers: { Authorization: `Bearer ${architectToken}` },
      }),
      "load design assignee notifications",
    );
    const scheduleNotifications = notifications.filter(
      (notification) => notification.templateCode === "project.schedule.published",
    );
    expect(scheduleNotifications.length).toBeGreaterThan(0);
    expect(scheduleNotifications[0].body).toContain("2026-06-12");
    expect(scheduleNotifications[0].body).toContain("2026-06-10");
    expect(scheduleNotifications[0].body).toContain("→");

    const draft = await saveRevision(
      api,
      salesManagerHeaders,
      projectId,
      "Khách đang xem lại kế hoạch",
      [
        {
          nodeId: childNode,
          wbsCode: "1",
          title: "Ép cọc theo kế hoạch nháp",
          plannedStart: "2026-06-01",
          plannedEnd: "2026-06-12",
          sortOrder: 0,
        },
      ],
    );
    const revision3 = draft.revisions.find((revision) => revision.status === "Draft")!;
    expect(revision3.version).toBeGreaterThan(revision2.version);

    await loginInBrowserAs(page, TEST_USERS.pm);
    const schedulePath = `/admin/operational-projects/${projectId}?tab=schedule&view=progress`;
    await page.goto(schedulePath);
    await expect(revisionSelect).toContainText(`v${revision2.version}`);
    const scheduleCard = page.locator("#project-master-schedule");
    const openLinkedWork = scheduleCard.getByRole("button", { name: "3 công việc · 1.1" });
    // A panel in the list view, a row group under the item in the Gantt view.
    const linkedWorkName = { name: "Công việc của hạng mục 1.1" };
    const linkedWork = scheduleCard
      .getByRole("region", linkedWorkName)
      .or(scheduleCard.getByRole("rowgroup", linkedWorkName));
    const constructionTaskTitle = "Thi công ép cọc theo WBS 1.1";
    await page.route(
      `**${scheduleUrl(projectId)}/progress/*/items/*/work`,
      (route) => route.fulfill({ status: 503 }),
      { times: 1 },
    );
    await openLinkedWork.click();
    await linkedWork.getByRole("button", { name: "Thử lại" }).click();
    await linkedWork.getByRole("link", { name: constructionTaskTitle }).click();
    await expect(
      page.getByRole("dialog", { name: new RegExp(constructionTaskTitle) }),
    ).toBeVisible();

    await loginInBrowserAs(page, TEST_USERS.salesManager);
    const pickRevision = async (version: number) => {
      await revisionSelect.click();
      await page.getByRole("option", { name: new RegExp(`^v${version} ·`) }).click();
    };
    const progressFilters = page.getByRole("group", { name: "Lọc hạng mục" });
    const progressViews = page.getByRole("group", { name: "Kiểu xem" });
    const allRows = progressFilters.getByRole("button", { name: /^Tất cả/ });
    const unlinkedRows = progressFilters.getByRole("button", { name: /^Chưa liên kết/ });
    const scheduleRows = scheduleCard.getByTestId("master-schedule-rows");
    const currentWbs = scheduleRows.getByText(/Ép cọc$/);

    for (const width of [1280, 390]) {
      await page.setViewportSize({ width, height: 900 });
      if (width === 390) {
        await page.route(
          `**${schedulePath}`,
          async (route) => {
            const response = await route.fetch();
            await route.fulfill({
              response,
              headers: { ...response.headers(), "Permissions-Policy": "fullscreen=()" },
            });
          },
          { times: 1 },
        );
      }
      await page.goto(schedulePath);
      await expect(revisionSelect).toContainText(`v${revision2.version}`);
      const view = progressViews.getByRole("button", {
        name: width === 390 ? "Danh sách" : "Gantt",
      });
      await expect(view).toHaveAttribute("aria-pressed", "true");
      const plans = scheduleRows.getByRole("table", { name: "Kế hoạch con" });
      const construction = plans.getByRole("button", { name: "Thi công", exact: true });
      await construction.click();
      await expect(page).toHaveURL(/subPlan=construction/);
      await expect(construction).toHaveAttribute("aria-pressed", "true");
      await expect(currentWbs).toBeVisible();
      await scheduleRows.getByRole("button", { name: "Xem tất cả kế hoạch" }).click();
      await expect(page).not.toHaveURL(/subPlan=/);
      await expect(currentWbs).toBeVisible();
      const from = scheduleRows.getByLabel("Từ ngày");
      const to = scheduleRows.getByLabel("Đến ngày");
      await from.fill("2026-06-12");
      await to.fill("2026-06-18");
      await expect(scheduleRows.getByText("7 ngày", { exact: true })).toBeVisible();
      const expand = scheduleRows.getByRole("button", { name: "Toàn màn hình" });
      const restore = scheduleRows.getByRole("button", { name: "Thu nhỏ", exact: true });
      await expand.click();
      await expect(restore).toBeVisible();
      if (width === 390) {
        expect(await page.evaluate(() => document.fullscreenEnabled)).toBe(false);
        await expect
          .poll(() => revisionSelect.evaluate((el) => !!el.closest("[inert]")))
          .toBe(true);
        await restore.focus();
        await page.keyboard.press("Shift+Tab");
        await expect(scheduleRows.getByRole("button", { name: "Thu gọn tất cả" })).toBeFocused();
        await page.keyboard.press("Tab");
        await expect(restore).toBeFocused();
      }
      await expect
        .poll(() =>
          scheduleRows.evaluate(
            (el) => el.clientWidth === window.innerWidth && el.clientHeight === window.innerHeight,
          ),
        )
        .toBe(true);
      await expect(view).toHaveAttribute("aria-pressed", "true");
      await page.keyboard.press("Escape");
      await expect(expand).toBeVisible();
      await expect(expand).toBeFocused();
      expect(await revisionSelect.evaluate((el) => !!el.closest("[inert]"))).toBe(false);
      await expect(from).toHaveValue("2026-06-12");
      await expect(currentWbs).toBeVisible();
      if (width === 1280) {
        await expect(scheduleRows.getByTestId("schedule-days").locator("> div")).toHaveCount(7);
        await scheduleRows.getByTestId("schedule-days").scrollIntoViewIfNeeded();
        await expect(scheduleRows.getByTestId("schedule-days")).toBeInViewport({ ratio: 1 });
      }
      await to.fill("2026-07-07");
      await from.fill("2026-07-01");
      await expect(scheduleRows.getByText("7 ngày", { exact: true })).toBeVisible();
      await expect(currentWbs).toHaveCount(0);
      await to.fill("2026-06-18");
      await from.fill("2026-06-13");
      await expect(currentWbs).toHaveCount(0);
      await to.fill("2026-06-12");
      await expect(scheduleRows.getByRole("alert")).toContainText("Khoảng ngày không hợp lệ");
      await from.fill("2026-06-12");
      await expect(scheduleRows.getByText("1 ngày", { exact: true })).toBeVisible();
      await scheduleRows.getByRole("button", { name: "Xoá bộ lọc" }).click();
      await expect(from).toHaveValue("");
      await expect(to).toHaveValue("");
      await openLinkedWork.click();
      await expect(
        linkedWork.getByText("Bạn hiện không xem được công việc liên kết nào ở hạng mục này."),
      ).toBeVisible();
      await expect(linkedWork.getByRole("link")).toHaveCount(0);
      const parent = scheduleRows.getByRole("button", { name: /Phần móng và kết cấu/ });
      await parent.click();
      await expect(parent).toHaveAttribute("aria-expanded", "false");
      await expect(currentWbs).toHaveCount(0);
      await expect(openLinkedWork).toHaveCount(0);
      await expect(linkedWork).toHaveCount(0);
      await parent.click();
      await expect(currentWbs).toHaveCount(1);
      await expect(linkedWork).toBeVisible();
      await scheduleRows.getByRole("button", { name: "Thu gọn tất cả" }).click();
      await expect(currentWbs).toHaveCount(0);
      await scheduleRows.getByRole("button", { name: "Mở rộng tất cả" }).click();
      await expect(currentWbs).toHaveCount(1);
      await expand.click();
      await expect(linkedWork).toBeVisible();
      await restore.click();
      await expect(expand).toBeVisible();
      await expect(openLinkedWork).toHaveAttribute("aria-expanded", "true");
      await openLinkedWork.focus();
      await page.keyboard.press("Escape");
      await expect(openLinkedWork).toBeFocused();
      await expect(linkedWork).toHaveCount(0);
      await expect(openLinkedWork).toHaveAttribute("aria-expanded", "false");

      await unlinkedRows.click();
      await expect(currentWbs).toHaveCount(0);
      await pickRevision(revision1.version);
      await expect(progressFilters).toHaveCount(0);
      await expect(currentWbs).toBeVisible();

      await pickRevision(revision2.version);
      await expect(allRows).toHaveAttribute("aria-pressed", "true");
      await unlinkedRows.click();
      await pickRevision(revision3.version);
      await expect(progressFilters).toHaveCount(0);
      await expect(
        page.getByText("Ép cọc theo kế hoạch nháp", { exact: true }).first(),
      ).toBeVisible();

      const progressUrl = `**${scheduleUrl(projectId)}/progress`;
      await page.route(progressUrl, (route) => route.fulfill({ status: 503 }));
      const failedProgress = page.waitForResponse(
        (response) =>
          response.url().endsWith(`${scheduleUrl(projectId)}/progress`) &&
          response.status() === 503,
      );
      await pickRevision(revision2.version);
      await failedProgress;
      await expect(scheduleCard.getByRole("alert")).toBeVisible();
      await expect(progressFilters).toHaveCount(0);
      await expect(currentWbs).toBeVisible();
      await page.unroute(progressUrl);
    }
    const designTaskTitle = "Triển khai hồ sơ theo tiến độ tổng thể";
    const detail = page.getByRole("region", { name: "Chi tiết công việc thiết kế" });
    const allDesignTasks = page.getByRole("region", { name: "Danh sách công việc và mốc" });
    const browserErrors: string[] = [];
    page.on("pageerror", (error) => browserErrors.push(error.message));
    page.on("response", (response) => {
      const path = new URL(response.url()).pathname;
      if (!response.ok() && /(?:master-schedule\/progress|design-schedule)/.test(path))
        browserErrors.push(`${response.status()} ${path}`);
    });
    await page.context().clearCookies();
    await page.goto("/login");
    await page.locator('input[autocomplete="username"]').fill(TEST_USERS.designLead.phoneNumber);
    await page
      .locator('input[autocomplete="current-password"]')
      .fill(TEST_USERS.designLead.password);
    await page.getByRole("button", { name: /đăng nhập|sign in/i }).click();
    await page.waitForURL(/\/admin/);
    for (const width of [1440, 390]) {
      await page.setViewportSize({ width, height: 900 });
      await page.goto(schedulePath);
      await expect(scheduleCard).toContainText("Tiến độ tổng thể");
      await expect(scheduleCard).toContainText("Đã phát hành");
      await openLinkedWork.click();
      await expect(openLinkedWork).toHaveAttribute("aria-expanded", "true");
      await openLinkedWork.click();
      await expect(linkedWork).toHaveCount(0);
      await openLinkedWork.click();
      await expect(linkedWork.getByRole("link").first()).toBeVisible();
      await expect(linkedWork).toBeInViewport();
      if (width === 390)
        expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(
          width,
        );
      const designWork = linkedWork.getByRole("link", { name: designTaskTitle });
      await expect(designWork).toHaveAttribute(
        "href",
        new RegExp(`/admin/design-projects/${designProject.id}\\?tab=schedule&taskId=\\d+$`),
      );
      await designWork.click();
      await expect(detail.getByRole("article").filter({ hasText: designTaskTitle })).toBeVisible();
      await expect(detail).toBeFocused();
      await expect(detail.getByRole("article")).toHaveCount(1);
      await expect(allDesignTasks).toHaveCount(0);
      await expect(
        page.getByRole("heading", { name: /^Công việc và thời hạn của dự án/ }),
      ).toHaveCount(0);
      if (width === 390) {
        expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(
          width,
        );
        await detail.getByRole("link", { name: "Về tiến độ tổng thể" }).click();
        await expect(revisionSelect).toContainText(`v${revision2.version}`);
        await expect(openLinkedWork).toBeVisible();
        continue;
      }
      await page.getByRole("link", { name: "Xem tất cả công việc thiết kế" }).click();
      await expect(
        allDesignTasks.getByRole("article").filter({ hasText: otherDesignTaskTitle }),
      ).toBeVisible();
    }
    expect(browserErrors).toEqual([]);

    // Dragging a design task past its master-schedule item asks why; cancelling keeps the old dates.
    await page.setViewportSize({ width: 1440, height: 900 });
    await page.goto(`/admin/design-projects/${designProject.id}?tab=schedule`);
    await expect(page.getByRole("tab", { name: "Lập kế hoạch công việc" })).toHaveAttribute(
      "aria-selected",
      "true",
    );
    await page.getByRole("button", { name: "Theo ngày" }).click();
    const bar = page.getByRole("button", { name: new RegExp(`${designTaskTitle}: `) });
    const handle = page.getByTitle(new RegExp(`^Đổi ngày kết thúc của .*${designTaskTitle}$`));
    const dragEndByDays = async (days: number) => {
      // The task runs 02/06 to 05/06, so its bar is four days wide.
      const distance = ((await bar.boundingBox())!.width / 4) * days;
      await handle.evaluate((element, dx) => {
        element.scrollIntoView({ block: "center", inline: "nearest", behavior: "instant" });
        const region = element.closest<HTMLElement>('[role="region"]')!;
        const track = region.getBoundingClientRect();
        const grip = element.getBoundingClientRect();
        // Center the whole gesture so dnd-kit does not auto-scroll near the right edge.
        region.scrollLeft += grip.left + (grip.width + dx) / 2 - (track.left + track.width / 2);
      }, distance);
      const grip = (await handle.boundingBox())!;
      const x = grip.x + grip.width / 2;
      const y = grip.y + grip.height / 2;
      await page.mouse.move(x, y);
      await page.mouse.down();
      await page.mouse.move(x + distance, y, { steps: 8 });
      await page.mouse.up();
    };
    const reason = page.getByRole("dialog", { name: "Giải trình vượt tiến độ" });
    await dragEndByDays(10);
    await expect(reason).toContainText("vượt 3 ngày");
    await reason.getByRole("button", { name: "Huỷ" }).click();
    await expect(bar).toHaveAccessibleName(/02\/06\/2026 – 05\/06\/2026$/);
    await dragEndByDays(10);
    await reason.getByRole("textbox").fill("Khách đổi phương án, cần thêm một vòng triển khai");
    await reason.getByRole("button", { name: "Lưu kèm giải trình" }).click();
    await expect(bar).toHaveAccessibleName(/02\/06\/2026 – 15\/06\/2026$/);
    await expect(page.getByText("Vượt 3 ngày, đã giải trình").first()).toBeVisible();

    await addProjectMember(
      api,
      adminHeaders,
      projectId,
      TEST_USERS.architect,
      "Observer",
      "Kiến trúc sư",
    );
    const meetingsUrl = `/api/operational-projects/${projectId}/meetings`;
    const meetingDate = new Date(Date.now() - 86_400_000).toISOString().slice(0, 10);
    const dueOn = new Date(Math.max(Date.now(), Date.parse("2026-06-12")) + 2 * 86_400_000)
      .toISOString()
      .slice(0, 10);
    const meeting = await expectJson<{ id: number; conclusions: { id: number }[] }>(
      await api.post(meetingsUrl, {
        headers: { ...pmHeaders, "Idempotency-Key": `schedule-meeting-${suffix}` },
        data: {
          meetingDate,
          title: "Họp rà soát tiến độ ép cọc",
          conclusions: [{ text: "Rà soát biện pháp ép cọc" }],
        },
      }),
      "create minutes with a conclusion",
    );
    await loginInBrowserAs(page, TEST_USERS.pm);
    await page.goto(`/admin/operational-projects/${projectId}?tab=meetings&meeting=${meeting.id}`);
    const minutes = page.getByRole("dialog", { name: "Họp rà soát tiến độ ép cọc" });
    await minutes.getByRole("button", { name: "Giao việc", exact: true }).click();
    const assign = page.getByRole("dialog", { name: "Giao việc" });
    const milestone = assign.getByRole("combobox", { name: /Mốc tiến độ/ });
    await expect(milestone).toContainText("Chọn mốc tiến độ đang áp dụng");
    await assign.getByRole("combobox", { name: /Người nhận việc/ }).click();
    await personOption(page, users.architect.fullName).click();
    await assign.getByRole("combobox", { name: /Người xác nhận/ }).click();
    await personOption(page, users.pm.fullName).click();
    await assign.getByLabel(/Hạn hoàn thành/).fill(dueOn);
    const submitAssignment = assign.getByRole("button", { name: "Giao việc", exact: true });
    await submitAssignment.click();
    await expect(assign.getByRole("alert")).toContainText("chọn mốc trong tiến độ");
    await milestone.click();
    await expect(page.getByRole("option", { name: /Ép cọc theo kế hoạch nháp/ })).toHaveCount(0);
    await page.getByRole("option", { name: /^1\.1 · / }).click();
    await submitAssignment.click();
    await expect(reason).toBeVisible();
    const scheduleOverrunReason = "Cần thêm thời gian kiểm tra biện pháp ép cọc.";
    await reason.getByRole("textbox").fill(scheduleOverrunReason);
    const assigned = page.waitForResponse((response) =>
      response
        .url()
        .endsWith(`/meetings/${meeting.id}/conclusions/${meeting.conclusions[0].id}/task`),
    );
    await reason.getByRole("button", { name: "Lưu kèm giải trình" }).click();
    const response = await assigned;
    expect(response.ok(), await response.text()).toBeTruthy();
    expect(response.request().postDataJSON()).toMatchObject({
      projectScheduleNodeId: childNode,
      scheduleOverrunReason,
    });
    await minutes.getByRole("link", { name: "Mở công việc" }).click();
    const task = page.getByRole("dialog", { name: /Rà soát biện pháp ép cọc/ });
    await task.getByRole("button", { name: /Thao tác/ }).click();
    await page.getByRole("menuitem", { name: "Sửa", exact: true }).click();
    await expect(page.getByRole("dialog", { name: "Chỉnh sửa đầu việc" })).toContainText(
      "Chọn người khác trong đội ngũ Dự án để xác nhận.",
    );
  });

  test("after the upstream contract is signed only the project PM can approve", async ({ api }) => {
    test.slow();
    const adminToken = await login(api, TEST_USERS.superAdmin);
    const adminHeaders = { Authorization: `Bearer ${adminToken}` };
    const users = await loadUsers(api, adminHeaders);
    const suffix = uid();
    const customerId = await createOwnCustomer(api, adminHeaders, "master-schedule-contract");
    const projectId = await createOperationalProject(
      api,
      adminHeaders,
      customerId,
      `E2E master schedule contract ${suffix}`,
      users.pm.id,
    );

    // Signing stamps the signing date and the server requires the start date to
    // be on or after it, so anchor the fixture dates to the run instead of a
    // fixed calendar day.
    const startDate = new Date(Date.now() + 24 * 60 * 60 * 1000).toISOString();
    const endDate = new Date(Date.now() + 365 * 24 * 60 * 60 * 1000).toISOString();
    const contract = await expectJson<{ id: number; rowVersion: string }>(
      await api.post("/api/contracts", {
        headers: { ...adminHeaders, "Idempotency-Key": `schedule-contract-${suffix}` },
        data: {
          customerId,
          ownerUserId: actorId(adminHeaders),
          direction: "Upstream",
          type: "Construction",
          operationalProjectId: projectId,
          status: "Draft",
          value: 50_000_000_000,
          scopeOfWork: "Thi công xây dựng công trình theo tiến độ tổng thể.",
          startDate,
          endDate,
        },
      }),
      "create upstream contract",
    );
    await uploadSignedContractScan(api, adminHeaders, contract.id);
    const signed = await expectJson<{ id: number }>(
      await api.post(`/api/contracts/${contract.id}/transition`, {
        headers: { ...adminHeaders, "Idempotency-Key": `schedule-sign-${suffix}` },
        data: {
          newStatus: "Signed",
          rowVersion: await approveContractReview(api, adminHeaders, contract.id),
        },
      }),
      "sign upstream contract",
    );
    expect(signed.id).toBe(contract.id);

    const schedule = await saveRevision(api, adminHeaders, projectId, "Khách chốt tiến độ", [
      {
        nodeId: crypto.randomUUID(),
        wbsCode: "1",
        title: "Khởi công",
        plannedStart: "2026-06-01",
        plannedEnd: "2026-06-30",
        sortOrder: 0,
      },
    ]);
    const revision = schedule.revisions[0];
    const options = await expectJson<ScheduleResponse>(
      await api.get(scheduleUrl(projectId), { headers: adminHeaders }),
      "load approver options after contract",
    );
    expect(options.hasSignedUpstreamContract).toBe(true);
    expect(options.approverOptions.map((option) => option.userId)).toEqual([users.pm.id]);

    const crmAttempt = await api.post(`${scheduleUrl(projectId)}/revisions/${revision.id}/submit`, {
      headers: { ...adminHeaders, "Idempotency-Key": `schedule-crm-${suffix}` },
      data: {
        approverUserId: users.salesManager.id,
        rowVersion: revision.rowVersion,
        previewToken: "invalid",
      },
    });
    expect(crmAttempt.status()).toBe(400);
    expect(await crmAttempt.text()).toContain("người quản lý dự án");

    const submitted = await submitRevision(api, adminHeaders, projectId, revision, users.pm.id);
    expect(submitted.revisions.find((item) => item.id === revision.id)!.status).toBe(
      "PendingApproval",
    );
  });
});
