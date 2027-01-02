import type { ReactNode } from "react";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { cleanup, render, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter } from "react-router-dom";
import { afterEach, expect, it, vi } from "vitest";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import Dashboard from "./Dashboard";

const { adminApi, approvals, get, myWork, recruitment } = vi.hoisted(() => ({
  adminApi: {
    listOperationalProjects: vi.fn(),
    listDesignProjects: vi.fn(),
    listContracts: vi.fn(),
    listPaymentRequests: vi.fn(),
    listQuotes: vi.fn(),
    getSalesFunnel: vi.fn(),
    listPermits: vi.fn(),
    listConstructionTasks: vi.fn(),
    listPunchItems: vi.fn(),
    listAcceptanceRecords: vi.fn(),
  },
  approvals: vi.fn(),
  get: vi.fn(),
  myWork: vi.fn(),
  recruitment: vi.fn(),
}));

vi.mock("@/services/adminApi", () => ({ adminApi }));
vi.mock("@/lib/api", () => ({ default: { get } }));
vi.mock("@/services/admin/myWorkApi", () => ({ myWorkApi: { approvals, get: myWork } }));
vi.mock("@/hooks/useContentApi", () => ({ useJobPositions: recruitment }));
vi.mock("@/components/layout/AdminLayout", () => ({
  default: ({ children }: { children: ReactNode }) => <main>{children}</main>,
}));
vi.mock("@/pages/admin/design/IfcReleaseDetail", () => ({ IfcReleaseDialog: () => null }));
vi.mock("@/lib/auth", () => ({ getCurrentUser: () => null }));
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

afterEach(() => {
  cleanup();
  vi.resetAllMocks();
  permissions.clear();
});

function renderDashboard(...grants: string[]) {
  grants.forEach((permission) => permissions.add(permission));
  approvals.mockResolvedValue({ data: { items: [] } });
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  const open = () =>
    render(
      <MemoryRouter>
        <QueryClientProvider client={client}>
          <Dashboard />
        </QueryClientProvider>
      </MemoryRouter>,
    );
  return { client, open, ...open() };
}

it("loads only the approval inbox for a viewer with dashboard access alone", async () => {
  renderDashboard(ADMIN_PERMS.dashboard);

  await screen.findByText("dash.work.emptyTitle");
  expect(screen.getByText("dash.work.emptyBody")).toBeTruthy();
  expect(screen.getByRole("link", { name: "dash.work.goNotifications" }).getAttribute("href")).toBe(
    "/admin/notifications",
  );
  expect(approvals).toHaveBeenCalledTimes(1);
  expect(myWork).not.toHaveBeenCalled();
  expect(recruitment).not.toHaveBeenCalled();
  expect(get).not.toHaveBeenCalled();
  for (const request of Object.values(adminApi)) expect(request).not.toHaveBeenCalled();
});

it.each([
  [
    ADMIN_PERMS.procurementMaterialRequests,
    "pendingRequests",
    "/procurement/registers/requests",
    "Submitted",
    "/admin/procurement-control?tab=requests&status=Submitted",
  ],
  [
    ADMIN_PERMS.procurementMaterialAlerts,
    "openAlerts",
    "/procurement/registers/alerts",
    "Open",
    "/admin/procurement-control?tab=alerts&status=Open",
  ],
  [
    ADMIN_PERMS.procurementRfqs,
    "rfqsUnderEvaluation",
    "/procurement/registers/rfqs",
    "UnderEvaluation",
    "/admin/procurement-control/rfqs?status=UnderEvaluation",
  ],
  [
    ADMIN_PERMS.constructionHse,
    "hseToFix",
    "/construction/registers/hse",
    "Confirmed",
    "/admin/construction/hse?status=Confirmed",
  ],
  [
    ADMIN_PERMS.rfis,
    "rfisOpen",
    "/construction/registers/rfis",
    "Open",
    "/admin/construction/bch/qa-qc?tab=rfis&status=Open",
  ],
  [
    ADMIN_PERMS.constructionQaQc,
    "qaqcWithOwner",
    "/construction/registers/dossiers",
    "PendingOwner",
    "/admin/construction/bch/qa-qc?tab=dossiers&status=PendingOwner",
  ],
])("loads and links the register count for %s", async (grant, key, endpoint, status, href) => {
  get.mockResolvedValue({ data: { total: 17 } });
  renderDashboard(ADMIN_PERMS.dashboard, grant);

  const tile = await screen.findByRole("link", { name: new RegExp(`dash\\.work\\.${key}`) });
  expect(await within(tile).findByText("17")).toBeTruthy();
  expect(tile.getAttribute("href")).toBe(href);
  expect(get).toHaveBeenCalledExactlyOnceWith(endpoint, { params: { status, pageSize: 1 } });
});

it("retries only the failed count and shows zero only after a successful response", async () => {
  adminApi.listContracts
    .mockRejectedValueOnce(new Error("Request failed"))
    .mockResolvedValueOnce({ data: { total: 0 } });
  adminApi.listPaymentRequests.mockResolvedValue({
    data: [
      { status: "ReadyForApproval" },
      { status: "Approved" },
      { status: "Approved" },
      { status: "UnderValidation" },
    ],
  });
  renderDashboard(ADMIN_PERMS.dashboard, ADMIN_PERMS.contracts, ADMIN_PERMS.financePayments);

  const finance = await screen.findByRole("region", { name: "dash.work.finance" });
  const error = await within(finance).findByRole("alert");
  expect(within(error).getByText("dash.work.error")).toBeTruthy();
  expect(within(finance).queryByText("0")).toBeNull();
  const ready = await within(finance).findByRole("link", { name: /dash\.work\.readyPayments/ });
  const approved = await within(finance).findByRole("link", {
    name: /dash\.work\.approvedPayments/,
  });
  expect(await within(ready).findByText("1")).toBeTruthy();
  expect(await within(approved).findByText("2")).toBeTruthy();
  await userEvent.click(within(error).getByRole("button", { name: "common.retry" }));

  const collections = await within(finance).findByRole("link", {
    name: /dash\.work\.overdueCollections/,
  });
  expect(await within(collections).findByText("0")).toBeTruthy();
  expect(within(finance).queryByRole("alert")).toBeNull();
  expect(adminApi.listContracts).toHaveBeenCalledTimes(2);
  expect(adminApi.listContracts).toHaveBeenLastCalledWith({
    direction: "Upstream",
    overdueOnly: true,
    pageSize: 1,
  });
  expect(adminApi.listPaymentRequests).toHaveBeenCalledTimes(1);
});

it("counts again when the viewer comes back to the home page", async () => {
  adminApi.listContracts.mockResolvedValue({ data: { total: 1 } });
  const first = renderDashboard(ADMIN_PERMS.dashboard, ADMIN_PERMS.contracts);
  const tile = () => screen.findByRole("link", { name: /dash\.work\.overdueCollections/ });
  expect(await within(await tile()).findByText("1")).toBeTruthy();

  let answer: (value: unknown) => void = () => {};
  adminApi.listContracts.mockReturnValue(new Promise((resolve) => (answer = resolve)));
  // A recount, after a reconnect for one, is still running when the viewer leaves.
  void first.client.refetchQueries();
  first.unmount();
  // Leaving the page takes at least one tick, which is when the cache is dropped.
  await new Promise((resolve) => setTimeout(resolve));
  adminApi.listContracts.mockResolvedValue({ data: { total: 0 } });
  first.open();

  // The request left over from the first visit answers with what was true back then.
  answer({ data: { total: 1 } });
  expect(await within(await tile()).findByText("0")).toBeTruthy();
  expect(within(await tile()).queryByText("1")).toBeNull();
});
