import { cleanup, render, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter } from "react-router-dom";
import { afterEach, expect, it, vi } from "vitest";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import api from "@/lib/api";
import type { PunchItemResponse } from "@/services/adminApi";
import { PunchListPanel } from "./PunchListPage";

vi.mock("@/lib/i18n", () => {
  const t = (key: string) => key;
  return { useI18n: () => ({ t, lang: "en" }) };
});
const permissions = new Set<string>();
vi.mock("@/hooks/usePermissions", () => ({
  usePermissions: () => ({ has: (code: string) => permissions.has(code) }),
}));
vi.mock("./PunchEvidence", () => ({ PunchEvidence: () => null }));

afterEach(() => {
  permissions.clear();
  cleanup();
  vi.restoreAllMocks();
});

const openItem: PunchItemResponse = {
  id: 1,
  operationalProjectId: 7,
  designProjectId: null,
  punchCode: "PU-1",
  title: "Repair finish",
  severity: "Medium",
  status: "Open",
  rootCause: "Unclassified",
  reopenCount: 0,
  isOverdue: false,
  createdAt: "2026-12-01T00:00:00Z",
  updatedAt: "2026-12-01T00:00:00Z",
};

it.each([
  { archiveAndRestore: true, verify: false },
  { archiveAndRestore: false, verify: true },
  { archiveAndRestore: true, verify: true },
])(
  "gates archive and restore with grants=$archiveAndRestore and verify=$verify",
  async ({ archiveAndRestore, verify }) => {
    if (archiveAndRestore) {
      permissions.add(ADMIN_PERMS.constructionPunchArchive);
      permissions.add(ADMIN_PERMS.constructionPunchRestore);
    }
    if (verify) permissions.add(ADMIN_PERMS.constructionPunchVerify);
    const allowed = archiveAndRestore && verify;
    const archivedItem: PunchItemResponse = {
      ...openItem,
      id: 2,
      punchCode: "PU-2",
      archivedAt: openItem.createdAt,
      restoreUntil: new Date(Date.now() + 60_000).toISOString(),
    };
    vi.spyOn(api, "get").mockImplementation(async (url) => ({
      data: { items: [url.includes("archived=true") ? archivedItem : openItem], total: 1 },
      headers: {},
    }));

    const user = userEvent.setup();
    render(
      <MemoryRouter>
        <PunchListPanel designProjectId={null} operationalProjectId={7} />
      </MemoryRouter>,
    );

    const row = await screen.findByTestId("punch-row-1");
    const selectAll = screen.queryByTestId("punch-select-all");
    expect(Boolean(selectAll)).toBe(allowed);
    if (selectAll) await user.click(selectAll);
    expect(Boolean(screen.queryByRole("button", { name: "recordArchive.action.archive" }))).toBe(
      allowed,
    );

    await user.click(row);
    const activeDetail = await screen.findByRole("dialog");
    expect(Boolean(within(activeDetail).queryByTestId("record-archive"))).toBe(allowed);
    await user.keyboard("{Escape}");

    await user.click(screen.getByTestId("record-archived-view"));
    await user.click(await screen.findByTestId("punch-row-2"));
    const archivedDetail = await screen.findByRole("dialog");
    expect(Boolean(within(archivedDetail).queryByTestId("record-restore"))).toBe(allowed);
    expect(within(archivedDetail).queryByTestId("punch-cancel")).toBeNull();
  },
);

it.each([
  { status: "Open", manage: true, verify: false, allowed: false },
  { status: "Open", manage: false, verify: true, allowed: false },
  { status: "Open", manage: true, verify: true, allowed: true },
  { status: "InProgress", manage: true, verify: true, allowed: true },
  { status: "Fixed", manage: true, verify: true, allowed: true },
  { status: "Verified", manage: true, verify: true, allowed: false },
  { status: "Cancelled", manage: true, verify: true, allowed: false },
] as const)(
  "gates cancellation at $status with manage=$manage verify=$verify",
  async ({ status, manage, verify, allowed }) => {
    if (manage) permissions.add(ADMIN_PERMS.constructionPunchManage);
    if (verify) permissions.add(ADMIN_PERMS.constructionPunchVerify);
    const item = { ...openItem, status };
    vi.spyOn(api, "get").mockResolvedValue({ data: { items: [item], total: 1 }, headers: {} });
    const post = vi.spyOn(api, "post").mockResolvedValue({
      data: { ...item, status: "Cancelled" },
      headers: {},
    });

    const user = userEvent.setup();
    render(
      <MemoryRouter>
        <PunchListPanel designProjectId={null} operationalProjectId={7} />
      </MemoryRouter>,
    );

    await user.click(await screen.findByTestId("punch-row-1"));
    const detail = await screen.findByRole("dialog");
    const button = within(detail).queryByRole("button", { name: "punch.action.cancel" });
    expect(Boolean(button)).toBe(allowed);
    if (button) {
      await user.click(button);
      expect(post).toHaveBeenCalledWith("/punch-items/1/cancel", {});
      expect(within(detail).queryByRole("button", { name: "punch.action.cancel" })).toBeNull();
    }
  },
);
