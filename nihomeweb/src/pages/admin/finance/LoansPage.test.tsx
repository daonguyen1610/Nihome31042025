// @vitest-environment jsdom
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { cleanup, fireEvent, render, screen } from "@testing-library/react";
import { MemoryRouter } from "react-router-dom";
import { afterEach, expect, it, vi } from "vitest";

import LoansPage from "./LoansPage";

const permissions = vi.hoisted(() => ({ codes: [] as string[] }));
const loan = {
  id: 4,
  number: "VAY-1",
  lender: "Ngân hàng A",
  signedOn: "2026-01-05",
  method: "CreditLine",
  amount: 1000,
  currency: "VND",
  expiresOn: "2027-01-05",
  status: "Active",
  followerName: null,
  received: 600,
  principalPaid: 100,
  outstanding: 500,
  available: 500,
  overLimit: false,
  overdue: 50,
  dueSoon: 0,
  nextDueOn: null,
  nextDueAmount: 0,
};

vi.mock("@/lib/i18n", () => ({ useI18n: () => ({ t: (key: string) => key, lang: "vi" }) }));
vi.mock("@/components/layout/AdminLayout", () => ({
  default: ({ children }: { children: React.ReactNode }) => children,
}));
vi.mock("@/hooks/useUiError", () => ({ useUiError: () => () => "error" }));
vi.mock("@/hooks/usePermissions", () => ({
  usePermissions: () => ({ has: (code: string) => permissions.codes.includes(code) }),
}));
vi.mock("@/services/admin/financeApi", () => ({
  loansApi: {
    list: async () => ({
      data: { items: [loan], outstandingVnd: 500, dueSoonVnd: 0, overdueVnd: 50 },
    }),
    history: async () => ({ data: [] }),
    get: async () => ({
      data: {
        loan,
        purpose: "Vốn lưu động",
        rowVersion: "AAAAAAAAAAE=",
        files: [],
        drawdowns: [
          {
            id: 9,
            number: "KU-1",
            receivedOn: "2026-02-01",
            maturesOn: "2026-08-01",
            amount: 600,
            openingPrincipalPaid: 0,
            principalPaid: 100,
            interestPaid: 0,
            outstanding: 500,
            unscheduled: 500,
            scheduledInterest: 0,
            overduePrincipal: 50,
            overdueInterest: 0,
            cancelled: false,
            nextDue: null,
            schedule: [],
            repayments: [
              { id: 3, paidOn: "2026-03-01", principal: 100, interest: 0, bankReference: "UNC-1" },
            ],
          },
        ],
      },
    }),
  },
}));

afterEach(() => {
  cleanup();
  permissions.codes = [];
});

const show = () =>
  render(
    <QueryClientProvider client={new QueryClient()}>
      <MemoryRouter initialEntries={["/admin/finance/loans"]}>
        <LoansPage />
      </MemoryRouter>
    </QueryClientProvider>,
  );

const openLoan = async () => fireEvent.click(await screen.findByRole("button", { name: /VAY-1/ }));

it("gives a viewer the figures and no write action", async () => {
  show();

  await openLoan();

  expect(await screen.findByText("KU-1")).toBeTruthy();
  expect(screen.queryByRole("button", { name: /loans.(create|repay|reverse|settle)/ })).toBeNull();
});

it("lets the reverser undo a repayment without the right to record one", async () => {
  permissions.codes = ["finance.corrections.reverse"];
  show();

  await openLoan();

  expect(await screen.findByRole("button", { name: "loans.reverse" })).toBeTruthy();
  expect(screen.queryByRole("button", { name: "loans.repay" })).toBeNull();
});
