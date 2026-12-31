import type { ReactNode } from "react";
import { cleanup, render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter, useLocation } from "react-router-dom";
import { afterEach, beforeEach, expect, it, vi } from "vitest";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import type { MyWorkItem } from "@/services/admin/myWorkApi";
import MyWork from "./MyWork";

const { get, addTask, updateTask } = vi.hoisted(() => ({
  get: vi.fn(),
  addTask: vi.fn(),
  updateTask: vi.fn(),
}));

vi.mock("@/services/admin/myWorkApi", () => ({ myWorkApi: { get, addTask, updateTask } }));
vi.mock("@/components/admin/approvals/usePendingApprovals", () => {
  const inbox = { data: [], error: null, loading: false, reload: () => {} };
  return { usePendingApprovals: () => inbox };
});
vi.mock("@/components/layout/AdminLayout", () => ({
  default: ({ children }: { children: ReactNode }) => <main>{children}</main>,
}));
vi.mock("@/pages/admin/design/IfcReleaseDetail", () => ({ IfcReleaseDialog: () => null }));
vi.mock("./DailyReports", () => ({ DailyReportsBody: () => <p>daily-report-body</p> }));
vi.mock("./MyWorkBoard", () => ({ default: () => <p>board</p> }));
vi.mock("@/lib/i18n", () => {
  const t = (key: string) => key;
  return { useI18n: () => ({ t, lang: "en" }) };
});

const permissions = new Set<string>();
vi.mock("@/hooks/usePermissions", () => ({
  usePermissions: () => ({ has: (permission: string) => permissions.has(permission) }),
}));

const item: MyWorkItem = {
  id: 7,
  source: "WorkTask",
  code: "CN-1",
  title: "Call the supplier",
  relation: "Assigned",
  containerName: "Personal work",
  containerId: 3,
  rowVersion: "AAAA",
  isInternal: true,
  status: "InProgress",
  isOpen: true,
  progressPercent: 10,
  plannedStart: "2026-01-01",
  plannedEnd: "2099-01-01",
  isToday: true,
  isDueToday: false,
  isDueSoon: false,
  isEarly: true,
  isPersonal: true,
  isOverdue: false,
  priority: "Medium",
  isPriority: false,
  requiresVerification: false,
  canVerify: false,
  linkUrl: "/admin/work-packages?id=3",
};

beforeEach(() => {
  // jsdom has no layout; the scrollable tab list only needs the observer to exist.
  vi.stubGlobal(
    "ResizeObserver",
    class {
      observe() {}
      unobserve() {}
      disconnect() {}
    },
  );
  get.mockResolvedValue({ data: { today: "2026-12-31", dueSoonDays: 3, items: [item] } });
});

afterEach(() => {
  cleanup();
  vi.resetAllMocks();
  permissions.clear();
});

function Address() {
  return <output data-testid="address">{useLocation().search}</output>;
}

function open(url: string, ...grants: string[]) {
  grants.forEach((permission) => permissions.add(permission));
  render(
    <MemoryRouter initialEntries={[url]}>
      <MyWork />
      <Address />
    </MemoryRouter>,
  );
}

const address = () => new URLSearchParams(screen.getByTestId("address").textContent ?? "");

it.each([
  ["attention&view=early", { tab: "overview", view: "early" }],
  ["approvals", { tab: "overview" }],
  ["plan&period=month", { tab: "manage", section: "plan", period: "month" }],
  ["board", { tab: "manage", section: "plan", layout: "board" }],
])("sends the old address tab=%s to its new place", async (old, expected) => {
  open(`/admin/my-work?tab=${old}`, ADMIN_PERMS.workPackages);

  await screen.findByRole("tab", { name: "myWork.tab.manage" });
  for (const [key, value] of Object.entries(expected)) expect(address().get(key)).toBe(value);
});

it("lists approvals with the delegation link above the work, without a due-today badge", async () => {
  open("/admin/my-work", ADMIN_PERMS.workPackages);

  await screen.findByText("Call the supplier");
  expect(screen.getByRole("link", { name: "myWork.delegateHint" }).getAttribute("href")).toBe(
    "/admin/approval-delegations",
  );
  expect(screen.getByRole("button", { name: /myWork\.group\.early/ })).toBeTruthy();
  expect(screen.queryByText("myWork.group.today")).toBeNull();
});

it("explains assigning to a viewer who may not assign", async () => {
  open("/admin/my-work?tab=manage&section=assign", ADMIN_PERMS.workPackages);

  expect(await screen.findByText("myWork.assign.noPermission")).toBeTruthy();
  expect(screen.queryByRole("link", { name: "myWork.assign.button" })).toBeNull();
  expect(screen.getByRole("link", { name: "myWork.assign.openPackages" })).toBeTruthy();
});

it("reads a finished task nobody verifies as completed", async () => {
  get.mockResolvedValue({
    data: {
      today: "2026-12-31",
      dueSoonDays: 3,
      items: [{ ...item, status: "Completed", progressPercent: 100 }],
    },
  });
  open("/admin/my-work", ADMIN_PERMS.workPackages);

  expect(await screen.findByText(/workPackages\.status\.Completed/)).toBeTruthy();
});

it("shows the daily report as a section", async () => {
  open("/admin/my-work?tab=manage&section=report", ADMIN_PERMS.workPackages);

  expect(await screen.findByText("daily-report-body")).toBeTruthy();
});

it("opens a task the person added and refuses a due date before the start", async () => {
  open("/admin/my-work", ADMIN_PERMS.workPackages, ADMIN_PERMS.workPackagesProgress);

  await userEvent.click(await screen.findByRole("link", { name: /Call the supplier/ }));
  const end = await screen.findByLabelText(/myWork\.personal\.end/);
  await userEvent.clear(end);
  await userEvent.click(screen.getByRole("button", { name: "myWork.personal.save" }));

  expect(screen.getByRole("alert").textContent).toBe("myWork.error.personalDates");
  expect(updateTask).not.toHaveBeenCalled();
});

it("refuses a percent over 100 instead of finishing the task", async () => {
  open("/admin/my-work", ADMIN_PERMS.workPackages, ADMIN_PERMS.workPackagesProgress);

  await userEvent.click(await screen.findByRole("link", { name: /Call the supplier/ }));
  const percent = await screen.findByLabelText("myWork.personal.percent");
  await userEvent.clear(percent);
  await userEvent.type(percent, "400");
  await userEvent.click(screen.getByRole("button", { name: "myWork.personal.save" }));
  expect(screen.getByRole("alert").textContent).toBe("myWork.error.personalPercent");

  await userEvent.clear(percent);
  await userEvent.click(screen.getByRole("button", { name: "myWork.personal.save" }));

  expect(screen.getByRole("alert").textContent).toBe("myWork.error.personalPercent");
  expect(updateTask).not.toHaveBeenCalled();
});
