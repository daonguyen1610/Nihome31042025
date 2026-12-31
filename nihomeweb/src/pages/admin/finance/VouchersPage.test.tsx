// @vitest-environment jsdom
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { cleanup, render, screen, within } from "@testing-library/react";
import { MemoryRouter } from "react-router-dom";
import { afterEach, expect, it, vi } from "vitest";

import VouchersPage from "./VouchersPage";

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
vi.mock("@/hooks/usePermissions", () => ({ usePermissions: () => ({ has: () => false }) }));
vi.mock("@/services/admin/financeApi", () => ({
  financeApi: {
    vouchers: async () => ({
      data: [
        line(1, {}),
        line(2, { beforeOpening: true, amountVnd: 30 }),
        line(3, { projectId: null, projectName: null, amountVnd: 7 }),
      ],
    }),
  },
}));

afterEach(cleanup);

it("splits the total into parts that add up, and hides entry without the right", async () => {
  render(
    <QueryClientProvider client={new QueryClient()}>
      <MemoryRouter>
        <VouchersPage />
      </MemoryRouter>
    </QueryClientProvider>,
  );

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
