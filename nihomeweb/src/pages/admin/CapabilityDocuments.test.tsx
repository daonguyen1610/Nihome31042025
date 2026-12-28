import { cleanup, render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import type { ReactNode } from "react";
import { MemoryRouter } from "react-router-dom";
import { afterEach, expect, it, vi } from "vitest";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { adminApi, type CapabilityDocumentDetailResponse } from "@/services/adminApi";
import { capabilityDocumentArchiveApi } from "@/services/admin/recordArchiveApi";
import CapabilityDocuments from "./CapabilityDocuments";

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
vi.mock("@/hooks/useUploadLimit", () => ({ useUploadLimit: () => null }));
vi.mock("@/hooks/usePermissions", () => ({
  usePermissions: () => ({
    has: (code: string) =>
      code === ADMIN_PERMS.capabilityDocsManage || code === ADMIN_PERMS.capabilityDocsRestore,
  }),
}));

afterEach(() => {
  cleanup();
  vi.restoreAllMocks();
});

it("keeps an archived document read-only when opened from a deep link and allows restore", async () => {
  const document: CapabilityDocumentDetailResponse = {
    id: 5,
    name: "Insurance",
    tagCode: "insurance",
    filePath: "/insurance.pdf",
    originalFileName: "insurance.pdf",
    fileSize: 1024,
    contentType: "application/pdf",
    currentVersion: 1,
    expiryState: "none",
    createdAt: "2026-12-01",
    updatedAt: "2026-12-01",
    previousVersionCount: 0,
    versions: [],
    archivedAt: "2026-12-01",
    archiveReason: "Superseded",
    restoreUntil: "2099-01-01",
  };
  const list = vi.spyOn(adminApi, "listCapabilityDocuments").mockResolvedValue({
    data: { items: [], total: 0, page: 1, pageSize: 20 },
  } as Awaited<ReturnType<typeof adminApi.listCapabilityDocuments>>);
  vi.spyOn(adminApi, "getCapabilityDocument").mockResolvedValue({
    data: document,
  } as Awaited<ReturnType<typeof adminApi.getCapabilityDocument>>);
  vi.spyOn(adminApi, "getMasterDataOptions").mockResolvedValue({
    data: [],
  } as Awaited<ReturnType<typeof adminApi.getMasterDataOptions>>);
  const restore = vi.spyOn(capabilityDocumentArchiveApi, "restore").mockResolvedValue({
    status: 204,
  } as Awaited<ReturnType<typeof capabilityDocumentArchiveApi.restore>>);

  render(
    <MemoryRouter initialEntries={["/admin/capability-documents?documentId=5"]}>
      <CapabilityDocuments />
    </MemoryRouter>,
  );

  const dialog = within(await screen.findByRole("dialog"));
  expect(dialog.getByText("recordArchive.status.archived")).toBeTruthy();
  expect((dialog.getByDisplayValue("Insurance") as HTMLInputElement).disabled).toBe(true);
  expect(dialog.queryByRole("button", { name: "common.save" })).toBeNull();
  expect(dialog.queryByRole("button", { name: "deletionImpact.confirm" })).toBeNull();

  await userEvent.click(dialog.getByRole("button", { name: "recordArchive.action.restore" }));
  const confirmation = within(await screen.findByRole("alertdialog"));
  await userEvent.click(confirmation.getByRole("button", { name: "recordArchive.action.restore" }));
  expect(restore).toHaveBeenCalledWith(5);
  await waitFor(() => expect(screen.queryByRole("dialog")).toBeNull());

  await userEvent.click(screen.getByRole("button", { name: "recordArchive.viewArchived" }));
  await waitFor(() =>
    expect(list).toHaveBeenLastCalledWith(expect.objectContaining({ archived: true })),
  );
});
