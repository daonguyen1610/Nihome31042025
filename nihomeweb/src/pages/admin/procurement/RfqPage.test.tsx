import { cleanup, fireEvent, render, screen, waitFor } from "@testing-library/react";
import type { ReactNode } from "react";
import { MemoryRouter } from "react-router-dom";
import { afterEach, beforeEach, expect, it, vi } from "vitest";
import { adminApi } from "@/services/adminApi";
import { rfqApi } from "@/services/rfqApi";
import RfqPage from "./RfqPage";

vi.mock("@/components/layout/AdminLayout", () => ({
  default: ({ children }: { children: ReactNode }) => children,
}));
vi.mock("./ProcurementProjectBar", () => ({ ProcurementProjectBar: () => null }));
vi.mock("@/hooks/usePermissions", () => ({ usePermissions: () => ({ has: () => true }) }));
vi.mock("@/hooks/useUiError", () => {
  const uiError = () => "Request failed";
  return { useUiError: () => uiError };
});
vi.mock("@/hooks/useUploadLimit", () => ({ useUploadLimit: () => null }));
vi.mock("@/lib/i18n", () => {
  const t = (key: string) => key;
  return { useI18n: () => ({ t, lang: "en" }) };
});

beforeEach(() => {
  vi.stubGlobal(
    "ResizeObserver",
    class {
      observe() {}
      disconnect() {}
    },
  );
});

afterEach(() => {
  cleanup();
  vi.unstubAllGlobals();
  vi.restoreAllMocks();
});

it("clears the tender from the list request before creating a project RFQ", async () => {
  vi.spyOn(adminApi, "listOperationalProjects").mockResolvedValue({
    data: { items: [{ id: 1, code: "PJ-01", name: "Nhà máy An Phú", status: "Planning" }] },
  } as Awaited<ReturnType<typeof adminApi.listOperationalProjects>>);
  const list = vi.spyOn(rfqApi, "list").mockResolvedValue({
    data: { items: [], total: 0, page: 1, pageSize: 20 },
  } as Awaited<ReturnType<typeof rfqApi.list>>);
  vi.spyOn(rfqApi, "references").mockResolvedValue({
    data: { revisions: [], owners: [], vendors: [], documents: [], tenders: [] },
  } as Awaited<ReturnType<typeof rfqApi.references>>);

  render(
    <MemoryRouter
      initialEntries={["/admin/procurement-control/rfqs?projectId=1&sourceTenderId=42"]}
    >
      <RfqPage />
    </MemoryRouter>,
  );

  await screen.findByText("rfq.tender.unavailable");
  expect(list).toHaveBeenLastCalledWith(1, expect.objectContaining({ sourceTenderId: 42 }));
  expect(screen.getByRole("button", { name: "rfq.create" }).matches(":disabled")).toBe(true);

  fireEvent.click(screen.getByRole("button", { name: "rfq.tender.showAll" }));

  await waitFor(() => {
    expect(list.mock.lastCall?.[1]).not.toHaveProperty("sourceTenderId");
    expect(screen.getByRole("button", { name: "rfq.create" }).matches(":disabled")).toBe(false);
  });
});
