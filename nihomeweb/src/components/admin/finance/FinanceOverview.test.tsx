// @vitest-environment jsdom
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { cleanup, fireEvent, render, screen, within } from "@testing-library/react";
import { MemoryRouter } from "react-router-dom";
import { afterEach, expect, it, vi } from "vitest";

import { FinanceOverview } from "./FinanceOverview";

const row = (contractId: number, remainingVnd: number | null) => ({
  contractId,
  contractNumber: `HD-${contractId}`,
  counterparty: "Thép Việt",
  projectCode: null,
  projectName: null,
  status: "InProgress",
  signedValueVnd: 1000,
  performedQsVnd: null,
  performedReceiptVnd: null,
  remainingVnd,
  overdueVnd: null,
  dueSoonVnd: null,
  notScheduledVnd: null,
  liquidatedWithMoney: false,
  pendingReadyVnd: null,
  pendingApprovedVnd: null,
  paidByHandWithoutRequest: null,
});

vi.mock("@/lib/i18n", () => ({
  useI18n: () => ({
    t: (key: string, params?: { count?: string; amount?: string }) =>
      key === "financeOverview.liquidatedTotal" ? `${params?.count} / ${params?.amount}` : key,
  }),
}));
vi.mock("@/store", () => ({ useAppSelector: () => 1 }));
vi.mock("@/hooks/useUiError", () => ({ useUiError: () => () => "error" }));
vi.mock("@/hooks/usePermissions", () => ({
  usePermissions: () => ({
    has: (code: string) => ["crm.contracts.view", "crm.contracts.view.all"].includes(code),
  }),
}));
vi.mock("@/services/admin/financeApi", () => ({
  financeApi: {
    contractOverview: async () => ({
      data: {
        usdVndRate: 25000,
        directions: [
          {
            direction: "Downstream",
            rows: [
              { ...row(1, 900), liquidatedWithMoney: true },
              { ...row(2, null), performedReceiptVnd: 0 },
            ],
          },
        ],
      },
    }),
  },
}));

afterEach(cleanup);

it("lists exactly the contracts behind a figure and hides what may not be seen", async () => {
  render(
    <QueryClientProvider client={new QueryClient()}>
      <MemoryRouter>
        <FinanceOverview />
      </MemoryRouter>
    </QueryClientProvider>,
  );

  fireEvent.click(await screen.findByRole("button", { name: /financeOverview.figure.payable/ }));
  const dialog = within(await screen.findByRole("dialog"));

  expect(dialog.getByRole("link", { name: "HD-1" })).toBeTruthy();
  expect(dialog.queryByRole("link", { name: "HD-2" })).toBeNull();
  expect(screen.queryByText("financeOverview.figure.pendingReady")).toBeNull();
  expect(screen.queryByText("financeOverview.cashTitle")).toBeNull();
});

it("names a missing source, keeps a reported zero and counts liquidated contracts", async () => {
  render(
    <QueryClientProvider client={new QueryClient()}>
      <MemoryRouter>
        <FinanceOverview />
      </MemoryRouter>
    </QueryClientProvider>,
  );

  const performedQs = (await screen.findByText("financeOverview.figure.performedQs")).closest(
    "li",
  )!;
  expect(within(performedQs).getByText("financeOverview.figure.noPerformed")).toBeTruthy();
  expect(screen.getByText(/^1 \/ 900/)).toBeTruthy();
  const recorded = screen.getByRole("button", { name: /financeOverview.figure.performedReceipt/ });
  expect(within(recorded).getByText("0 ₫")).toBeTruthy();
  fireEvent.click(recorded);
  expect(
    within(await screen.findByRole("dialog")).getByRole("link", { name: "HD-2" }),
  ).toBeTruthy();
});
