import type { ReactNode } from "react";
import "@testing-library/jest-dom/vitest";
import { cleanup, render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter } from "react-router-dom";
import { afterEach, expect, it, vi } from "vitest";
import { BchQaQcPortal } from "./BchQaQcPortal";

const { rfisApi } = vi.hoisted(() => ({
  rfisApi: { list: vi.fn(), responders: vi.fn(), create: vi.fn() },
}));

vi.stubGlobal("matchMedia", () => ({
  matches: false,
  addEventListener: () => {},
  removeEventListener: () => {},
}));
vi.mock("@/components/ui/scrollable-tabs-list", async () => ({
  ScrollableTabsList: (await import("@/components/ui/tabs")).TabsList,
}));
vi.mock("@/services/rfisApi", () => ({ rfisApi }));
vi.mock("./ConstructionWorkspaceShell", () => ({
  ConstructionWorkspaceShell: ({
    children,
  }: {
    children: (scope: { projectId: number; browse: boolean }) => ReactNode;
  }) => <main>{children({ projectId: 1, browse: false })}</main>,
}));
// Radix Select needs pointer APIs that jsdom lacks.
vi.mock("@/components/ui/select", () => ({
  Select: ({ onValueChange }: { onValueChange: (value: string) => void }) => (
    <button type="button" onClick={() => onValueChange("7")}>
      choose responder
    </button>
  ),
  SelectContent: () => null,
  SelectItem: () => null,
  SelectTrigger: () => null,
  SelectValue: () => null,
}));
vi.mock("@/lib/i18n", () => {
  const t = (key: string) => (key === "common.pagination.total" ? "total {total}" : key);
  return { useI18n: () => ({ t, lang: "en" }) };
});
vi.mock("@/hooks/useUiError", () => {
  const message = () => "Request failed";
  return { useUiError: () => message };
});
vi.mock("@/hooks/usePermissions", () => ({ usePermissions: () => ({ has: () => true }) }));
vi.mock("@/store", () => ({ useAppSelector: () => 1 }));

afterEach(() => {
  cleanup();
  vi.resetAllMocks();
});

it("counts a new RFI in the footer without reloading the list", async () => {
  rfisApi.list.mockResolvedValue({ data: [], headers: { "x-total-count": "0" } });
  rfisApi.responders.mockResolvedValue({ data: { members: [], designHead: null } });
  rfisApi.create.mockResolvedValue({
    data: {
      id: 5,
      status: "Open",
      subject: "Beam size",
      requiredBy: "2026-12-30T00:00:00Z",
      entries: [],
    },
  });
  const user = userEvent.setup();
  render(
    <MemoryRouter initialEntries={["/qa-qc?tab=rfis"]}>
      <BchQaQcPortal />
    </MemoryRouter>,
  );
  expect(await screen.findByText("total 0")).toBeInTheDocument();

  await user.click(screen.getByRole("button", { name: "rfis.new" }));
  await user.type(screen.getByLabelText("rfis.field.workItem"), "Columns");
  await user.type(screen.getByLabelText("rfis.field.subject"), "Beam size");
  await user.type(screen.getByLabelText("rfis.field.question"), "Which size?");
  await user.click(screen.getByRole("button", { name: "choose responder" }));
  await user.click(screen.getByRole("button", { name: "common.save" }));

  expect(await screen.findByText("total 1")).toBeInTheDocument();
  expect(rfisApi.list).toHaveBeenCalledTimes(1);
});
