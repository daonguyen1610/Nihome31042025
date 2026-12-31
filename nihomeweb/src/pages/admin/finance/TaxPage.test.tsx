// @vitest-environment jsdom
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { cleanup, render, screen } from "@testing-library/react";
import { MemoryRouter } from "react-router-dom";
import { afterEach, expect, it, vi } from "vitest";

import TaxPage from "./TaxPage";

const task = (id: number, extra: object) => ({
  id,
  workPackageId: 7,
  title: `Việc thuế ${id}`,
  assigneeUserId: 3,
  assigneeName: "Kế toán",
  dueDate: "2026-05-01",
  priority: "Medium",
  status: "Planned",
  isOverdue: false,
  isDueSoon: false,
  daysToDue: 30,
  ...extra,
});

const permissions = vi.hoisted(() => ({ manage: false }));
vi.mock("@/lib/i18n", () => ({ useI18n: () => ({ t: (key: string) => key, lang: "vi" }) }));
vi.mock("@/store", () => ({ useAppSelector: () => 1 }));
vi.mock("@/components/layout/AdminLayout", () => ({
  default: ({ children }: { children: React.ReactNode }) => children,
}));
vi.mock("@/hooks/useUiError", () => ({ useUiError: () => () => "error" }));
vi.mock("@/hooks/usePermissions", () => ({
  usePermissions: () => ({ has: () => permissions.manage }),
}));
vi.mock("@/services/admin/financeApi", () => ({
  taxTasksApi: {
    list: async () => ({
      data: [
        task(1, { isOverdue: true, daysToDue: -2 }),
        task(2, { isDueSoon: true, daysToDue: 3 }),
        task(3, { status: "Verified", daysToDue: null }),
      ],
    }),
  },
}));

afterEach(() => {
  cleanup();
  permissions.manage = false;
});

const show = (url = "/admin/finance/tax") =>
  render(
    <QueryClientProvider client={new QueryClient()}>
      <MemoryRouter initialEntries={[url]}>
        <TaxPage />
      </MemoryRouter>
    </QueryClientProvider>,
  );

it("labels late and near tasks, links each one, and offers no action to a viewer", async () => {
  show();

  const link = await screen.findByRole("link", { name: "Việc thuế 1" });
  expect(link.getAttribute("href")).toBe("/admin/work-packages/7?taskId=1");
  expect(screen.getByText("taxTasks.overdue")).toBeTruthy();
  expect(screen.getByText("taxTasks.dueIn")).toBeTruthy();
  expect(screen.queryByRole("button", { name: /taxTasks.create|common.edit/ })).toBeNull();
});

it("shows only late tasks from the overview tile, with edit for open tasks only", async () => {
  permissions.manage = true;
  show("/admin/finance/tax?overdue=1");

  await screen.findByRole("link", { name: "Việc thuế 1" });
  expect(screen.queryByRole("link", { name: "Việc thuế 2" })).toBeNull();
  expect(screen.getAllByRole("button", { name: "common.edit" })).toHaveLength(1);
});
