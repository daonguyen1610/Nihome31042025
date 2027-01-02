import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { cleanup, fireEvent, render, screen, within } from "@testing-library/react";
import { MemoryRouter } from "react-router-dom";
import { afterEach, expect, it, vi } from "vitest";
import { adminApi, type CostPlanLine, type CostPlanReport } from "@/services/adminApi";
import { CostPlanPanel } from "./CostPlanPanel";

vi.mock("@/hooks/usePermissions", () => ({ usePermissions: () => ({ has: () => true }) }));
vi.mock("@/lib/i18n", () => {
  const t = (key: string) => key;
  return { useI18n: () => ({ t, lang: "en" }) };
});

afterEach(() => {
  cleanup();
  vi.restoreAllMocks();
});

const steel: CostPlanLine = {
  itemCode: "ST-01",
  description: "Steel",
  unit: "t",
  sheetName: "Structure",
  groupName: "Frame",
  kind: "Boq",
  originalQuantity: 100,
  currentQuantity: 110,
  unconfirmedQuantity: 10,
  unitPrice: 1200,
  currentAmount: 132000,
  boughtQuantity: 60,
  pendingQuantity: 20,
  percent: 54.5,
  projectedAmount: 72000,
  overPlan: false,
  mixedSources: false,
  partialPrice: false,
  basis: null,
  contracts: null,
};

function renderPlan(overrides: Partial<CostPlanReport>, quantitiesOnly = false) {
  const data: CostPlanReport = {
    state: "Ready",
    projectCode: "PJ-01",
    projectName: "Factory",
    originalAmount: 120000,
    currentAmount: 132000,
    unconfirmedAmount: 12000,
    projectedAmount: 72000,
    usdVndRate: 25000,
    staleMrBoq: false,
    lines: [steel],
    unallocated: [],
    ...overrides,
  };
  vi.spyOn(adminApi, "getCostPlan").mockResolvedValue({ data } as Awaited<
    ReturnType<typeof adminApi.getCostPlan>
  >);
  render(
    <MemoryRouter>
      <QueryClientProvider client={new QueryClient()}>
        <CostPlanPanel projectId={1} quantitiesOnly={quantitiesOnly} />
      </QueryClientProvider>
    </MemoryRouter>,
  );
}

it.each(["NoContract", "NoApprovedBoq", "OtherTemplate"] as const)(
  "explains %s without showing a table",
  async (state) => {
    renderPlan({ state });
    await screen.findByText(`costPlan.state.${state}`);
    expect(screen.queryByRole("table")).toBeNull();
  },
);

it("keeps items bought against a zero plan when filtering by overPlan", async () => {
  renderPlan({
    lines: [
      steel,
      {
        ...steel,
        itemCode: "CU-02",
        description: "Copper",
        currentQuantity: 0,
        currentAmount: 0,
        percent: null,
        overPlan: true,
      },
    ],
  });
  await screen.findByText("ST-01");
  const filter = screen.getByRole("checkbox", { name: "costPlan.onlyOver" });
  fireEvent.click(filter);
  expect(screen.queryByText("ST-01")).toBeNull();
  expect(screen.getByText("CU-02")).toBeTruthy();
  expect(screen.getByText("costPlan.warning.over")).toBeTruthy();
  fireEvent.click(filter);
  expect(screen.getByText("ST-01")).toBeTruthy();
});

it("groups BOQ items before variations and outside items, summing only money", async () => {
  renderPlan({
    lines: [
      { ...steel, kind: "Outside", itemCode: "OT-01", currentAmount: null },
      steel,
      { ...steel, kind: "Variation", itemCode: "VO-01" },
      { ...steel, unit: "kg", currentAmount: 1000, projectedAmount: 500 },
    ],
  });
  const table = within(await screen.findByRole("table"));
  expect(table.getAllByRole("rowheader").map((cell) => cell.textContent)).toEqual([
    "Structure / Frame",
    "costPlan.group.variation",
    "costPlan.group.outside",
  ]);
  const subtotal = table.getByRole("row", { name: /Structure/ });
  expect(
    within(subtotal)
      .getAllByRole("cell")
      .map((cell) => cell.textContent),
  ).toEqual(["133,000 ₫", "", "72,500 ₫"]);
});

it("hides expected totals and columns and explains quantity-only warnings", async () => {
  renderPlan({ projectedAmount: null, lines: [{ ...steel, projectedAmount: null }] });
  await screen.findByText("costPlan.hidden");
  expect(screen.queryByText("costPlan.column.projected")).toBeNull();
  fireEvent.click(screen.getByText("ST-01"));
  expect(within(await screen.findByRole("dialog")).getByText("costPlan.noAccess")).toBeTruthy();
});

it("uses the same cost-plan quantities and drill-down in Resource control", async () => {
  renderPlan({ lines: [{ ...steel, overPlan: true }] }, true);
  const table = within(
    await screen.findByRole("table", { name: "procurement.tabs.resourceControl" }),
  );
  expect(table.getAllByRole("columnheader").map((header) => header.textContent)).toEqual(
    ["code", "description", "unit", "current", "bought", "pending", "percent"].map(
      (key) => `costPlan.column.${key}`,
    ),
  );
  const row = within(table.getByRole("row", { name: /ST-01/ }));
  expect(row.getByText("54.5%")).toBeTruthy();
  expect(row.getByText("costPlan.warning.over")).toBeTruthy();
  expect(screen.queryByRole("button", { name: "costPlan.export" })).toBeNull();
  fireEvent.click(row.getByRole("button", { name: "ST-01" }));
  expect(await screen.findByRole("dialog")).toBeTruthy();
});
