import { cleanup, render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { AxiosHeaders } from "axios";
import type { ReactNode } from "react";
import { MemoryRouter } from "react-router-dom";
import { afterEach, expect, it, vi } from "vitest";
import { ConfirmationProvider } from "@/components/ui/confirmation";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import * as exportCsv from "@/lib/exportCsv";
import { adminApi, type CustomerResponse } from "@/services/adminApi";
import Customers from "./Customers";

vi.mock("@/components/layout/AdminLayout", () => ({
  default: ({ children }: { children: ReactNode }) => children,
}));
vi.mock("@/lib/i18n", () => {
  const t = (key: string) => key;
  return { useI18n: () => ({ t, lang: "en" }) };
});
vi.mock("@/hooks/useUiError", () => {
  const message = () => "Request failed";
  return { useUiError: () => message };
});
vi.mock("@/hooks/useUploadLimit", () => ({ useUploadLimit: () => null }));
const permissions = new Set<string>();
vi.mock("@/hooks/usePermissions", () => ({
  usePermissions: () => ({ has: (code: string) => permissions.has(code) }),
}));
vi.mock("@/hooks/useResponsibleOptions", () => ({ useResponsibleOptions: () => [] }));
vi.mock("@/store", () => ({ useAppSelector: () => 7 }));

afterEach(() => {
  cleanup();
  permissions.clear();
  vi.unstubAllGlobals();
  vi.restoreAllMocks();
});

const customer: CustomerResponse = {
  id: 1,
  name: "North company",
  type: "Company",
  sourceCode: "marketing",
  relationshipStatus: "Suspended",
  group: "Signed",
  createdAt: "2026-12-01T00:00:00Z",
  updatedAt: "2026-12-01T00:00:00Z",
  rowVersion: "test",
  contacts: [],
  activities: [],
};

it("shows server groups and exports all pages under the selected group", async () => {
  const second = { ...customer, id: 2, name: "South company" };
  const list = vi.spyOn(adminApi, "listCustomers").mockImplementation(async (params) => ({
    data: {
      items: [params?.page === 2 ? second : customer],
      page: params?.page ?? 1,
      pageSize: 1,
      total: params?.group ? 2 : 1236,
      groupCounts: {
        NoOpportunity: 1234,
        Opportunity: 0,
        Quoted: 0,
        Signed: 2,
        ProjectCompleted: 0,
      },
      statusCounts: { Prospect: 1234, Suspended: 2 },
    },
    status: 200,
    statusText: "OK",
    headers: {},
    config: { headers: new AxiosHeaders() },
  }));
  vi.spyOn(adminApi, "getMasterDataOptions").mockResolvedValue({
    data: [],
  } as Awaited<ReturnType<typeof adminApi.getMasterDataOptions>>);
  const download = vi.spyOn(exportCsv, "downloadCsv").mockImplementation(() => undefined);

  render(
    <MemoryRouter>
      <ConfirmationProvider>
        <Customers />
      </ConfirmationProvider>
    </MemoryRouter>,
  );

  const filters = within(screen.getByRole("group", { name: "customers.group.label" }));
  expect(filters.getAllByRole("button")).toHaveLength(6);
  expect(
    await filters.findByRole("button", { name: /customers\.group\.noOpportunity\s*1,234/ }),
  ).toBeTruthy();
  const signed = filters.getByRole("button", { name: /customers\.group\.signed\s*2/ });
  const row = within((await screen.findByText("North company")).closest("tr")!);
  expect(row.getByText("customers.group.signed")).toBeTruthy();
  expect(row.getByText("customers.status.Suspended")).toBeTruthy();

  await userEvent.click(signed);
  await waitFor(() =>
    expect(list).toHaveBeenLastCalledWith({
      page: 1,
      pageSize: 20,
      archived: false,
      group: "Signed",
    }),
  );
  expect(signed.getAttribute("aria-pressed")).toBe("true");
  await userEvent.click(screen.getByRole("button", { name: "common.exportExcel" }));
  await waitFor(() => expect(download).toHaveBeenCalledOnce());
  expect(list).toHaveBeenCalledWith({ page: 1, pageSize: 100, group: "Signed" });
  expect(list).toHaveBeenCalledWith({ page: 2, pageSize: 100, group: "Signed" });
  const csv = exportCsv.buildExcelCsv(download.mock.calls[0][0]);
  expect(csv).toContain("customers.group.label");
  expect(csv).toContain("North company");
  expect(csv).toContain("South company");
  expect(csv.match(/customers\.group\.signed/g)).toHaveLength(2);
  expect(csv.split("\r\n")).toHaveLength(3);
});

it("loads opportunities only in their customer detail tab and shows its actions without a page heading", async () => {
  vi.stubGlobal(
    "ResizeObserver",
    class {
      observe() {}
      disconnect() {}
    },
  );
  permissions.add(ADMIN_PERMS.customers);
  permissions.add(ADMIN_PERMS.opportunities);
  permissions.add(ADMIN_PERMS.opportunitiesManage);
  vi.spyOn(adminApi, "listCustomers").mockResolvedValue({
    data: { items: [customer], total: 1, page: 1, pageSize: 20 },
  } as Awaited<ReturnType<typeof adminApi.listCustomers>>);
  vi.spyOn(adminApi, "getCustomer").mockResolvedValue({
    data: customer,
  } as Awaited<ReturnType<typeof adminApi.getCustomer>>);
  vi.spyOn(adminApi, "listCustomerDocuments").mockResolvedValue({
    data: [],
  } as Awaited<ReturnType<typeof adminApi.listCustomerDocuments>>);
  vi.spyOn(adminApi, "getMasterDataOptions").mockResolvedValue({
    data: [],
  } as Awaited<ReturnType<typeof adminApi.getMasterDataOptions>>);
  const listOpportunities = vi.spyOn(adminApi, "listOpportunities").mockResolvedValue({
    data: { items: [], total: 0, page: 1, pageSize: 20 },
  } as Awaited<ReturnType<typeof adminApi.listOpportunities>>);

  render(
    <MemoryRouter initialEntries={["/admin/customers?open=1"]}>
      <ConfirmationProvider>
        <Customers />
      </ConfirmationProvider>
    </MemoryRouter>,
  );

  const dialog = within(await screen.findByTestId("customer-detail-dialog"));
  await userEvent.click(
    await dialog.findByRole("tab", { name: "customers.tab.projectsQuotesContracts" }),
  );
  expect(dialog.getByText("customers.tab.related.noProjectQuoteContractAccess")).toBeTruthy();
  expect(listOpportunities).not.toHaveBeenCalled();
  await userEvent.click(dialog.getByRole("tab", { name: "nav.opportunities" }));
  const panel = within(dialog.getByRole("tabpanel"));
  const actions = within(await panel.findByTestId("customer-opportunity-actions"));
  expect(actions.getByTestId("record-archived-view")).toBeTruthy();
  expect(actions.getByRole("button", { name: "opportunities.new" })).toBeTruthy();
  expect(panel.queryByRole("heading", { level: 1 })).toBeNull();
  expect(listOpportunities).toHaveBeenCalledWith(expect.objectContaining({ customerId: 1 }));
});
