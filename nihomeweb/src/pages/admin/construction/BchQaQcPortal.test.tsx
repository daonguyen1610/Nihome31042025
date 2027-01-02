import { cleanup, render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter, useLocation, useNavigate } from "react-router-dom";
import { afterEach, expect, it, vi } from "vitest";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { BchQaQcPortal } from "./BchQaQcPortal";

let permissions: string[];

vi.mock("@/lib/i18n", () => {
  const t = (key: string) => key;
  return { useI18n: () => ({ t, lang: "en" }) };
});
vi.mock("@/hooks/usePermissions", () => ({
  usePermissions: () => ({
    has: (permission: string) => permissions.includes(permission),
  }),
}));
vi.mock("./ConstructionWorkspaceShell", async (original) => ({
  ...(await original<typeof import("./ConstructionWorkspaceShell")>()),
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
  const { search, hash } = useLocation();
  const navigate = useNavigate();
  return (
    <>
      <output>
        {search}
        {hash}
      </output>
      <button onClick={() => navigate(-1)}>Browser back</button>
    </>
  );
}

it("keeps the project on tab changes and restores the earlier filter and fragment on Back", async () => {
  permissions = [ADMIN_PERMS.constructionQaQc, ADMIN_PERMS.rfis];
  const original = "?tab=dossiers&projectId=17&status=PendingOwner&overdue=1&browse=1#dossier-2";
  render(
    <MemoryRouter initialEntries={[`/admin/construction/bch/qa-qc${original}`]}>
      <BchQaQcPortal />
      <Search />
    </MemoryRouter>,
  );

  await userEvent.click(screen.getByRole("tab", { name: "nav.rfis" }));

  expect(screen.getByRole("tab", { name: "nav.rfis", selected: true })).toBeTruthy();
  expect(screen.getByText("?tab=rfis&projectId=17&browse=1")).toBeTruthy();
  await userEvent.click(screen.getByRole("button", { name: "Browser back" }));
  expect(screen.getByRole("tab", { name: "nav.constructionQaQc", selected: true })).toBeTruthy();
  expect(screen.getByText(original)).toBeTruthy();
});

it("opens only RFI when the requested tab is unavailable and RFI is the only permission", () => {
  permissions = [ADMIN_PERMS.rfis];
  render(
    <MemoryRouter initialEntries={["/admin/construction/bch/qa-qc?tab=dossiers"]}>
      <BchQaQcPortal />
    </MemoryRouter>,
  );

  expect(screen.getAllByRole("tab")).toHaveLength(1);
  expect(screen.getByRole("tab", { name: "nav.rfis", selected: true })).toBeTruthy();
});
