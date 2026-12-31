import { cleanup, render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter, useLocation } from "react-router-dom";
import { afterEach, expect, it, vi } from "vitest";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { BchQaQcPortal } from "./BchQaQcPortal";

vi.mock("@/lib/i18n", () => {
  const t = (key: string) => key;
  return { useI18n: () => ({ t, lang: "en" }) };
});
vi.mock("@/hooks/usePermissions", () => ({
  usePermissions: () => ({
    has: (permission: string) =>
      permission === ADMIN_PERMS.constructionQaQc || permission === ADMIN_PERMS.constructionHse,
  }),
}));
vi.mock("./ConstructionWorkspaceShell", () => ({
  ConstructionWorkspaceShell: ({
    children,
  }: Parameters<typeof import("./ConstructionWorkspaceShell").ConstructionWorkspaceShell>[0]) =>
    children({ projectId: null, designProjectId: null, designProjects: [], browse: true }),
}));
vi.mock("./ConstructionRegisterList", () => ({ ConstructionRegisterList: () => null }));
vi.mock("@/components/ui/scrollable-tabs-list", async () => ({
  ScrollableTabsList: (await import("@/components/ui/tabs")).TabsList,
}));
// jsdom has no matchMedia; the portal reads it to order the Punch tab.
vi.stubGlobal("matchMedia", () => ({
  matches: false,
  addEventListener: () => {},
  removeEventListener: () => {},
}));

afterEach(cleanup);

function Search() {
  return <output>{useLocation().search}</output>;
}

it("clears the dashboard filters when switching registers", async () => {
  render(
    <MemoryRouter initialEntries={["/qa-qc?tab=dossiers&status=PendingOwner&overdue=1&browse=1"]}>
      <BchQaQcPortal />
      <Search />
    </MemoryRouter>,
  );

  await userEvent.click(screen.getByRole("tab", { name: "nav.constructionHse" }));

  expect(screen.getByRole("tab", { name: "nav.constructionHse", selected: true })).toBeTruthy();
  expect(screen.getByText("?tab=hse&browse=1")).toBeTruthy();
});
