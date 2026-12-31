import { cleanup, render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { Suspense, type ReactNode } from "react";
import { MemoryRouter, Route, Routes } from "react-router-dom";
import { afterEach, beforeEach, expect, it, vi } from "vitest";
import QuoteRateFields from "@/components/admin/QuoteRateFields";
import { ConfirmationProvider } from "@/components/ui/confirmation";
import api from "@/lib/api";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import {
  adminApi,
  type QuoteCreationOptions,
  type QuoteListItemResponse,
} from "@/services/adminApi";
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
      unobserve() {}
      disconnect() {}
    },
  );
  Element.prototype.scrollIntoView = vi.fn();
});

afterEach(() => {
  cleanup();
  permissions.clear();
  vi.unstubAllGlobals();
  vi.restoreAllMocks();
});

const pickerCustomers = [
  { id: 1, name: "Customer A" },
  { id: 2, name: "Customer B" },
];
const pickerProjects = [
  { id: 10, name: "Project A", code: "P-A" },
  { id: 20, name: "Project B", code: "P-B" },
];
const pickerOpportunity = {
  id: 100,
  name: "Opportunity A",
  projectId: 10,
  projectName: "Project A",
  projectCode: "P-A",
};

function renderPicker(
  read: (
    params: Parameters<typeof adminApi.getQuoteCreationOptions>[0],
  ) => Partial<QuoteCreationOptions>,
  url = "/admin/quotes?create=1&method=calculated",
) {
  permissions.add(ADMIN_PERMS.quotesManage);
  vi.spyOn(adminApi, "listQuotes").mockResolvedValue({
    data: { items: [], total: 0, page: 1, pageSize: 20 },
  } as Awaited<ReturnType<typeof adminApi.listQuotes>>);
  vi.spyOn(adminApi, "getQuoteCreationOptions").mockImplementation(
    async (params) =>
      ({
        data: {
          customers: pickerCustomers,
          projects: pickerProjects,
          opportunities: [],
          customer: pickerCustomers.find((customer) => customer.id === params.customerId),
          canCreateOpportunity: false,
          ...read(params),
        },
      }) as Awaited<ReturnType<typeof adminApi.getQuoteCreationOptions>>,
  );
  render(
    <MemoryRouter initialEntries={[url]}>
      <AdminQuotes />
    </MemoryRouter>,
  );
}

async function choosePickerOption(field: string, name: string) {
  await userEvent.click(screen.getByTestId(field));
  await userEvent.click(await screen.findByRole("option", { name: new RegExp(name) }));
}

it("opens file upload first and submits a file without an opportunity or project", async () => {
  const create = vi.spyOn(adminApi, "createFileQuote").mockRejectedValue(new Error("Offline"));
  renderPicker(() => ({ opportunities: [] }), "/admin/quotes");
  await userEvent.click(
    (await screen.findAllByRole("button", { name: "quotes.create.upload" }))[0],
  );
  const dialog = within(screen.getByTestId("quote-create-dialog"));
  expect(dialog.getByRole("heading", { name: "quotes.create.upload" })).toBeTruthy();
  await choosePickerOption("quote-create-customer", "Customer A");
  const file = new File(["quote"], "quote.pdf", { type: "application/pdf" });
  await userEvent.upload(dialog.getByLabelText("quotes.documents.main *"), file);
  await userEvent.type(dialog.getByLabelText("quotes.field.projectNameText"), "Workshop");
  await userEvent.click(dialog.getByTestId("quote-create-save"));
  await waitFor(() =>
    expect(create).toHaveBeenCalledWith(
      expect.objectContaining({
        customerId: 1,
        file,
        projectNameText: "Workshop",
        opportunityId: undefined,
      }),
      expect.any(String),
    ),
  );
  expect(screen.queryByRole("tab", { name: "quotes.status.SentToCustomer" })).toBeNull();
  expect(screen.queryByRole("tab", { name: "quotes.status.Closed" })).toBeNull();
  await userEvent.click(dialog.getByRole("button", { name: "quotes.create.usePricing" }));
  expect(await dialog.findByTestId("quote-create-type")).toBeTruthy();
});

it("fills a sole eligible opportunity, then clears it when the project or customer changes", async () => {
  renderPicker(({ customerId, projectId }) => {
    if (projectId === 20)
      return {
        emptyReason: "gateRequired",
        blockers: [{ id: 101, name: "Pending Opportunity" }],
      };
    if (customerId === 1) return { opportunities: [pickerOpportunity] };
    if (customerId === 2)
      return {
        opportunities: [
          pickerOpportunity,
          { ...pickerOpportunity, id: 200, name: "Opportunity B" },
        ],
      };
    return {};
  });

  await choosePickerOption("quote-create-customer", "Customer A");
  expect(screen.getByTestId("quote-create-opportunity").textContent).toContain(
    "Opportunity A · Project A",
  );
  await choosePickerOption("quote-create-project", "Project B");
  expect(
    (
      await screen.findByRole("link", { name: "quotes.opportunityPicker.gateRequired" })
    ).getAttribute("href"),
  ).toBe("/admin/opportunities/101?tab=assessment");
  expect(screen.getByTestId("quote-create-opportunity").textContent).toContain(
    "quotes.opportunityPicker.placeholder",
  );
  await choosePickerOption("quote-create-customer", "Customer B");
  expect(screen.getByTestId("quote-create-project").textContent).toContain(
    "quotes.opportunityPicker.allProjects",
  );
  expect(screen.getByTestId("quote-create-opportunity").textContent).toContain(
    "quotes.opportunityPicker.placeholder",
  );
  await choosePickerOption("quote-create-opportunity", "Opportunity B");
  expect(screen.getByTestId("quote-create-opportunity").textContent).toContain(
    "Opportunity B · Project A",
  );
});

it.each([
  { emptyReason: "projectRequired", canCreateOpportunity: false, href: "/admin/opportunities/101" },
  {
    emptyReason: "noOpportunity",
    canCreateOpportunity: true,
    href: "/admin/opportunities/new?customerId=1",
  },
  { emptyReason: "noOpportunity", canCreateOpportunity: false, href: undefined },
  { emptyReason: "scope", canCreateOpportunity: false, href: undefined },
] as const)(
  "shows the next step for $emptyReason and create permission $canCreateOpportunity",
  async ({ emptyReason, canCreateOpportunity, href }) => {
    renderPicker(({ customerId }) =>
      customerId
        ? {
            emptyReason,
            canCreateOpportunity,
            blockers: emptyReason === "projectRequired" ? [{ id: 101, name: "No project" }] : [],
          }
        : {},
    );
    await choosePickerOption("quote-create-customer", "Customer A");
    const dialog = within(screen.getByTestId("quote-create-dialog"));
    if (href) {
      expect((await dialog.findByRole("link")).getAttribute("href")).toBe(href);
    } else {
      const key = emptyReason === "scope" ? "scope" : "createPermission";
      await dialog.findByText("quotes.opportunityPicker." + key);
      expect(dialog.queryByRole("link")).toBeNull();
    }
  },
);

it("uses the eligible opportunity in a create deep link even when its project has other opportunities", async () => {
  renderPicker(
    () => ({
      customer: pickerCustomers[0],
      opportunities: [pickerOpportunity, { ...pickerOpportunity, id: 200, name: "Opportunity B" }],
    }),
    "/admin/quotes?create=1&opportunityId=100",
  );
  await waitFor(() => {
    expect(screen.getByTestId("quote-create-customer").textContent).toContain("Customer A");
    expect(screen.getByTestId("quote-create-project").textContent).toContain("Project A");
    expect(screen.getByTestId("quote-create-opportunity").textContent).toContain("Opportunity A");
  });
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

it("asks the server again when the person types a customer name", async () => {
  renderPicker(() => ({}));
  await userEvent.click(await screen.findByTestId("quote-create-customer"));
  await userEvent.type(screen.getByPlaceholderText("customers.picker.search"), "Zed");
  await waitFor(() =>
    expect(adminApi.getQuoteCreationOptions).toHaveBeenCalledWith({ search: "Zed" }),
  );
});
