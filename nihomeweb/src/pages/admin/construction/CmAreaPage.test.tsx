import "@testing-library/jest-dom/vitest";
import { cleanup, fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter } from "react-router-dom";
import { afterEach, expect, it, vi } from "vitest";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import api from "@/lib/api";
import { CmAreaPage } from "./CmAreaPage";

vi.mock("@/lib/i18n", () => {
  const t = (key: string) => key;
  return { useI18n: () => ({ t, lang: "en" }) };
});
vi.mock("@/store", () => ({ useAppSelector: () => 9 }));
vi.mock("@/hooks/useOnBehalfDecisions", () => ({ useOnBehalfDecisions: () => () => null }));
const permissions = new Set<string>();
vi.mock("@/hooks/usePermissions", () => ({
  usePermissions: () => ({ has: (permission: string) => permissions.has(permission) }),
}));
vi.mock("./ConstructionWorkspaceShell", () => ({
  ConstructionWorkspaceShell: ({
    children,
  }: Parameters<typeof import("./ConstructionWorkspaceShell").ConstructionWorkspaceShell>[0]) =>
    children({ projectId: 7, designProjectId: null, designProjects: [], browse: false }),
}));
vi.mock("@/components/ui/scrollable-tabs-list", async () => {
  const { TabsList } = await import("@/components/ui/tabs");
  return {
    ScrollableTabsList: ({ children }: { children: React.ReactNode }) => (
      <TabsList>{children}</TabsList>
    ),
  };
});
vi.mock("./CmPreparationSection", () => ({ CmPreparationSection: () => null }));
vi.mock("./ConstructionTaskDrawings", () => ({ default: () => null }));

afterEach(() => {
  cleanup();
  permissions.clear();
  vi.restoreAllMocks();
});

Element.prototype.hasPointerCapture = () => false;
Element.prototype.scrollIntoView = () => {};

function showSchedule(ownerUserId: number, tab = "tasks", reporter: number | null = 9) {
  permissions.add(ADMIN_PERMS.constructionTasks);
  const task = {
    id: 12,
    operationalProjectId: 7,
    name: "Excavation",
    taskCode: "CT-12",
    ownerUserId,
    status: "InProgress",
    priority: "Medium",
    predecessors: [{ predecessorTaskId: 11, predecessorTaskName: "Survey" }],
    updatedAt: "2026-06-08T10:00:00Z",
    progressPercent: 20,
    plannedStart: "2026-06-01",
    plannedEnd: "2026-06-15",
  };
  const workspace = {
    hasSignedContract: true,
    crmRevisionId: 5,
    thresholdPercent: 5,
    asOfDate: "2026-06-10",
    members: [],
    variationOrders: [],
    extensionRequests: [],
    snapshots: [],
    emailDeliveries: [],
    unlinked: [],
    proposed: [task],
    actualInputs: [
      {
        taskId: task.id,
        progressPercent: 20,
        progressReportedAt: task.updatedAt,
        updatedAt: task.updatedAt,
        actualStart: "2026-06-02",
        actualEnd: null,
      },
    ],
    baselines: [
      { id: 2, status: "Draft", version: 2, items: [], workingDaysOfWeek: [], nonWorkingDates: [] },
      {
        id: 1,
        status: "Published",
        version: 1,
        siteManagerUserId: 9,
        items: [{ ...task, taskId: task.id, isLeaf: true, weight: 100 }],
      },
    ],
  };
  vi.spyOn(api, "get").mockImplementation(async (url) => {
    if (url.endsWith("/construction/schedule")) return { data: { ...workspace }, headers: {} };
    if (url.endsWith("/report")) return { data: { points: [] }, headers: {} };
    if (url.startsWith("/construction-tasks?"))
      return { data: { items: [task], total: 1 }, headers: {} };
    if (url === "/construction-tasks/12")
      return { data: { ...task, progressReporterUserId: reporter }, headers: {} };
    if (url === "/construction-tasks/99") throw { isAxiosError: true, response: { status: 404 } };
    return { data: [], headers: {} };
  });
  render(
    <MemoryRouter initialEntries={[`/admin/construction/cm/schedule?tab=${tab}&projectId=7`]}>
      <CmAreaPage area="schedule" />
    </MemoryRouter>,
  );
  return { task, workspace };
}

it("keeps task edits and draft actions in the plan while control reports against the published version", async () => {
  permissions.add(ADMIN_PERMS.constructionTasksManage);
  permissions.add(ADMIN_PERMS.constructionCmPreparationManage);
  permissions.add(ADMIN_PERMS.peopleDirectory);
  permissions.add("construction.tasks.archive");
  showSchedule(10, "tasks", 10);
  const user = userEvent.setup();
  expect(await screen.findByText("cmSchedule.updateActual")).toBeVisible();
  expect(screen.getByText("cmSchedule.capture")).toBeVisible();
  expect(screen.queryByText("cmSchedule.submit")).toBeNull();
  expect(screen.queryByText("cmSchedule.discard")).toBeNull();
  expect(screen.queryByTestId("construction-new")).toBeNull();
  expect(screen.queryByTestId("construction-select-all")).toBeNull();
  await user.click(await screen.findByTestId("construction-row-12"));
  const sheet = within(await screen.findByRole("dialog"));
  expect(sheet.queryByTestId("construction-detail-save")).toBeNull();
  expect(sheet.getByTestId("construction-progress-slider")).toBeDisabled();
  expect(sheet.queryByTestId("record-archive")).toBeNull();
  expect(sheet.queryByRole("combobox", { name: "constructionTasks.field.owner" })).toBeNull();
  expect(sheet.queryByRole("combobox", { name: "taskPriority.label" })).toBeNull();
  const plan = sheet.getByRole("link", { name: "constructionTasks.openInPlan" });
  expect(plan).toHaveAttribute(
    "href",
    "/admin/construction/cm/schedule?tab=plan&projectId=7&taskId=12",
  );
  await user.click(plan);
  expect(await screen.findByTestId("construction-detail-save")).toBeEnabled();
  expect(screen.getByTestId("construction-progress-slider")).toBeDisabled();
  expect(screen.getByLabelText("constructionTasks.field.actualStart")).toBeDisabled();
  expect(screen.getByLabelText("constructionTasks.field.actualEnd")).toBeDisabled();
  expect(screen.getByText("construction.error.progressReporterOnly")).toBeVisible();
  await user.click(screen.getByRole("combobox", { name: "constructionTasks.field.status" }));
  expect(
    screen.getByRole("option", { name: "constructionTasks.status.Completed" }),
  ).toHaveAttribute("aria-disabled", "true");
  await user.keyboard("{Escape}");
  expect(screen.getByTestId("record-archive")).toBeInTheDocument();
  expect(screen.getByTestId("construction-new")).toBeInTheDocument();
  expect(await screen.findByText("cmSchedule.submit")).toBeInTheDocument();
  expect(screen.queryByText("cmSchedule.updateActual")).toBeNull();
  expect(screen.queryByText("cmSchedule.capture")).toBeNull();
  await user.keyboard("{Escape}");
  vi.spyOn(api, "post").mockResolvedValue({ data: {} });
  vi.mocked(api.get).mockClear();
  await user.click(screen.getByText("cmSchedule.discard"));
  await waitFor(() =>
    expect(api.get).toHaveBeenCalledWith(expect.stringMatching(/^\/construction-tasks\?/)),
  );
});

it("reports dates against the new priority timestamp and refreshes the list", async () => {
  const user = userEvent.setup();
  const { task, workspace } = showSchedule(9);
  const updatedAt = "2026-06-09T11:00:00Z";
  vi.spyOn(api, "put").mockImplementation(async () => {
    workspace.actualInputs = [{ ...workspace.actualInputs[0], updatedAt }];
    return { data: { ...task, updatedAt, priority: "High" }, headers: {} };
  });
  const post = vi.spyOn(api, "post").mockResolvedValue({ data: workspace });
  await user.click(await screen.findByTestId("construction-row-12"));
  const sheet = within(await screen.findByRole("dialog"));
  expect(sheet.getByRole("combobox", { name: "taskPriority.label" })).toBeEnabled();
  expect(sheet.queryByRole("link", { name: "constructionTasks.openInPlan" })).toBeNull();
  expect(sheet.queryByTestId("construction-detail-save")).toBeNull();
  await user.click(sheet.getByRole("combobox", { name: "taskPriority.label" }));
  await user.click(screen.getByRole("option", { name: "taskPriority.high" }));
  await user.type(screen.getByPlaceholderText("taskPriority.reasonHelp"), "Critical path");
  await user.click(screen.getByText("taskPriority.reasonConfirm"));
  await user.keyboard("{Escape}");
  await user.click(screen.getByText("cmSchedule.updateActual"));
  const dialog = within(await screen.findByRole("dialog"));
  const start = dialog.getByLabelText("constructionTasks.field.actualStart");
  expect(start).toHaveValue("2026-06-02");
  expect(start).toHaveAttribute("max", workspace.asOfDate);
  expect(dialog.queryByLabelText("constructionTasks.field.actualEnd")).toBeNull();
  fireEvent.change(start, { target: { value: "2026-06-03" } });
  fireEvent.change(dialog.getByLabelText("scheduleUx.seriesActual"), { target: { value: "100" } });
  const end = dialog.getByLabelText("constructionTasks.field.actualEnd");
  expect(end).toHaveAttribute("max", workspace.asOfDate);
  fireEvent.change(end, { target: { value: "2026-06-11" } });
  expect(dialog.getByText("common.save")).toBeDisabled();
  fireEvent.change(end, { target: { value: "2026-06-09" } });
  vi.mocked(api.get).mockClear();
  await user.click(dialog.getByText("common.save"));
  expect(post).toHaveBeenCalledWith(
    expect.stringMatching(/\/tasks\/12\/actual$/),
    {
      expectedUpdatedAt: updatedAt,
      progressPercent: 100,
      actualStart: "2026-06-03",
      actualEnd: "2026-06-09",
    },
    expect.anything(),
  );
  await waitFor(() =>
    expect(api.get).toHaveBeenCalledWith(expect.stringMatching(/^\/construction-tasks\?/)),
  );
});

it("explains lost Project access when a My Work task link returns 404", async () => {
  showSchedule(9, "tasks&taskId=99");
  expect(await screen.findByText("constructionTasks.projectAccessLost")).toBeVisible();
  expect(screen.queryByRole("dialog")).toBeNull();
});

it("prefills the finish date and omits it when correcting progress below 100%", async () => {
  const user = userEvent.setup();
  const { workspace } = showSchedule(9);
  Object.assign(workspace.actualInputs[0], { progressPercent: 100, actualEnd: "2026-06-08" });
  const post = vi.spyOn(api, "post").mockResolvedValue({ data: workspace });
  await user.click(await screen.findByText("cmSchedule.updateActual"));
  const dialog = within(await screen.findByRole("dialog"));
  expect(dialog.getByLabelText("constructionTasks.field.actualEnd")).toHaveValue("2026-06-08");
  fireEvent.change(dialog.getByLabelText("scheduleUx.seriesActual"), { target: { value: "80" } });
  await user.click(dialog.getByText("common.save"));
  expect(post.mock.calls[0][1]).toMatchObject({ progressPercent: 80, actualEnd: undefined });
});

it("uses detail permissions when opening a completed row", async () => {
  permissions.add(ADMIN_PERMS.constructionTasksManage);
  const { task } = showSchedule(10, "plan", 10);
  task.status = "Completed";
  task.progressPercent = 100;
  await userEvent.click(await screen.findByTestId("construction-row-12"));
  const sheet = within(await screen.findByRole("dialog"));
  expect(sheet.getByRole("combobox", { name: "constructionTasks.field.status" })).toBeDisabled();
  expect(sheet.getByLabelText("constructionTasks.field.name")).toBeEnabled();
});

it("keeps edits on conflict and reloads the task before a single save with changed predecessors", async () => {
  permissions.add(ADMIN_PERMS.constructionTasksManage);
  const user = userEvent.setup();
  const { task } = showSchedule(9, "plan");
  const put = vi.spyOn(api, "put").mockRejectedValueOnce({
    isAxiosError: true,
    response: { status: 409, data: { message: "Task changed" } },
  });
  await user.click(await screen.findByTestId("construction-row-12"));
  const sheet = within(await screen.findByRole("dialog"));
  const name = sheet.getByLabelText("constructionTasks.field.name");
  await user.type(name, " east");
  const save = sheet.getByTestId("construction-detail-save");
  await user.click(save);
  expect(await sheet.findByText("Task changed")).toBeVisible();
  expect(name).toHaveValue("Excavation east");
  expect(put.mock.calls[0][1]).toMatchObject({ expectedUpdatedAt: task.updatedAt });
  expect(put.mock.calls[0][1]).not.toHaveProperty("predecessorTaskIds");
  task.name = "New excavation";
  task.updatedAt = "2026-06-09T10:00:00Z";
  await user.click(sheet.getByText("constructionTasks.reload"));
  expect(await sheet.findByDisplayValue(task.name)).toBeEnabled();
  await user.click(sheet.getByRole("combobox", { name: "constructionTasks.field.status" }));
  await user.click(screen.getByRole("option", { name: "constructionTasks.status.Completed" }));
  expect(sheet.getByTestId("construction-progress-slider")).toHaveValue("100");
  await user.click(sheet.getByRole("checkbox", { name: /Survey/ }));
  put.mockResolvedValueOnce({
    data: { ...task, progressPercent: 100, status: "Completed", predecessors: [] },
  });
  vi.mocked(api.get).mockClear();
  await user.click(save);
  expect(put).toHaveBeenCalledTimes(2);
  expect(put).toHaveBeenLastCalledWith(
    "/construction-tasks/12",
    expect.objectContaining({
      expectedUpdatedAt: task.updatedAt,
      progressPercent: 100,
      status: "Completed",
      predecessorTaskIds: [],
    }),
  );
  await waitFor(() =>
    expect(api.get).toHaveBeenCalledWith(expect.stringMatching(/\/construction\/schedule$/)),
  );
});
