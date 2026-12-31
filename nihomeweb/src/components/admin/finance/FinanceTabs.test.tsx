// @vitest-environment jsdom
import { cleanup, render, screen } from "@testing-library/react";
import { MemoryRouter } from "react-router-dom";
import { afterEach, expect, it, vi } from "vitest";

import { FinanceTabs } from "./FinanceTabs";
import { permittedTabs } from "./financeSections";

const permissions = new Set<string>();
vi.mock("@/lib/i18n", () => ({ useI18n: () => ({ t: (key: string) => key }) }));
vi.mock("@/hooks/usePermissions", () => ({
  usePermissions: () => ({ has: (code: string) => permissions.has(code) }),
}));

afterEach(() => {
  cleanup();
  permissions.clear();
});

it("needs the contract view permission on top of the direction", () => {
  const has = (code: string) => code === "crm.contracts.view.upstream.all";
  expect(permittedTabs("contracts", has)).toEqual([]);
});

it("shows only the tabs the person may open", () => {
  vi.stubGlobal(
    "ResizeObserver",
    class {
      observe() {}
      unobserve() {}
      disconnect() {}
    },
  );
  permissions.add("finance.cashflow.view").add("finance.periods.view");
  render(
    <MemoryRouter initialEntries={["/admin/finance/cash-flow"]}>
      <FinanceTabs section="cash" />
    </MemoryRouter>,
  );
  expect(screen.getAllByRole("tab").map((tab) => tab.textContent)).toEqual([
    "financeNav.tab.vouchers",
    "financeNav.tab.cashFlow",
    "financeNav.tab.control",
  ]);
});
