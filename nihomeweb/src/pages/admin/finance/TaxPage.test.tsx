// @vitest-environment jsdom
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { cleanup, fireEvent, render, screen, waitFor, within } from "@testing-library/react";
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
const { create, update, upload } = vi.hoisted(() => ({
  create: vi.fn(),
  update: vi.fn(),
  upload: vi.fn(),
}));
vi.mock("@/lib/i18n", () => ({ useI18n: () => ({ t: (key: string) => key, lang: "vi" }) }));
vi.mock("@/store", () => ({ useAppSelector: () => 1 }));
vi.mock("@/components/layout/AdminLayout", () => ({
  default: ({ children }: { children: React.ReactNode }) => children,
}));
vi.mock("@/hooks/useUiError", () => ({ useUiError: () => () => "error" }));
vi.mock("@/hooks/useUploadLimit", () => ({ useUploadLimit: () => 5 }));
vi.mock("@/components/ui/searchable-select", () => ({
  SearchableSelect: ({
    id,
    value,
    onChange,
    options,
  }: {
    id: string;
    value: string;
    onChange: (value: string) => void;
    options: { value: string; label: string }[];
  }) => (
    <select
      id={id}
      aria-label={id}
      value={value}
      onChange={(event) => onChange(event.target.value)}
    >
      <option value="" />
      {options.map((option) => (
        <option key={option.value} value={option.value}>
          {option.label}
        </option>
      ))}
    </select>
  ),
}));
vi.mock("@/services/admin/operationalProjectsApi", () => ({
  operationalProjectsApi: { uploadWorkTaskAttachment: upload },
}));
vi.mock("@/hooks/usePermissions", () => ({
  usePermissions: () => ({ has: () => permissions.manage }),
}));
vi.mock("@/services/admin/financeApi", () => ({
  taxTasksApi: {
    create,
    update,
    people: async () => ({
      data: {
        assignees: [{ id: 3, name: "Assignee" }],
        approvers: [{ id: 4, name: "Approver" }],
        viewers: [],
      },
    }),
    list: async () => ({
      data: [
        task(1, { isOverdue: true, daysToDue: -2, approverUserId: 4 }),
        task(2, { isDueSoon: true, daysToDue: 3 }),
        task(3, { status: "Verified", daysToDue: null }),
      ],
    }),
  },
}));

afterEach(() => {
  cleanup();
  permissions.manage = false;
  vi.resetAllMocks();
});

it.each(["create", "edit"])("uploads after %s and retries only the failed file", async (mode) => {
  permissions.manage = true;
  const save = mode === "create" ? create : update;
  save.mockResolvedValue({ data: { id: 12, workPackageId: 8 } });
  upload
    .mockResolvedValueOnce({})
    .mockRejectedValueOnce(new Error("Upload failed"))
    .mockResolvedValueOnce({});
  show("/admin/finance/tax?overdue=1");
  await screen.findByRole("link", { name: /1$/ });
  fireEvent.click(
    screen.getByRole("button", { name: mode === "create" ? "taxTasks.create" : "common.edit" }),
  );

  const picker = await screen.findByLabelText("workPackages.attachments.addFiles");
  if (mode === "create") {
    const dialog = within(screen.getByRole("dialog"));
    fireEvent.change(dialog.getByLabelText(/taxTasks.field.title/), {
      target: { value: "Tax return" },
    });
    fireEvent.change(dialog.getByLabelText(/taxTasks.field.assignee/), { target: { value: "3" } });
    fireEvent.change(dialog.getByLabelText(/taxTasks.field.approver/), { target: { value: "4" } });
    fireEvent.change(dialog.getByLabelText(/taxTasks.field.dueDate/), {
      target: { value: "2026-05-01" },
    });
  }
  const receipt = new File(["receipt"], "receipt.pdf");
  const proof = new File(["proof"], "payment.pdf");
  fireEvent.change(picker, { target: { files: [receipt, proof] } });
  fireEvent.click(screen.getByRole("button", { name: "taxTasks.save" }));

  expect((await screen.findByRole("alert")).textContent).toBe("taxTasks.error.upload");
  expect(screen.getByText("taxTasks.saved")).toBeTruthy();
  expect(upload.mock.calls[0]).toEqual([8, 12, receipt, expect.any(String)]);
  expect(upload.mock.calls[1]).toEqual([8, 12, proof, expect.any(String)]);
  fireEvent.click(screen.getByRole("button", { name: "workPackages.attachments.upload" }));

  await waitFor(() => expect(screen.queryByRole("dialog")).toBeNull());
  expect(save).toHaveBeenCalledTimes(1);
  expect(upload).toHaveBeenCalledTimes(3);
  expect(upload.mock.calls[2]).toEqual(upload.mock.calls[1]);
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
