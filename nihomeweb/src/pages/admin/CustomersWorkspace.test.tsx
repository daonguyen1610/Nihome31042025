import { cleanup, fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import type { ReactNode } from "react";
import { MemoryRouter, Route, Routes } from "react-router-dom";
import { afterEach, beforeEach, expect, it, vi } from "vitest";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { adminApi, type LeadResponse } from "@/services/adminApi";
import CustomersWorkspace from "./CustomersWorkspace";

vi.mock("@/components/layout/AdminLayout", () => ({
  default: ({ children }: { children: ReactNode }) => children,
}));
vi.mock("@/lib/i18n", () => {
  const t = (key: string) => key;
  return { useI18n: () => ({ t, lang: "en" }) };
});
vi.mock("@/hooks/usePermissions", () => ({
  usePermissions: () => ({ has: (code: string) => code === ADMIN_PERMS.leads }),
}));
vi.mock("@/store", () => ({ useAppSelector: () => 1 }));
vi.mock("@/components/ui/confirmation", () => ({ useConfirm: () => vi.fn() }));

beforeEach(() => {
  vi.stubGlobal(
    "ResizeObserver",
    class {
      observe() {}
      disconnect() {}
    },
  );
});

afterEach(() => {
  cleanup();
  vi.unstubAllGlobals();
  vi.restoreAllMocks();
});

it.each(["/admin/customers", "/admin/leads/7"])(
  "opens Leads for a Lead-only account at %s",
  async (path) => {
    const lead: LeadResponse = {
      id: 7,
      name: "Unlinked lead",
      sourceCode: "referral",
      segmentCode: "residential",
      status: "New",
      createdAt: "2026-12-01",
      updatedAt: "2026-12-01",
      rowVersion: "",
      activities: [],
    };
    const customers = vi.spyOn(adminApi, "listCustomers");
    const opportunities = vi.spyOn(adminApi, "listOpportunities");
    vi.spyOn(adminApi, "listLeads").mockResolvedValue({
      data: { items: [lead], total: 1, page: 1, pageSize: 20 },
    } as Awaited<ReturnType<typeof adminApi.listLeads>>);
    const getLead = vi.spyOn(adminApi, "getLead").mockResolvedValue({
      data: lead,
    } as Awaited<ReturnType<typeof adminApi.getLead>>);
    vi.spyOn(adminApi, "getMasterDataOptions").mockResolvedValue({
      data: [],
    } as Awaited<ReturnType<typeof adminApi.getMasterDataOptions>>);

    render(
      <MemoryRouter initialEntries={[path]}>
        <Routes>
          <Route path="/admin/customers" element={<CustomersWorkspace />} />
          <Route path="/admin/leads/:id" element={<CustomersWorkspace legacyLeadRoute />} />
        </Routes>
      </MemoryRouter>,
    );

    if (path.endsWith("/7")) {
      const dialog = within(await screen.findByRole("dialog"));
      expect(await dialog.findByText(lead.name)).toBeTruthy();
      expect(getLead).toHaveBeenCalledWith(7);
      fireEvent.keyDown(document, { key: "Escape" });
      await waitFor(() => expect(screen.queryByRole("dialog")).toBeNull());
    }
    const tabs = within(screen.getByRole("tablist", { name: "nav.customers" }));
    expect(tabs.getAllByRole("tab")).toHaveLength(1);
    expect(tabs.getByRole("tab", { name: "customers.tabs.leads", selected: true })).toBeTruthy();
    const panel = within(screen.getByRole("tabpanel"));
    expect(await panel.findByText(lead.name)).toBeTruthy();
    expect(panel.getByRole("heading", { name: "leads.title" })).toBeTruthy();
    expect(customers).not.toHaveBeenCalled();
    expect(opportunities).not.toHaveBeenCalled();
  },
);
