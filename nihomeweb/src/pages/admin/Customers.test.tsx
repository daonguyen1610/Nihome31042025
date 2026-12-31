import { cleanup, render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { AxiosHeaders } from "axios";
import type { ReactNode } from "react";
import { MemoryRouter } from "react-router-dom";
import { afterEach, expect, it, vi } from "vitest";
import { ConfirmationProvider } from "@/components/ui/confirmation";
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
vi.mock("@/hooks/usePermissions", () => ({ usePermissions: () => ({ has: () => false }) }));
vi.mock("@/hooks/useResponsibleOptions", () => ({ useResponsibleOptions: () => [] }));

afterEach(() => {
  cleanup();
  vi.restoreAllMocks();
});

it("shows server groups and exports all pages under the selected group", async () => {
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
