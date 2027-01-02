import { postDesignProject } from "../fixtures/designProjects";
import { randomInt, randomUUID } from "node:crypto";
import { expect, test, TEST_USERS } from "../fixtures/auth";
import { createOwnCustomer } from "../fixtures/designProjects";
import { hardDeleteBusinessRoot } from "../fixtures/hardDelete";
import { approveContractReview, uploadSignedContractScan } from "../fixtures/contracts";
import { execSql } from "../fixtures/db";
import type { APIResponse } from "@playwright/test";

// The browser is material here: the plan is made on a phone-sized screen by the
// site commander, and a reader without the manage permission must get no form.
test("site commander plans the week on a phone and the PM only reads it", async ({
  api,
  page,
  loginAs,
  loginInBrowserAs,
}) => {
  test.setTimeout(180_000);
  const admin = { Authorization: `Bearer ${await loginAs(TEST_USERS.superAdmin)}` };
  const json = async (response: APIResponse) => {
    expect(response.ok(), await response.text()).toBe(true);
    return response.json();
  };
  const post = (path: string, data: unknown, headers = admin) =>
    path === "/api/design-projects"
      ? postDesignProject(api, { headers, data })
      : api.post(path, { headers: { ...headers, "Idempotency-Key": randomUUID() }, data });
  const pmUser = {
    phoneNumber: `09${randomInt(10_000_000, 99_999_999)}`,
    password: "NiconTest@123",
    role: "PM",
  };
  const pm = await json(
    await post("/api/users", {
      ...pmUser,
      fullName: "PM kiểm thử kế hoạch 2 tuần",
      email: `rp-${randomUUID()}@example.test`,
    }),
  );
  const customer = await createOwnCustomer(
    api,
    admin,
    "NICON – Kiểm thử kế hoạch cuốn chiếu nhà máy Long An",
  );
  let projectId: number | undefined;
  let contractId: number | undefined;
  let contractAttachmentId: number | undefined;
  const errors: string[] = [];
  page.on("pageerror", (error) => errors.push(error.message));
  try {
    const users = await json(await api.get("/api/users?take=200", { headers: admin }));
    const site = users.items.find(
      (user: { phoneNumber: string }) => user.phoneNumber === TEST_USERS.siteCommander.phoneNumber,
    );
    expect(site).toBeTruthy();
    const today = new Date();
    const date = (days: number) =>
      new Date(Date.UTC(today.getUTCFullYear(), today.getUTCMonth(), today.getUTCDate() + days))
        .toISOString()
        .slice(0, 10);
    const project = await json(
      await post("/api/operational-projects", {
        customerId: customer,
        name: "NICON – Kế hoạch 2 tuần móng Long An",
        projectManagerUserId: pm.id,
      }),
    );
    projectId = project.id;
    const design = await json(
      await post("/api/design-projects", {
        customerId: customer,
        operationalProjectId: projectId,
        name: "Hồ sơ kết cấu móng Long An",
        designManagerUserId: pm.id,
        designLeadUserId: pm.id,
        startDate: date(-20),
        deadline: date(20),
      }),
    );
    await json(
      await post(`/api/operational-projects/${projectId}/team/members`, {
        userId: site.id,
        position: "Chỉ huy trưởng",
        startedAt: date(-20) + "T00:00:00Z",
        roles: [{ roleCode: "SiteEngineer", scope: "Module", scopeValue: "Construction" }],
      }),
    );
    const contract = await json(
      await post("/api/contracts", {
        customerId: customer,
        operationalProjectId: projectId,
        direction: "Upstream",
        type: "DesignAndBuild",
        value: 500_000_000,
        status: "Draft",
        startDate: date(1),
        endDate: date(181),
        scopeOfWork: "Thi công móng nhà máy theo tiến độ đã thống nhất.",
      }),
    );
    contractId = contract.id;
    contractAttachmentId = await uploadSignedContractScan(api, admin, contractId!);
    await json(
      await post(`/api/contracts/${contractId}/transition`, {
        newStatus: "Signed",
        rowVersion: await approveContractReview(api, admin, contract.id),
      }),
    );

    // Master schedule: draft, submit to the PM, PM publishes.
    const node = randomUUID();
    const masterUrl = `/api/operational-projects/${projectId}/master-schedule`;
    const master = await json(
      await post(`${masterUrl}/revisions`, {
        changeReason: "Lập tiến độ tổng thể cho dự án nhà máy Long An.",
        items: [
          {
            nodeId: node,
            wbsCode: "1.1",
            title: "Thi công móng Long An",
            plannedStart: date(-3),
            plannedEnd: date(8),
            sortOrder: 0,
          },
        ],
      }),
    );
    const revision = master.revisions[0];
    const submitPreview = await json(
      await api.get(
        `${masterUrl}/revisions/${revision.id}/email-preview?action=Submit&recipientUserId=${pm.id}`,
        { headers: admin },
      ),
    );
    const submitted = await json(
      await post(`${masterUrl}/revisions/${revision.id}/submit`, {
        approverUserId: pm.id,
        rowVersion: revision.rowVersion,
        previewToken: submitPreview.previewToken,
      }),
    );
    const pending = submitted.revisions.find((item: { id: number }) => item.id === revision.id);
    const pmHeaders = { Authorization: `Bearer ${await loginAs(pmUser)}` };
    const publishPreview = await json(
      await api.get(`${masterUrl}/revisions/${revision.id}/email-preview?action=Publish`, {
        headers: pmHeaders,
      }),
    );
    await json(
      await post(
        `${masterUrl}/revisions/${revision.id}/review`,
        {
          decision: "Approve",
          rowVersion: pending.rowVersion,
          previewToken: publishPreview.previewToken,
        },
        pmHeaders,
      ),
    );
    const task = await json(
      await post("/api/construction-tasks", {
        designProjectId: design.id,
        projectScheduleNodeId: node,
        wbs: "1.1",
        name: "Thi công móng Long An",
        plannedStart: date(-3),
        plannedEnd: date(8),
        ownerUserId: site.id,
      }),
    );

    // CM baseline: draft, submit to the PM, PM approves. The plan needs it.
    const cmUrl = `/api/operational-projects/${projectId}/construction/schedule`;
    const cmDraft = await json(
      await post(`${cmUrl}/baselines`, {
        changeReason: "Triển khai kế hoạch thi công móng theo CRM",
        weightBasisNote: "Tỷ trọng theo phạm vi công tác móng",
        siteManagerUserId: site.id,
        workingDaysOfWeek: [1, 2, 3, 4, 5, 6],
        nonWorkingDates: [],
        items: [
          {
            taskId: task.id,
            plannedStart: date(-3),
            plannedEnd: date(8),
            weight: 100,
            isMilestone: false,
          },
        ],
      }),
    );
    const draft = cmDraft;
    const cmPreview = await json(
      await api.get(`${cmUrl}/baselines/${draft.id}/email-preview`, { headers: admin }),
    );
    const cmSubmitted = await json(
      await post(`${cmUrl}/baselines/${draft.id}/submit`, {
        rowVersion: draft.rowVersion,
        previewToken: cmPreview.previewToken,
      }),
    );
    const cmPending = cmSubmitted;
    await json(
      await post(
        `${cmUrl}/baselines/${draft.id}/decision`,
        { rowVersion: cmPending.rowVersion, approve: true },
        pmHeaders,
      ),
    );

    // Site commander plans the week on a phone-sized screen.
    await page.setViewportSize({ width: 390, height: 844 });
    await loginInBrowserAs(page, TEST_USERS.siteCommander);
    await page.goto("/");
    await page.evaluate(() => localStorage.setItem("nicon_lang", "en"));
    const url = `/admin/construction/bch/operations?projectId=${projectId}&tab=rollingPlan`;
    await page.goto(url);
    await expect(page.getByTestId("rolling-plans")).toBeVisible();
    await page.getByRole("button", { name: "Plan this week", exact: true }).click();
    const responsible = page.getByRole("combobox", { name: "Person in charge", exact: true });
    await responsible.click();
    await page.getByRole("option", { name: site.fullName, exact: true }).click();
    await page.getByLabel("Week 1 target").fill("60");
    await page.getByLabel("Week 2 target").fill("100");
    await page.getByRole("button", { name: "Save plan", exact: true }).click();
    await expect(page.getByText("The weekly plan was saved.").first()).toBeVisible();
    const line = page.getByTestId("rolling-plan-line");
    await expect(line).toHaveCount(1);
    await expect(line).toContainText("Thi công móng Long An");
    await expect(line).toContainText("60%");
    await expect(line).toContainText("No data yet");
    // The week now has a plan, so the create button is gone and edit is offered.
    await expect(page.getByRole("button", { name: "Plan this week", exact: true })).toHaveCount(0);
    await expect(page.getByRole("button", { name: "Edit plan", exact: true })).toBeVisible();

    // The plan is kept after a reload.
    await page.reload();
    await expect(page.getByTestId("rolling-plan-line")).toHaveCount(1);

    // The PM sees the same plan with no way to change it.
    await loginInBrowserAs(page, pmUser);
    await page.goto(url);
    await expect(page.getByTestId("rolling-plan-line")).toHaveCount(1);
    await expect(page.getByRole("button", { name: "Plan this week", exact: true })).toHaveCount(0);
    await expect(page.getByRole("button", { name: "Edit plan", exact: true })).toHaveCount(0);
    expect(errors).toEqual([]);
  } finally {
    if (contractId && projectId && contractAttachmentId) {
      // The isolated E2E stack has no Google Drive connection, so mark the test
      // attachment replica deleted to let the hard delete clean up the root.
      execSql(
        `SET QUOTED_IDENTIFIER ON; UPDATE project_documents SET SyncStatus=N'Deleted', DesiredOperation=N'None', DeletedAt=SYSUTCDATETIME(), NextSyncAttemptAt=NULL WHERE OperationalProjectId=${projectId} AND SourceEntityType=N'ContractAttachment' AND SourceRecordId=${contractAttachmentId} AND SourceType=N'ExistingManagedFile' AND DriveFileId IS NULL AND DeletedAt IS NULL;`,
      );
    }
    if (contractId) await hardDeleteBusinessRoot(api, admin, `/api/contracts/${contractId}`);
    if (projectId) {
      await hardDeleteBusinessRoot(api, admin, `/api/operational-projects/${projectId}`);
    }
    await hardDeleteBusinessRoot(api, admin, `/api/customers/${customer}`);
    await api.delete(`/api/users/${pm.id}`, { headers: admin });
  }
});
