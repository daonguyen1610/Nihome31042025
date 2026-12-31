// @vitest-environment jsdom
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { cleanup, render, screen, within } from "@testing-library/react";
import { MemoryRouter } from "react-router-dom";
import { afterEach, expect, it, vi } from "vitest";

import { ADMIN_PERMS } from "@/lib/adminPermissions";
import type {
  ContractPaymentMilestoneResponse,
  ContractReceiptResponse,
  ContractResponse,
} from "@/services/adminApi";

import MilestoneReceipts from "../contracts/ContractReceipts";
import VouchersPage from "./VouchersPage";

const permissions = vi.hoisted(() => ({ codes: [] as string[] }));
const line = (sourceId: number, extra: object) => ({
  date: "2026-05-01",
  kind: "Receipt",
  counterparty: "Tân Phúc",
  contractId: 1,
  contractNumber: "HD-1",
  projectId: 5,
  projectCode: "DA-5",
  projectName: "Nhà xưởng",
  amount: 100,
  currency: "VND",
  amountVnd: 100,
  unverified: false,
  beforeOpening: false,
  sourceId,
  sourceCode: `PT-${sourceId}`,
  ...extra,
});

vi.mock("@/lib/i18n", () => ({ useI18n: () => ({ t: (key: string) => key, lang: "vi" }) }));
vi.mock("@/store", () => ({ useAppSelector: () => 1 }));
vi.mock("@/components/layout/AdminLayout", () => ({
  default: ({ children }: { children: React.ReactNode }) => children,
}));
vi.mock("@/components/admin/finance/FinanceTabs", () => ({ FinanceTabs: () => null }));
vi.mock("@/hooks/useUiError", () => ({ useUiError: () => () => "error" }));
vi.mock("@/hooks/usePermissions", () => ({
  usePermissions: () => ({ has: (code: string) => permissions.codes.includes(code) }),
}));
vi.mock("@/services/admin/financeApi", () => ({
  financeApi: {
    vouchers: async () => ({
      data: [
        line(1, {}),
        line(2, { kind: "ReceiptReversal", beforeOpening: true, amountVnd: 30 }),
        line(3, { projectId: null, projectName: null, amountVnd: 7 }),
      ],
    }),
  },
}));

afterEach(() => {
  cleanup();
  permissions.codes = [];
});

const show = () => {
  render(
    <QueryClientProvider client={new QueryClient()}>
      <MemoryRouter>
        <VouchersPage />
      </MemoryRouter>
    </QueryClientProvider>,
  );
};

it("splits the total into parts that add up, and hides entry without the right", async () => {
  show();
  const totals = within(await screen.findByRole("table"));
  const cells = (name: string) =>
    totals.getByRole("row", { name: new RegExp(name) }).textContent?.replace(/\D+/g, " ");

  expect(cells("vouchers.part.counted")).toContain("100");
  expect(cells("vouchers.part.beforeOpening")).toContain("30");
  expect(cells("vouchers.part.unassigned")).toContain("7");
  expect(cells("vouchers.part.total")).toContain("137");
  expect(screen.getByText(/PT-1/)).toBeTruthy();
  expect(screen.queryByRole("link", { name: "PT-1" })).toBeNull();
  expect(screen.queryByRole("button", { name: /vouchers.entry/ })).toBeNull();
});

it("links ordinary and reversed receipts to their own destinations", async () => {
  permissions.codes = [ADMIN_PERMS.contracts, ADMIN_PERMS.financeCashFlow];
  show();

  expect((await screen.findByRole("link", { name: "PT-1" })).getAttribute("href")).toBe(
    "/admin/contracts/1?tab=schedule&receipt=receipt-1",
  );
  expect(screen.getByRole("link", { name: "PT-2" }).getAttribute("href")).toBe(
    "/admin/contracts/1?tab=schedule&receipt=reversal-2",
  );
});

it("focuses the requested reversal once the contract receipts load", () => {
  const receipt = {
    id: 2,
    contractPaymentMilestoneId: 7,
    receivedOn: "2026-05-01",
    reversedOn: "2026-05-02",
    reference: "PT-2",
    amount: 30,
    currency: "VND",
  } as ContractReceiptResponse;
  const showReceipt = (items: ContractReceiptResponse[]) => (
    <MilestoneReceipts
      contract={{ status: "Signed", currency: "VND" } as ContractResponse}
      milestone={{ id: 7 } as ContractPaymentMilestoneResponse}
      receipts={{ items, error: null, reload: async () => {} }}
      target="reversal-2"
      onChanged={async () => {}}
    />
  );
  const { rerender } = render(showReceipt([]));
  rerender(showReceipt([receipt]));
  expect(document.activeElement).toBe(screen.getByText("cashFlow.reversedNote"));
});
