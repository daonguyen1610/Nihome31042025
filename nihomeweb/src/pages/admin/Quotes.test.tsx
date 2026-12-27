import { cleanup, render, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import type { ReactNode } from "react";
import { MemoryRouter } from "react-router-dom";
import { afterEach, expect, it, vi } from "vitest";
import api from "@/lib/api";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { adminApi, type QuoteListItemResponse } from "@/services/adminApi";
import AdminQuotes from "./Quotes";

vi.mock("@/components/layout/AdminLayout", () => ({
  default: ({ children }: { children: ReactNode }) => children,
}));
vi.mock("@/lib/i18n", () => {
  const t = (key: string) => key;
  return { useI18n: () => ({ t, lang: "en" }) };
});
vi.mock("@/hooks/useUiError", () => {
  const message = () => "Request failed";
  return { useUiError: () => message };
});
vi.mock("@/hooks/useOnBehalfDecisions", () => ({
  useOnBehalfDecisions: () => () => null,
}));
vi.mock("@/store", () => ({ useAppSelector: () => 7 }));

const permissions = new Set<string>();
vi.mock("@/hooks/usePermissions", () => ({
  usePermissions: () => ({ has: (code: string) => permissions.has(code) }),
}));

afterEach(() => {
  cleanup();
  permissions.clear();
  vi.restoreAllMocks();
});

it("hides quote writes in the archive and gates restore and purge separately", async () => {
  permissions.add(ADMIN_PERMS.quotesManage);
  permissions.add(ADMIN_PERMS.quotesArchive);
  permissions.add(ADMIN_PERMS.quotesRestore);

  const quote: QuoteListItemResponse = {
    id: 1,
    code: "Q-01",
    opportunityId: 2,
    ownerUserId: 7,
    version: 1,
    method: "Boq",
    currency: "VND",
    grandTotal: 100,
    status: "Draft",
    validUntil: "2099-01-01",
    expiryReminderDays: 7,
    isExpiringSoon: false,
    updatedAt: "2026-12-01",
    rowVersion: "version",
  };
  const archived = {
    ...quote,
    archivedAt: "2026-12-01",
    archiveReason: "Duplicate",
    restoreUntil: "2099-01-01",
  };
  const approved = { ...archived, id: 3, code: "Q-03", status: "Approved" as const };
  const listQuotes = vi.spyOn(adminApi, "listQuotes").mockImplementation(async (params) => {
    const items = params?.archived ? [archived, approved] : [quote];
    return { data: { items, total: items.length, page: 1, pageSize: 20 } } as Awaited<
      ReturnType<typeof adminApi.listQuotes>
    >;
  });
  const page = (
    <MemoryRouter>
      <AdminQuotes />
    </MemoryRouter>
  );
  const { rerender } = render(page);
  await screen.findByRole("button", { name: "recordArchive.action.archive" });
  expect(screen.getAllByRole("button", { name: "quotes.action.submit" }).length).toBeGreaterThan(0);

  await userEvent.click(screen.getByRole("button", { name: "recordArchive.viewArchived" }));
  const draftRow = within(await screen.findByRole("row", { name: /Q-01/ }));
  const approvedRow = within(screen.getByRole("row", { name: /Q-03/ }));
  expect(listQuotes).toHaveBeenLastCalledWith(expect.objectContaining({ archived: true }));
  expect(draftRow.getByRole("button", { name: "recordArchive.action.restore" })).toBeTruthy();
  expect(draftRow.queryByRole("button", { name: "deletionImpact.confirm" })).toBeNull();
  expect(approvedRow.queryByRole("button", { name: "recordArchive.action.restore" })).toBeNull();
  expect(screen.queryByRole("button", { name: "quotes.new" })).toBeNull();
  expect(screen.queryByRole("button", { name: "quotes.action.submit" })).toBeNull();
  expect(screen.queryByRole("link", { name: "common.edit" })).toBeNull();
  expect(screen.queryByRole("button", { name: "recordArchive.action.archive" })).toBeNull();

  permissions.delete(ADMIN_PERMS.quotesRestore);
  permissions.add(ADMIN_PERMS.quotesPurge);
  rerender(
    <MemoryRouter>
      <AdminQuotes />
    </MemoryRouter>,
  );
  expect(draftRow.queryByRole("button", { name: "recordArchive.action.restore" })).toBeNull();
  expect(draftRow.getByRole("button", { name: "deletionImpact.confirm" })).toBeTruthy();
  expect(approvedRow.getByRole("button", { name: "deletionImpact.confirm" })).toBeTruthy();

  const preview = vi.spyOn(api, "get").mockResolvedValue({
    data: {
      resourceType: "Quote",
      resourceId: archived.id,
      resourceLabel: archived.code,
      requiredConfirmation: archived.code,
      planToken: "plan",
      canDelete: true,
      totalAffected: 0,
      items: [],
    },
  });
  const purge = vi.spyOn(api, "delete").mockResolvedValue({
    status: 202,
    data: {
      operationId: "pending-purge",
      status: "Processing",
      isComplete: false,
      requiresManualAction: false,
    },
  });
  await userEvent.click(draftRow.getByRole("button", { name: "deletionImpact.confirm" }));
  const dialog = within(await screen.findByRole("alertdialog"));
  await userEvent.type(await dialog.findByRole("textbox"), archived.code);
  await userEvent.click(dialog.getByRole("button", { name: "deletionImpact.confirm" }));
  expect(preview).toHaveBeenCalledWith("/quotes/1/deletion-impact");
  expect(purge).toHaveBeenCalledWith("/quotes/1", {
    headers: { "If-Match": '"version"' },
    data: { confirmation: archived.code, planToken: "plan", rowVersion: archived.rowVersion },
  });
  expect(await dialog.findByText("deletionImpact.operation.processing")).toBeTruthy();
});
