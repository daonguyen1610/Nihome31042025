import { cleanup, render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { Suspense, type ReactNode } from "react";
import { MemoryRouter, Route, Routes } from "react-router-dom";
import { afterEach, beforeEach, expect, it, vi } from "vitest";
import QuoteRateFields from "@/components/admin/QuoteRateFields";
import { ConfirmationProvider } from "@/components/ui/confirmation";
import api from "@/lib/api";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { adminApi, type QuoteListItemResponse } from "@/services/adminApi";
import AdminQuotes from "./Quotes";
import QuotesWorkspace from "./QuotesWorkspace";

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
vi.mock("@/hooks/useOnBehalfDecisions", () => ({
  useOnBehalfDecisions: () => () => null,
}));
vi.mock("@/store", () => ({ useAppSelector: () => 7 }));

const permissions = new Set<string>();
vi.mock("@/hooks/usePermissions", () => ({
  usePermissions: () => ({ has: (code: string) => permissions.has(code) }),
}));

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
  permissions.clear();
  vi.unstubAllGlobals();
  vi.restoreAllMocks();
});

it.each([
  { quoteAccess: false, active: "materialRates.tabs.rates", tabs: ["materialRates.tabs.rates"] },
  { quoteAccess: true, active: "nav.quotes", tabs: ["nav.quotes", "materialRates.tabs.rates"] },
])(
  "opens the first permitted tab with quote access set to $quoteAccess",
  async ({ quoteAccess, active, tabs }) => {
    if (quoteAccess) permissions.add(ADMIN_PERMS.quotes);
    permissions.add(ADMIN_PERMS.materialRates);
    const listQuotes = vi.spyOn(adminApi, "listQuotes").mockRejectedValue(new Error("Offline"));
    const listRates = vi
      .spyOn(adminApi, "listMaterialRateCatalogs")
      .mockRejectedValue(new Error("Offline"));

    render(
      <MemoryRouter initialEntries={["/admin/quotes"]}>
        <ConfirmationProvider>
          <Suspense>
            <Routes>
              <Route path="/admin/quotes" element={<QuotesWorkspace />} />
              <Route
                path="/admin/material-rates/investment"
                element={<QuotesWorkspace section="investment" />}
              />
            </Routes>
          </Suspense>
        </ConfirmationProvider>
      </MemoryRouter>,
    );

    const tabList = await screen.findByRole("tablist", { name: "nav.quotes" });
    expect(
      within(tabList)
        .getAllByRole("tab")
        .map((tab) => tab.textContent),
    ).toEqual(tabs);
    expect(within(tabList).getByRole("tab", { selected: true, name: active })).toBeTruthy();
    if (quoteAccess) {
      await waitFor(() => expect(listQuotes).toHaveBeenCalled());
      expect(listRates).not.toHaveBeenCalled();
      const quoteTab = within(tabList).getByRole("tab", { name: "nav.quotes" });
      const ratesTab = within(tabList).getByRole("tab", { name: "materialRates.tabs.rates" });
      quoteTab.focus();
      await userEvent.keyboard("{ArrowRight}");
      await screen.findByTestId("material-rates-page");
      expect(ratesTab.getAttribute("aria-selected")).toBe("true");
      expect(document.activeElement).toBe(ratesTab);
    } else {
      await screen.findByText("Request failed");
      expect(listRates).toHaveBeenCalled();
      expect(listQuotes).not.toHaveBeenCalled();
    }
  },
);

it("opens the investment catalog with a link back to the quote being edited", () => {
  permissions.add(ADMIN_PERMS.materialRates);
  vi.spyOn(adminApi, "listMaterialRateCatalogs").mockImplementation(() => new Promise(() => {}));
  render(
    <MemoryRouter initialEntries={["/admin/quotes/7?source=pricing"]}>
      <QuoteRateFields canOverride={false} onChange={vi.fn()} />
    </MemoryRouter>,
  );
  const link = screen.getByRole("link", { name: "quotes.rate.manageCatalogs" });
  expect(link.getAttribute("href")).toBe(
    "/admin/material-rates/investment?returnTo=%2Fadmin%2Fquotes%2F7%3Fsource%3Dpricing",
  );
});

it("hides quote writes in the archive and gates restore and purge separately", async () => {
  permissions.add(ADMIN_PERMS.quotesManage);
  permissions.add(ADMIN_PERMS.quotesArchive);
  permissions.add(ADMIN_PERMS.quotesRestore);

  const quote: QuoteListItemResponse = {
    id: 1,
    code: "Q-01",
    opportunityId: 2,
    ownerUserId: 7,
    version: 1,
    method: "Boq",
    currency: "VND",
    grandTotal: 100,
    status: "Draft",
    validUntil: "2099-01-01",
    expiryReminderDays: 7,
    isExpiringSoon: false,
    updatedAt: "2026-12-01",
    rowVersion: "version",
  };
  const archived = {
    ...quote,
    archivedAt: "2026-12-01",
    archiveReason: "Duplicate",
    restoreUntil: "2099-01-01",
  };
  const approved = { ...archived, id: 3, code: "Q-03", status: "Approved" as const };
  const listQuotes = vi.spyOn(adminApi, "listQuotes").mockImplementation(async (params) => {
    const items = params?.archived ? [archived, approved] : [quote];
    return { data: { items, total: items.length, page: 1, pageSize: 20 } } as Awaited<
      ReturnType<typeof adminApi.listQuotes>
    >;
  });
  const page = (
    <MemoryRouter>
      <AdminQuotes />
    </MemoryRouter>
  );
  const { rerender } = render(page);
  await screen.findByRole("button", { name: "recordArchive.action.archive" });
  expect(screen.getAllByRole("button", { name: "quotes.action.submit" }).length).toBeGreaterThan(0);

  await userEvent.click(screen.getByRole("button", { name: "recordArchive.viewArchived" }));
  const draftRow = within(await screen.findByRole("row", { name: /Q-01/ }));
  const approvedRow = within(screen.getByRole("row", { name: /Q-03/ }));
  expect(listQuotes).toHaveBeenLastCalledWith(expect.objectContaining({ archived: true }));
  expect(draftRow.getByRole("button", { name: "recordArchive.action.restore" })).toBeTruthy();
  expect(draftRow.queryByRole("button", { name: "deletionImpact.confirm" })).toBeNull();
  expect(approvedRow.queryByRole("button", { name: "recordArchive.action.restore" })).toBeNull();
  expect(screen.queryByRole("button", { name: "quotes.new" })).toBeNull();
  expect(screen.queryByRole("button", { name: "quotes.action.submit" })).toBeNull();
  expect(screen.queryByRole("link", { name: "common.edit" })).toBeNull();
  expect(screen.queryByRole("button", { name: "recordArchive.action.archive" })).toBeNull();

  permissions.delete(ADMIN_PERMS.quotesRestore);
  permissions.add(ADMIN_PERMS.quotesPurge);
  rerender(
    <MemoryRouter>
      <AdminQuotes />
    </MemoryRouter>,
  );
  expect(draftRow.queryByRole("button", { name: "recordArchive.action.restore" })).toBeNull();
  expect(draftRow.getByRole("button", { name: "deletionImpact.confirm" })).toBeTruthy();
  expect(approvedRow.getByRole("button", { name: "deletionImpact.confirm" })).toBeTruthy();

  const preview = vi.spyOn(api, "get").mockResolvedValue({
    data: {
      resourceType: "Quote",
      resourceId: archived.id,
      resourceLabel: archived.code,
      requiredConfirmation: archived.code,
      planToken: "plan",
      canDelete: true,
      totalAffected: 0,
      items: [],
    },
  });
  const purge = vi.spyOn(api, "delete").mockResolvedValue({
    status: 202,
    data: {
      operationId: "pending-purge",
      status: "Processing",
      isComplete: false,
      requiresManualAction: false,
    },
  });
  await userEvent.click(draftRow.getByRole("button", { name: "deletionImpact.confirm" }));
  const dialog = within(await screen.findByRole("alertdialog"));
  await userEvent.type(await dialog.findByRole("textbox"), archived.code);
  await userEvent.click(dialog.getByRole("button", { name: "deletionImpact.confirm" }));
  expect(preview).toHaveBeenCalledWith("/quotes/1/deletion-impact");
  expect(purge).toHaveBeenCalledWith("/quotes/1", {
    headers: { "If-Match": '"version"' },
    data: { confirmation: archived.code, planToken: "plan", rowVersion: archived.rowVersion },
  });
  expect(await dialog.findByText("deletionImpact.operation.processing")).toBeTruthy();
});
