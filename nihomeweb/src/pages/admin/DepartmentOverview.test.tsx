import type { ReactNode } from "react";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { cleanup, render, screen, within } from "@testing-library/react";
import { MemoryRouter, Route, Routes } from "react-router-dom";
import { afterEach, beforeEach, expect, it, vi } from "vitest";

import { ADMIN_PERMS } from "@/lib/adminPermissions";

import DepartmentOverview from "./DepartmentOverview";
import { projectHref, type DepartmentAreaId } from "./departmentAreas";
import { ProcurementProjectOverview } from "./procurement/ProcurementProjectOverview";

const { adminApi } = vi.hoisted(() => ({
  adminApi: {
    listOperationalProjects: vi.fn(),
    listContracts: vi.fn(),
    listDesignProjects: vi.fn(),
    getWorkPackageDepartments: vi.fn(),
    listWorkPackages: vi.fn(),
  },
}));
vi.mock("@/services/adminApi", () => ({ adminApi }));
vi.mock("@/lib/api", () => ({ default: { get: vi.fn() } }));
vi.mock("@/lib/auth", () => ({ logout: vi.fn(), getCurrentUser: () => null }));
vi.mock("@/lib/i18n", () => {
  const t = (key: string) => key;
  return { useI18n: () => ({ t, lang: "en" }) };
});

it("opens all My Work and prefilters the Supply plan by its configured group", async () => {
  adminApi.getWorkPackageDepartments.mockResolvedValue({ data: [{ id: 27, code: "PROCUREMENT" }] });
  open("procurement", ADMIN_PERMS.procurement, ADMIN_PERMS.workPackages);

  expect(main().getByRole("link", { name: "nav.myWork" })).toHaveProperty(
    "pathname",
    "/admin/my-work",
  );
  const plan = await main().findByRole("link", { name: "procurement.plan.title" });
  await vi.waitFor(() => expect(plan).toHaveProperty("search", "?departmentId=27"));
});
vi.mock("@/hooks/useUiError", () => {
  const message = () => "Request failed";
  return { useUiError: () => message };
});
vi.mock("@/store", () => {
  const state = { auth: { user: { userId: 7, fullName: "Seeded Actor" } } };
  return { useAppSelector: (select: (value: typeof state) => unknown) => select(state) };
});
vi.mock("@/components/layout/NotificationBell", () => ({ NotificationBell: () => null }));
vi.mock("@/components/admin/UploadTray", () => ({ UploadTray: () => null }));
vi.mock("@/components/PhotoSession", () => ({ PhotoSummary: () => null }));
vi.mock("@/components/LanguageToggle", () => ({ default: () => null }));

const permissions = new Set<string>();
vi.mock("@/hooks/usePermissions", () => ({
  usePermissions: () => ({
    permissions,
    has: (code: string) => permissions.has(code),
    hasAny: (codes: readonly string[]) => codes.some((code) => permissions.has(code)),
    isLoading: false,
    isError: false,
  }),
}));

const member = { id: 3, code: "P-3", name: "Project Three", status: "Active" };

beforeEach(() => {
  window.matchMedia = () =>
    ({ matches: true, addEventListener: vi.fn(), removeEventListener: vi.fn() }) as never;
  adminApi.listOperationalProjects.mockResolvedValue({ data: { items: [member], total: 1 } });
  adminApi.listContracts.mockResolvedValue({ data: { total: 2 } });
  adminApi.listDesignProjects.mockResolvedValue({ data: { total: 4 } });
});

afterEach(() => {
  cleanup();
  vi.resetAllMocks();
  permissions.clear();
});

function open(area: DepartmentAreaId, ...grants: string[]) {
  grants.forEach((code) => permissions.add(code));
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  const wrapper = ({ children }: { children: ReactNode }) => (
    <MemoryRouter initialEntries={[`/admin/overview/${area}`]}>
      <QueryClientProvider client={client}>
        <Routes>
          <Route path="/admin/overview/:area" element={children} />
        </Routes>
      </QueryClientProvider>
    </MemoryRouter>
  );
  return render(<DepartmentOverview />, { wrapper });
}

const main = () => within(screen.getByRole("main"));

it("shows project supply tasks assigned to the viewer, including completed tasks", async () => {
  permissions.add(ADMIN_PERMS.workPackages);
  adminApi.getWorkPackageDepartments.mockResolvedValue({ data: [{ id: 27, code: "PROCUREMENT" }] });
  adminApi.listWorkPackages.mockResolvedValue({
    data: {
      items: [
        {
          id: 5,
          name: "Steel plan",
          code: "WP-5",
          progressPercent: 40,
          tasks: [
            {
              id: 8,
              assigneeUserId: 7,
              status: "Completed",
              title: "Confirm delivery",
              wbsCode: "1.1",
              progressPercent: 100,
            },
            { id: 9, assigneeUserId: 8, title: "Someone else's task", wbsCode: "1.2" },
          ],
        },
      ],
      totalCount: 1,
    },
  });
  render(
    <MemoryRouter>
      <QueryClientProvider client={new QueryClient()}>
        <ProcurementProjectOverview projectId={3} />
      </QueryClientProvider>
    </MemoryRouter>,
  );

  const assigned = await screen.findByRole("link", { name: /Confirm delivery/ });
  expect(assigned).toHaveProperty("search", "?taskId=8");
  expect(screen.queryByText("Someone else's task")).toBeNull();
  expect(adminApi.listWorkPackages).toHaveBeenCalledWith(
    expect.objectContaining({
      operationalProjectId: 3,
      departmentRoleGroupId: 27,
    }),
  );
});

it.each<[string, DepartmentAreaId, string[]]>([
  ["a count right without a page of the group", "finance", [ADMIN_PERMS.contracts]],
  [
    "site rights whose entries the menu hides",
    "site",
    [ADMIN_PERMS.constructionTasks, ADMIN_PERMS.constructionTasksManage],
  ],
  [
    "procurement contract lines only",
    "procurement",
    [ADMIN_PERMS.procurementContractLines, ADMIN_PERMS.operationalProjects],
  ],
])("refuses %s and loads nothing", (_case, area, grants) => {
  open(area, ...grants);

  expect(main().getByText("forbidden.title forbidden.recovery")).toBeTruthy();
  for (const request of Object.values(adminApi)) expect(request).not.toHaveBeenCalled();
});

it("shows the design counts and the person's projects", async () => {
  open("design", ADMIN_PERMS.designProjects, ADMIN_PERMS.operationalProjects);

  expect(await main().findByRole("link", { name: "Project Three" })).toBeTruthy();
  expect(main().getByRole("link", { name: /designProjects\.status\.Active/ })).toHaveProperty(
    "pathname",
    "/admin/design-projects",
  );
  expect(adminApi.listDesignProjects).toHaveBeenCalledWith({ status: "Active", pageSize: 1 });
  expect(adminApi.listDesignProjects).toHaveBeenCalledWith({ status: "OnHold", pageSize: 1 });
});

it("does not ask for projects without the project right", async () => {
  open("design", ADMIN_PERMS.designProjects);

  expect(await main().findByText("dash.work.design")).toBeTruthy();
  expect(adminApi.listOperationalProjects).not.toHaveBeenCalled();
});

it("hides the sales block that has no count for this person", async () => {
  open("crm", ADMIN_PERMS.opportunities, ADMIN_PERMS.operationalProjects);

  expect(await main().findByText("dash.work.projects")).toBeTruthy();
  expect(main().queryByText("dash.work.sales")).toBeNull();
});

it("says what to do when the person has no project", async () => {
  adminApi.listOperationalProjects.mockResolvedValue({ data: { items: [], total: 0 } });
  open("crm", ADMIN_PERMS.operationalProjects);

  expect(
    await main().findByText("departmentOverview.noProject departmentOverview.emptyHint"),
  ).toBeTruthy();
});

it("offers a retry when the projects cannot load", async () => {
  adminApi.listOperationalProjects.mockRejectedValue(new Error("offline"));
  open("crm", ADMIN_PERMS.operationalProjects);

  // The counts fail with the list here, and each part has its own retry.
  expect(await main().findByText("Request failed")).toBeTruthy();
  expect(main().getAllByRole("button", { name: "common.retry" }).length).toBeGreaterThan(1);
});

it.each<[DepartmentAreaId, string, string]>([
  ["crm", "", "/admin/operational-projects/3"],
  ["design", "", "/admin/operational-projects/3"],
  ["procurement", ADMIN_PERMS.procurement, "/admin/procurement-control?projectId=3"],
  ["finance", ADMIN_PERMS.financeCashFlow, "/admin/operational-projects/3"],
  ["legal", ADMIN_PERMS.permits, "/admin/permits?operationalProjectId=3"],
  ["site", ADMIN_PERMS.constructionDiary, "/admin/construction/bch/operations?projectId=3"],
  ["cm", ADMIN_PERMS.constructionTasks, "/admin/construction/cm/schedule?projectId=3"],
])("opens the right page for a %s project row", (area, grant, href) => {
  const has = (code: string) => code === grant;

  expect(projectHref(area, { id: 3, projectManagerUserId: 99 }, has, 7)).toBe(href);
  expect(projectHref(area, { id: 3 }, () => false, 7)).toBe("/admin/operational-projects/3");
});

it("opens the project page for a person with contract lines only", () => {
  const has = (code: string) => code === ADMIN_PERMS.procurementContractLines;

  expect(projectHref("procurement", { id: 3 }, has, 7)).toBe("/admin/operational-projects/3");
});

it("opens cash flow only for the project manager or for every-project viewers", () => {
  const flow = "/admin/finance/cash-flow?project=3";
  const own = (code: string) => code === ADMIN_PERMS.financeCashFlow;
  const all = (code: string) =>
    code === ADMIN_PERMS.financeCashFlow || code === ADMIN_PERMS.financeCashFlowViewAll;

  expect(projectHref("finance", { id: 3, projectManagerUserId: 7 }, own, 7)).toBe(flow);
  expect(projectHref("finance", { id: 3, projectManagerUserId: 99 }, all, 7)).toBe(flow);
});
