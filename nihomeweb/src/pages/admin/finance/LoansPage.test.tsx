// @vitest-environment jsdom
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { act, cleanup, fireEvent, render, screen, waitFor } from "@testing-library/react";
import { MemoryRouter } from "react-router-dom";
import { afterEach, expect, it, vi } from "vitest";

import { applyDisplaySettings } from "@/lib/displaySettings";

import LoansPage from "./LoansPage";

const permissions = vi.hoisted(() => ({ codes: [] as string[] }));
const reverse = vi.hoisted(() => vi.fn(async () => ({})));
const addDrawdown = vi.hoisted(() => vi.fn(async () => ({})));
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

vi.mock("@/lib/i18n", () => ({
  useI18n: () => ({
    t: (key: string, params?: { amount: string }) => (params ? `${key} ${params.amount}` : key),
    lang: "vi",
  }),
}));
vi.mock("@/components/layout/AdminLayout", () => ({
  default: ({ children }: { children: React.ReactNode }) => children,
}));
vi.mock("@/hooks/useUiError", () => ({ useUiError: () => () => "error" }));
vi.mock("@/hooks/usePermissions", () => ({
  usePermissions: () => ({ has: (code: string) => permissions.codes.includes(code) }),
}));
vi.mock("@/services/admin/financeApi", () => ({
  loansApi: {
    addDrawdown,
    reverse,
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
  applyDisplaySettings({});
});

const show = (client = new QueryClient()) =>
  render(
    <QueryClientProvider client={client}>
      <MemoryRouter initialEntries={["/admin/finance/loans"]}>
        <LoansPage />
      </MemoryRouter>
    </QueryClientProvider>,
  );

const openLoan = async () => fireEvent.click(await screen.findByRole("button", { name: /VAY-1/ }));

it("gives a viewer the figures and no write action", async () => {
  applyDisplaySettings({ currency: "USD" });
  show();

  expect(await screen.findByText("500 ₫")).toBeTruthy();
  await openLoan();

  expect(await screen.findByText("KU-1")).toBeTruthy();
  expect(screen.queryByRole("button", { name: /loans.(create|repay|reverse|settle)/ })).toBeNull();
});

it("previews the full excess and reverses using the version shown when opened", async () => {
  permissions.codes = ["finance.corrections.reverse"];
  const client = new QueryClient();
  show(client);
  await openLoan();
  await screen.findByText("KU-1");

  const key = ["loan", loan.id];
  const original = client.getQueryData<{ loan: typeof loan; rowVersion: string }>(key)!;
  act(() =>
    client.setQueryData(key, {
      ...original,
      loan: { ...loan, amount: 400, available: 0 },
    }),
  );
  await waitFor(() => expect(screen.getByText("400 VND")).toBeTruthy());
  fireEvent.click(screen.getByRole("button", { name: "loans.reverse" }));
  expect(screen.getByText(/loans.reverseOutstanding 600 VND/).textContent).toContain("200 VND");

  act(() =>
    client.setQueryData(key, {
      ...original,
      loan: { ...loan, lender: "Updated lender" },
      rowVersion: "new-version",
    }),
  );
  await screen.findByRole("heading", { name: /Updated lender/ });
  fireEvent.change(screen.getByLabelText(/loans.field.reason/), {
    target: { value: "Correction" },
  });
  fireEvent.click(screen.getByRole("button", { name: "loans.reverse" }));
  expect(reverse).toHaveBeenCalledWith(
    3,
    expect.objectContaining({ rowVersion: original.rowVersion }),
  );
});

it("lets the reverser undo a repayment without the right to record one", async () => {
  permissions.codes = ["finance.corrections.reverse"];
  show();

  await openLoan();

  expect(await screen.findByRole("button", { name: "loans.reverse" })).toBeTruthy();
  expect(screen.queryByRole("button", { name: "loans.repay" })).toBeNull();
});

it("requires a note only when opening repaid principal is positive", async () => {
  permissions.codes = ["finance.loans.manage"];
  show();
  await openLoan();

  fireEvent.click(await screen.findByRole("button", { name: "loans.addDrawdown" }));
  const note = screen.getByRole("textbox", { name: /loans.field.openingNote/ });
  expect(note.hasAttribute("required")).toBe(false);
  for (const [field, value] of Object.entries({
    number: "KU-2",
    amount: "1,500",
    receivedOn: "2026-02-02",
    maturesOn: "2026-08-02",
    openingPrincipalPaid: "1,000",
  })) {
    fireEvent.change(document.getElementById(`loan-${field}`)!, { target: { value } });
  }

  expect(note.hasAttribute("required")).toBe(true);
  fireEvent.change(note, { target: { value: " " } });
  fireEvent.click(screen.getByRole("button", { name: "loans.saveDrawdown" }));
  expect(screen.getByRole("alert").textContent).toContain("loans.error.required");
  expect(addDrawdown).not.toHaveBeenCalled();

  fireEvent.change(note, { target: { value: "Bank statement" } });
  fireEvent.click(screen.getByRole("button", { name: "loans.saveDrawdown" }));
  expect(addDrawdown).toHaveBeenCalledWith(
    loan.id,
    expect.objectContaining({ openingPrincipalPaid: 1000, openingNote: "Bank statement" }),
  );
});
