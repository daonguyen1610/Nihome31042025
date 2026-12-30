import "@testing-library/jest-dom/vitest";
import { cleanup, render, screen, within } from "@testing-library/react";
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
vi.mock("@/components/ui/scrollable-tabs-list", async () => ({
  ScrollableTabsList: (await import("@/components/ui/tabs")).TabsList,
}));
vi.mock("./CmPreparationSection", () => ({ CmPreparationSection: () => null }));
vi.mock("./ConstructionTaskDrawings", () => ({ default: () => null }));

afterEach(() => {
  cleanup();
  permissions.clear();
  vi.restoreAllMocks();
});

function showControl(ownerUserId: number) {
  permissions.add(ADMIN_PERMS.constructionTasks);
  const task = {
    id: 12,
    operationalProjectId: 7,
    name: "Excavation",
    taskCode: "CT-12",
    ownerUserId,
    status: "InProgress",
    priority: "Medium",
    predecessors: [],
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
    actualInputs: [{ taskId: task.id, progressPercent: 20 }],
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
    if (url.endsWith("/construction/schedule")) return { data: workspace, headers: {} };
    if (url.endsWith("/report")) return { data: { points: [] }, headers: {} };
    if (url.startsWith("/construction-tasks?"))
      return { data: { items: [task], total: 1 }, headers: {} };
    if (url === "/construction-tasks/12") return { data: task, headers: {} };
    return { data: [], headers: {} };
  });
  render(
    <MemoryRouter initialEntries={["/admin/construction/cm/schedule?tab=tasks&projectId=7"]}>
      <CmAreaPage area="schedule" />
    </MemoryRouter>,
  );
}

it("keeps task edits and draft actions in the plan while control reports against the published version", async () => {
  permissions.add(ADMIN_PERMS.constructionTasksManage);
  permissions.add(ADMIN_PERMS.constructionCmPreparationManage);
  permissions.add(ADMIN_PERMS.peopleDirectory);
  permissions.add("construction.tasks.archive");
  showControl(10);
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
  expect(screen.getByTestId("record-archive")).toBeInTheDocument();
  expect(screen.getByTestId("construction-new")).toBeInTheDocument();
  expect(await screen.findByText("cmSchedule.submit")).toBeInTheDocument();
  expect(screen.queryByText("cmSchedule.updateActual")).toBeNull();
  expect(screen.queryByText("cmSchedule.capture")).toBeNull();
});

it("lets the owner change priority on control without enabling task edits", async () => {
  showControl(9);
  await userEvent.click(await screen.findByTestId("construction-row-12"));
  const sheet = within(await screen.findByRole("dialog"));
  expect(sheet.getByRole("combobox", { name: "taskPriority.label" })).toBeEnabled();
  expect(sheet.queryByRole("link", { name: "constructionTasks.openInPlan" })).toBeNull();
  expect(sheet.queryByTestId("construction-detail-save")).toBeNull();
});
