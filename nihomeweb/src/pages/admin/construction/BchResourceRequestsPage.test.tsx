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
vi.mock("@/hooks/usePermissions", () => ({
  usePermissions: () => ({ has: () => false }),
}));
vi.mock("@/store", () => ({ useAppSelector: () => undefined }));
vi.mock("@/hooks/useUiError", () => {
  const message = () => "Request failed";
  return { useUiError: () => message };
});

afterEach(() => {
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

it.each([
  { archived: true, from: undefined, expected: registerSearch },
  { archived: false, from: undefined, expected: browseSearch },
  { archived: true, from: { search: browseSearch }, expected: browseSearch },
  // Archived on the record page after opening it from the list of records in use.
  {
    archived: true,
    from: { search: registerSearch, register: "resourceWorkspace", archived: false },
    expected: registerSearch,
  },
])("returns archived=$archived from $from", async ({ archived, from, expected }) => {
  const row: ConstructionResourceRequestResponse = {
    id: 42,
    code: "RR-42",
    type: "Equipment",
    status: "Draft",
    handoffStatus: "NotReady",
    wbsCode: "WBS-7",
    needByDate: "2026-12-20",
    quantity: 1,
    unit: "each",
    reason: "Scaffold",
    archivedAt: archived ? "2026-12-01" : null,
    createdByUserId: 1,
    lastEditedByUserId: 1,
    rowVersion: "version",
    waitingForVariation: false,
    waitingSourceCode: null,
  };
  vi.spyOn(api, "get").mockImplementation(async (url, options) => {
    if (url.endsWith("/master-schedule")) return { data: { revisions: [] } };
    const params = options?.params as { recordId?: number } | undefined;
    return { data: params?.recordId ? [row] : [], headers: {} };
  });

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
