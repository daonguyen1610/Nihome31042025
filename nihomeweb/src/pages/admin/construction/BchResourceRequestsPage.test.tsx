import { cleanup, render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter, useLocation } from "react-router-dom";
import { afterEach, expect, it, vi } from "vitest";
import api from "@/lib/api";
import type { ConstructionResourceRequestResponse } from "@/services/adminApi";
import { ResourceRequestsPanel } from "./BchResourceRequestsPage";

vi.mock("@/lib/i18n", () => {
  const t = (key: string) => key;
  return { useI18n: () => ({ t, lang: "en" }) };
});
const permissions = new Set<string>();
vi.mock("@/hooks/usePermissions", () => ({
  usePermissions: () => ({ has: (code: string) => permissions.has(code) }),
}));
vi.mock("@/store", () => ({ useAppSelector: () => undefined }));
vi.mock("@/hooks/useUiError", () => {
  const message = () => "Request failed";
  return { useUiError: () => message };
});

afterEach(() => {
  permissions.clear();
  cleanup();
  vi.restoreAllMocks();
});

const registerSearch = "?projectId=7&tab=resources";
const browseSearch = `${registerSearch}&browse=1`;

function ResourceRoute() {
  const { search } = useLocation();
  const params = new URLSearchParams(search);
  if (params.has("resourceId")) {
    return (
      <ResourceRequestsPanel
        key="record"
        projectId={7}
        detail={{ backUrl: browseSearch, projectLabel: "Project 7" }}
      />
    );
  }
  if (params.has("browse")) return <div>{search}</div>;
  return <ResourceRequestsPanel key="register" projectId={7} />;
}

const request = (archived: boolean): ConstructionResourceRequestResponse => ({
  id: 42,
  code: "RR-42",
  type: "Equipment",
  status: "Draft",
  handoffStatus: "NotReady",
  wbsCode: "WBS-7",
  needByDate: "2026-12-20",
  lines: [{ id: 1, quantity: 1, unit: "each", sortOrder: 0 }],
  reason: "Scaffold",
  archivedAt: archived ? "2026-12-01" : null,
  createdByUserId: 1,
  lastEditedByUserId: 1,
  rowVersion: "version",
  waitingForVariation: false,
  waitingSourceCode: null,
});

const renderRecord = (from?: object) =>
  render(
    <MemoryRouter
      initialEntries={[
        {
          pathname: "/workspace",
          search: `${registerSearch}&resourceId=42`,
          state: from ? { constructionList: from } : undefined,
        },
      ]}
    >
      <ResourceRoute />
    </MemoryRouter>,
  );

it.each([
  { archived: true, from: undefined, expected: registerSearch },
  { archived: false, from: undefined, expected: browseSearch },
  // Opened from Browse, which has no archived view.
  {
    archived: true,
    from: { search: browseSearch, register: "resources" },
    expected: registerSearch,
  },
  {
    archived: false,
    from: { search: browseSearch, register: "resources" },
    expected: browseSearch,
  },
  // Archived on the record page after opening it from the list of records in use.
  {
    archived: true,
    from: { search: registerSearch, register: "resourceWorkspace", archived: false },
    expected: registerSearch,
  },
])("returns archived=$archived from $from", async ({ archived, from, expected }) => {
  const row = request(archived);
  vi.spyOn(api, "get").mockImplementation(async (url, options) => {
    if (url.endsWith("/master-schedule")) return { data: { revisions: [] } };
    const params = options?.params as { recordId?: number } | undefined;
    return { data: params?.recordId ? [row] : [], headers: {} };
  });

  renderRecord(from);

  await screen.findByRole("heading", { name: /RR-42/ });
  const back = screen.getByRole("link", { name: /common.back/ });
  expect(back.getAttribute("href")).toBe(`/workspace${expected}`);
  await userEvent.click(back);

  if (expected === registerSearch) {
    expect(screen.getByTestId("record-archived-view").getAttribute("aria-pressed")).toBe("true");
  } else {
    expect(screen.getByText(browseSearch)).toBeTruthy();
  }
});

it.each([
  { reload: "pending", answer: () => new Promise<never>(() => {}), view: "record-archived-view" },
  {
    reload: "failed",
    answer: () => Promise.reject(new Error("offline")),
    view: "record-archived-view",
  },
  // Someone else restored it before the page read it again.
  {
    reload: "restored",
    answer: () => Promise.resolve({ data: [request(false)], headers: {} }),
    view: "record-active-view",
  },
])("picks the Back list after an archive with a $reload reload", async ({ answer, view }) => {
  permissions.add("construction.resource-request.archive");
  let archived = false;
  vi.spyOn(api, "post").mockImplementation(async () => {
    archived = true;
    return { data: {} };
  });
  vi.spyOn(api, "get").mockImplementation((url, options) => {
    if (url.endsWith("/master-schedule")) return Promise.resolve({ data: { revisions: [] } });
    if (archived) return answer();
    const params = options?.params as { recordId?: number } | undefined;
    return Promise.resolve({ data: params?.recordId ? [request(false)] : [], headers: {} });
  });
  renderRecord({ search: registerSearch, register: "resourceWorkspace", archived: false });

  await userEvent.click(await screen.findByTestId("record-archive"));
  await userEvent.type(screen.getByRole("textbox"), "Opened by mistake");
  await userEvent.click(screen.getByRole("button", { name: "recordArchive.action.archive" }));
  await userEvent.click(await screen.findByRole("link", { name: /common.back/ }));

  expect((await screen.findByTestId(view)).getAttribute("aria-pressed")).toBe("true");
});
