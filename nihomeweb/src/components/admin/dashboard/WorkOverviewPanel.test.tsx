import { cleanup, render, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter } from "react-router-dom";
import { afterEach, beforeEach, expect, it, vi } from "vitest";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { WorkOverviewPanel } from "./WorkOverviewPanel";

const { get, departments, myWork } = vi.hoisted(() => ({
  get: vi.fn(),
  departments: vi.fn(),
  myWork: vi.fn(),
}));

vi.mock("@/services/admin/workOverviewApi", () => ({ workOverviewApi: { get, departments } }));
vi.mock("@/services/admin/myWorkApi", () => ({ myWorkApi: { get: myWork } }));
vi.mock("@/lib/i18n", () => {
  const t = (key: string) => key;
  return { useI18n: () => ({ t, lang: "en" }) };
});
vi.mock("@/hooks/useUiError", () => {
  const message = () => "Request failed";
  return { useUiError: () => message };
});

const permissions = new Set<string>();
vi.mock("@/hooks/usePermissions", () => ({
  usePermissions: () => ({ has: (permission: string) => permissions.has(permission) }),
}));

const figure = {
  state: "Ready",
  percent: 70,
  segments: [
    { key: "Done", value: 70 },
    { key: "Remaining", value: 30 },
  ],
  includedCount: 2,
  totalCount: 2,
  delayedCount: 0,
  unpricedProjectCount: 0,
  rows: [],
};

beforeEach(() => {
  get.mockResolvedValue({ data: figure });
  departments.mockResolvedValue({ data: [] });
  myWork.mockResolvedValue({ data: { items: [] } });
});

afterEach(() => {
  cleanup();
  vi.resetAllMocks();
  permissions.clear();
});

function renderPanel(url: string, ...grants: string[]) {
  grants.forEach((permission) => permissions.add(permission));
  return render(
    <MemoryRouter initialEntries={[url]}>
      <WorkOverviewPanel />
    </MemoryRouter>,
  );
}

const tab = (group: string) => screen.queryByRole("button", { name: `dash.wo.group.${group}` });

it("opens the company group and asks only for the figures the viewer may read", async () => {
  renderPanel("/admin", ADMIN_PERMS.operationalProjects, ADMIN_PERMS.operationalProjectsViewAll);

  expect(tab("company")?.getAttribute("aria-pressed")).toBe("true");
  await screen.findByTestId("work-overview-progress");
  expect(get.mock.calls.map((call) => call.slice(0, 2))).toEqual([
    ["projects", "company"],
    ["progress", "company"],
  ]);
});

it("opens mine when the address names a group the viewer may not see", () => {
  renderPanel("/admin?group=company", ADMIN_PERMS.operationalProjects);

  expect(tab("company")).toBeNull();
  expect(tab("mine")?.getAttribute("aria-pressed")).toBe("true");
});

it("explains the two figures that no department records instead of drawing them", async () => {
  renderPanel("/admin?group=department", ADMIN_PERMS.operationalProjects);

  expect(screen.getByText("dash.wo.noDepartment.quantity")).toBeTruthy();
  expect(screen.getByText("dash.wo.noDepartment.cost")).toBeTruthy();
  await screen.findByTestId("work-overview-progress");
  expect(get.mock.calls.map((call) => call[0])).toEqual(["projects", "progress"]);
});

it("retries one failed ring and never shows a percent without figures", async () => {
  get.mockImplementation((measure: string) =>
    measure === "progress"
      ? Promise.reject(new Error("down"))
      : Promise.resolve({ data: { ...figure, state: "NoData", percent: null, segments: [] } }),
  );
  renderPanel("/admin", ADMIN_PERMS.operationalProjects);

  const progress = await screen.findByTestId("work-overview-progress");
  const error = await within(progress).findByRole("alert");
  expect(screen.queryByText(/%/)).toBeNull();
  get.mockResolvedValue({ data: figure });
  await userEvent.click(within(error).getByRole("button", { name: "common.retry" }));

  expect(await within(progress).findByText("70%", { selector: "strong" })).toBeTruthy();
});

it("does not tell a viewer with projects in preparation that they have none", async () => {
  get.mockImplementation((measure: string) =>
    Promise.resolve({
      data:
        measure === "progress"
          ? { ...figure, state: "NoProjects", percent: null, segments: [] }
          : figure,
    }),
  );
  renderPanel("/admin?group=mine", ADMIN_PERMS.operationalProjects);

  const progress = await screen.findByTestId("work-overview-progress");
  expect(await within(progress).findByText("dash.wo.noActive")).toBeTruthy();
});

it("shows the task line alone to a viewer without project access", async () => {
  renderPanel("/admin", ADMIN_PERMS.workPackages);

  expect(await screen.findByText("dash.wo.noProjectsMine")).toBeTruthy();
  expect(get).not.toHaveBeenCalled();
});

it("shows nothing to a viewer with no group", () => {
  const { container } = renderPanel("/admin", ADMIN_PERMS.dashboard);

  expect(container.firstChild).toBeNull();
});

it("says why projects are left out, and links only the counts that have a list", async () => {
  const row = { projectId: 1, projectCode: "A", projectName: "A" };
  get.mockResolvedValue({
    data: {
      ...figure,
      rows: [
        { ...row, reason: "NoLinkedWork" },
        { ...row, projectId: 2, reason: "NoLinkedWork", unmatchedCodeCount: 3 },
      ],
    },
  });
  renderPanel("/admin", ADMIN_PERMS.operationalProjects, ADMIN_PERMS.workPackages);

  const progress = await screen.findByTestId("work-overview-progress");
  expect(await within(progress).findByText("dash.wo.reason.NoLinkedWork: 2")).toBeTruthy();
  expect(within(progress).getByText("dash.wo.unmatched")).toBeTruthy();
  await screen.findByText("dash.wo.tasks.assigned");
  expect(screen.queryByRole("link", { name: /dash\.wo\.tasks\.onTime/ })).toBeNull();
  expect(screen.getByRole("link", { name: /dash\.wo\.tasks\.late/ })).toBeTruthy();
});

it("offers a retry when the task line or the department list fails", async () => {
  departments.mockRejectedValueOnce(new Error("down"));
  myWork.mockRejectedValueOnce(new Error("down"));
  renderPanel("/admin?group=department", ADMIN_PERMS.operationalProjects);
  const list = await screen.findByText("dash.wo.departmentsFailed");
  await userEvent.click(within(list.parentElement!).getByRole("button", { name: "common.retry" }));
  expect(departments).toHaveBeenCalledTimes(2);

  cleanup();
  renderPanel("/admin?group=mine", ADMIN_PERMS.workPackages);
  const line = await screen.findByText("dash.wo.tasks.loadFailed");
  await userEvent.click(within(line.parentElement!).getByRole("button", { name: "common.retry" }));
  expect(await screen.findByText("dash.wo.tasks.assigned")).toBeTruthy();
});
