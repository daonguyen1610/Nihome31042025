import { cleanup, fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import type { ReactNode } from "react";
import { MemoryRouter } from "react-router-dom";
import { afterEach, beforeEach, expect, it, vi } from "vitest";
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

beforeEach(() => {
  Element.prototype.hasPointerCapture = () => false;
  Element.prototype.scrollIntoView = vi.fn();
});

afterEach(() => {
  cleanup();
  vi.restoreAllMocks();
});

it.each(["create", "quick upload", "replace"])(
  "reads the current ADMIN limit for %s after the form opens",
  async (path) => {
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
    };
    const response = { data: document } as Awaited<
      ReturnType<typeof adminApi.getCapabilityDocument>
    >;
    vi.spyOn(adminApi, "listCapabilityDocuments").mockResolvedValue({
      data: { items: [], total: 0, page: 1, pageSize: 20 },
    } as Awaited<ReturnType<typeof adminApi.listCapabilityDocuments>>);
    vi.spyOn(adminApi, "getCapabilityDocument").mockResolvedValue(response);
    vi.spyOn(adminApi, "getMasterDataOptions").mockResolvedValue({
      data: [{ id: 1, category: "capability_tag", code: "insurance", name: "Insurance" }],
    } as Awaited<ReturnType<typeof adminApi.getMasterDataOptions>>);
    let maxFileSizeMb = 1;
    const getLimit = vi.spyOn(adminApi, "getUploadLimit").mockImplementation(
      async () =>
        ({
          data: { maxFileSizeMb, maxAllowedFileSizeMb: 100 },
        }) as Awaited<ReturnType<typeof adminApi.getUploadLimit>>,
    );
    const upload = vi.spyOn(adminApi, "uploadCapabilityDocument").mockResolvedValue(response);
    const create = vi.spyOn(adminApi, "createCapabilityDocument").mockResolvedValue(response);
    const replace = vi.spyOn(adminApi, "replaceCapabilityDocumentFile").mockResolvedValue(response);
    const user = userEvent.setup();
    const { container } = render(
      <MemoryRouter
        initialEntries={[
          path === "replace"
            ? "/admin/capability-documents?documentId=5"
            : "/admin/capability-documents",
        ]}
      >
        <CapabilityDocuments />
      </MemoryRouter>,
    );

    if (path === "create") {
      await user.click(screen.getByRole("button", { name: "capDocs.new" }));
      await user.click(within(screen.getByRole("dialog")).getByRole("combobox"));
    } else if (path === "quick upload") {
      const uploadButton = screen.getByTestId("capability-select-file");
      await user.click(within(uploadButton.parentElement!).getByRole("combobox"));
    } else {
      await screen.findByDisplayValue("Insurance");
    }
    if (path !== "replace")
      await user.click(await screen.findByRole("option", { name: "Insurance" }));

    const file = new File([new Uint8Array(2 * 1024 * 1024)], "insurance.pdf", {
      type: "application/pdf",
    });
    const input =
      path === "quick upload"
        ? container.querySelector('input[type="file"][multiple]')!
        : screen.getByRole("dialog").querySelector('input[type="file"]')!;
    const submit = async () => {
      fireEvent.change(input, { target: { files: [file] } });
      if (path === "create")
        await user.click(screen.getByRole("button", { name: "capDocs.create.submit" }));
    };
    await submit();
    await waitFor(() => expect(getLimit).toHaveBeenCalledWith("capability"));
    if (path !== "quick upload") await screen.findByText("designFiles.tooLargeAskAdmin");
    else
      await waitFor(() =>
        expect(screen.getByTestId("capability-select-file")).not.toHaveProperty("disabled", true),
      );
    expect(upload).not.toHaveBeenCalled();

    maxFileSizeMb = 3;
    await submit();
    await waitFor(() => expect(upload).toHaveBeenCalledWith(file));
    expect(getLimit).toHaveBeenCalledTimes(2);
    const write = path === "replace" ? replace : create;
    await waitFor(() => expect(write).toHaveBeenCalledTimes(1));
  },
);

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
