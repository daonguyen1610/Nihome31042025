import { cleanup, fireEvent, render, screen, waitFor } from "@testing-library/react";
import type { ReactNode } from "react";
import { MemoryRouter } from "react-router-dom";
import { afterEach, beforeEach, expect, it, vi } from "vitest";
import { variationOrdersApi } from "@/services/variationOrdersApi";
import { formatMoney } from "@/lib/displaySettings";
import { BchQsPage } from "./BchQsPage";

vi.mock("./ConstructionWorkspaceShell", () => ({
  ConstructionWorkspaceShell: ({
    children,
  }: {
    children: (scope: { projectId: number; browse: boolean }) => ReactNode;
  }) => children({ projectId: 1, browse: false }),
}));
vi.mock("@/hooks/usePermissions", () => ({ usePermissions: () => ({ has: () => true }) }));
vi.mock("@/hooks/useOnBehalfDecisions", () => ({ useOnBehalfDecisions: () => () => null }));
vi.mock("@/store", () => ({ useAppSelector: () => undefined }));
vi.mock("@/hooks/useUiError", () => {
  const uiError = () => "Request failed";
  return { useUiError: () => uiError };
});
vi.mock("@/lib/i18n", () => {
  const t = (key: string, values?: { itemCode?: string }) =>
    values?.itemCode ? `${key} ${values.itemCode}` : key;
  return { useI18n: () => ({ t, lang: "en" }) };
});

// Radix Checkbox measures itself inside a form; jsdom has no ResizeObserver.
vi.stubGlobal(
  "ResizeObserver",
  class {
    observe() {}
    unobserve() {}
    disconnect() {}
  },
);

const type = (label: string, value: string) =>
  fireEvent.change(screen.getByLabelText(label), { target: { value } });
const save = () => fireEvent.click(screen.getByRole("button", { name: "common.save" }));
const sentPrice = () => vi.mocked(variationOrdersApi.create).mock.lastCall?.[1].lines[0]?.unitPrice;

const boqLine = (id: number, itemCode: string, budgetUnitPrice: number) => ({
  id,
  itemCode,
  description: itemCode,
  unit: "m3",
  approvedQuantity: 10,
  budgetUnitPrice,
  committedQuantity: 0,
});

/** The BOQ button adds the first BOQ line of the project. */
async function openForm(firstLine: ReturnType<typeof boqLine>) {
  vi.spyOn(variationOrdersApi, "references").mockResolvedValue({
    data: {
      contracts: [{ id: 5, contractNumber: "HD-01", customerName: "An Phú" }],
      boqRevisionId: 3,
      boqRevisionNumber: 1,
      boqLines: [firstLine],
      approvalLimit: null,
      projectManagerUserId: null,
    },
  } as Awaited<ReturnType<typeof variationOrdersApi.references>>);
  render(
    <MemoryRouter initialEntries={["/commercial?tab=variationOrders"]}>
      <BchQsPage />
    </MemoryRouter>,
  );
  fireEvent.click(await screen.findByRole("button", { name: "variationOrders.new" }));
  type("variationOrders.field.title", "Mở rộng móng");
  type("variationOrders.field.reason", "Địa chất khác hồ sơ khảo sát");
}

beforeEach(() => {
  vi.spyOn(variationOrdersApi, "list").mockResolvedValue({
    data: [],
    headers: { "x-total-count": "0" },
  } as unknown as Awaited<ReturnType<typeof variationOrdersApi.list>>);
  vi.spyOn(variationOrdersApi, "create").mockRejectedValue(new Error("stop after the request"));
});

afterEach(() => {
  cleanup();
  vi.restoreAllMocks();
});

it("asks for a price above zero on a new item", async () => {
  await openForm(boqLine(1, "CONCRETE", 1_000_000));
  fireEvent.click(screen.getByRole("button", { name: "variationOrders.addNewItem" }));
  type("variationOrders.line.code", "DRAIN");
  type("variationOrders.line.description", "Rãnh thoát nước");
  type("variationOrders.line.unit", "m");
  type("variationOrders.line.delta", "6");

  for (const price of ["", "0", "0.00001"]) {
    type("variationOrders.line.price", price);
    save();
    await screen.findByText("variationOrders.error.VO_NEW_ITEM_PRICE_REQUIRED DRAIN");
  }
  expect(variationOrdersApi.create).not.toHaveBeenCalled();

  type("variationOrders.line.price", "300000");
  save();
  await waitFor(() => expect(sentPrice()).toBe(300_000));
});

it("asks for a price above zero on a BOQ item without a price", async () => {
  await openForm(boqLine(1, "STEEL", 0));
  fireEvent.click(screen.getByRole("button", { name: "variationOrders.addBoqLine" }));
  type("variationOrders.line.delta", "2");
  for (const price of ["", "0", "0.00001"]) {
    type("variationOrders.line.price", price);
    save();
    await screen.findByText("variationOrders.error.VO_BOQ_PRICE_MISSING STEEL");
  }
  expect(variationOrdersApi.create).not.toHaveBeenCalled();
});

it("rounds the price to four decimals before multiplying the preview quantity", async () => {
  await openForm(boqLine(1, "STEEL", 0));
  fireEvent.click(screen.getByRole("button", { name: "variationOrders.addBoqLine" }));
  type("variationOrders.line.delta", "20000");
  type("variationOrders.line.price", "0.00005");
  screen.getByText(`variationOrders.total: ${formatMoney(2, "VND")}`);
});

it("accepts a zero client price on a priced BOQ item", async () => {
  await openForm(boqLine(1, "CONCRETE", 1_000_000));
  fireEvent.click(screen.getByRole("button", { name: "variationOrders.addBoqLine" }));
  type("variationOrders.line.delta", "2");
  type("variationOrders.line.price", "0");
  save();

  await waitFor(() => expect(sentPrice()).toBe(0));
});
