import type { ReactNode } from "react";
import "@testing-library/jest-dom/vitest";
import { cleanup, fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { MemoryRouter, Route, Routes, useLocation } from "react-router-dom";
import { afterEach, expect, it, onTestFinished, vi } from "vitest";
import { OpportunityDesignCreateDialog } from "@/components/admin/OpportunityDesignCreateDialog";
import api from "@/lib/api";
import { adminApi, type DesignProjectResponse } from "@/services/adminApi";
import DesignProjectDetail from "./DesignProjectDetail";
import { CompleteDesignStageDialog } from "./design/CompleteDesignStageDialog";
import { ConceptDossierPanel } from "./design/ConceptDossierPanel";

vi.mock("@/components/layout/AdminLayout", () => ({
  default: ({ children }: { children: ReactNode }) => children,
}));
vi.mock("@/lib/i18n", () => {
  const t = (key: string) => key;
  return { useI18n: () => ({ t, lang: "en" }) };
});
const grants = vi.hoisted(() => new Set<string>());
vi.mock("@/hooks/usePermissions", () => ({
  usePermissions: () => ({ has: (code: string) => grants.has(code) }),
}));
vi.mock("@/components/ui/scrollable-tabs-list", async () => ({
  ScrollableTabsList: (await import("@/components/ui/tabs")).TabsList,
}));
vi.mock("./design/DesignScheduleTab", () => ({ DesignScheduleTab: () => null }));

afterEach(() => {
  cleanup();
  grants.clear();
  vi.restoreAllMocks();
  vi.unstubAllGlobals();
});

function Location() {
  const { pathname, search } = useLocation();
  return (
    <output>
      {pathname}
      {search}
    </output>
  );
}

it("submits the selected Opportunity design manager and the suggested contract", async () => {
  vi.stubGlobal(
    "ResizeObserver",
    class {
      observe() {}
      unobserve() {}
      disconnect() {}
    },
  );
  if (!Element.prototype.scrollIntoView) {
    Object.defineProperty(Element.prototype, "scrollIntoView", {
      configurable: true,
      value: vi.fn(),
    });
    onTestFinished(() => {
      Reflect.deleteProperty(Element.prototype, "scrollIntoView");
    });
  }
  grants.add("crm.contracts.view");
  const lookup = vi.spyOn(api, "get").mockImplementation(async (url) => {
    if (url === "/opportunities/3")
      return { data: { id: 3, customerId: 5, operationalProjectId: 9, stage: "Discovery" } };
    if (url === "/opportunities/3/design-project")
      return {
        data: {
          state: "create",
          canAssignTeam: true,
          suggestedContract: { id: 11, contractNumber: "HD-NICON-11" },
        },
      };
    if (url === "/operational-projects")
      return { data: { items: [{ id: 9, code: "PJ-9", name: "Factory" }], total: 1 } };
    return { data: { items: [], total: 0 } };
  });
  vi.spyOn(adminApi, "getPeopleDirectory").mockResolvedValue({
    data: { items: [{ id: 42, fullName: "Design manager Nguyen" }] },
  } as Awaited<ReturnType<typeof adminApi.getPeopleDirectory>>);
  const save = vi.spyOn(api, "post").mockResolvedValue({ data: { created: true } });
  render(
    <MemoryRouter>
      <OpportunityDesignCreateDialog
        opportunityId={3}
        open
        onOpenChange={() => undefined}
        onDone={() => undefined}
      />
    </MemoryRouter>,
  );

  expect(await screen.findByText("HD-NICON-11")).toBeVisible();
  expect(lookup).toHaveBeenCalledWith(
    "/contracts",
    expect.objectContaining({ params: expect.objectContaining({ direction: "Upstream" }) }),
  );
  await waitFor(() =>
    expect(lookup).toHaveBeenCalledWith(
      "/contracts",
      expect.objectContaining({
        params: expect.objectContaining({ direction: "Upstream", operationalProjectId: 9 }),
      }),
    ),
  );
  fireEvent.click(screen.getByText("designProjects.form.designManagerNone"));
  fireEvent.click(await screen.findByText("Design manager Nguyen"));
  fireEvent.click(screen.getByTestId("opportunity-design-submit"));
  await waitFor(() =>
    expect(save).toHaveBeenCalledWith(
      "/opportunities/3/design-project",
      expect.objectContaining({ contractId: 11, operationalProjectId: 9, designManagerUserId: 42 }),
      expect.anything(),
    ),
  );
});

const stagePreview = {
  canEdit: true,
  canFinalize: true,
  canApprove: true,
  conceptRevisionId: 4,
  selectedConceptOptionId: 3,
  conceptOptions: [{ id: 3, name: "North wing", revisionNumber: 0 }],
  files: [{ id: 8, sha256: "a".repeat(64) }],
  missingItems: [],
  discardedOptions: [],
  designLeadNames: [],
  skippedDrawings: [],
};

const conceptProject = {
  id: 7,
  operationalProjectId: 2,
  currentStage: "Concept",
  status: "Active",
} as DesignProjectResponse;

it("opens Concept files with the dossier scope rather than the project document list", async () => {
  vi.spyOn(api, "get").mockResolvedValue({ data: [] });
  const documents = vi.spyOn(adminApi, "listProjectDocuments");
  render(
    <ConceptDossierPanel
      projectId={2}
      designProjectId={7}
      optionId={3}
      reviews={[]}
      canManage={false}
      locked
      onChanged={() => undefined}
    />,
  );
  await waitFor(() => expect(documents).toHaveBeenCalledExactlyOnceWith(2, 7));
});

it.each(["ClientChangesRequested", "Rejected"] as const)(
  "records %s when retrieving the document list fails",
  async (decision) => {
    vi.spyOn(api, "get").mockImplementation(async (url) => {
      if (url.endsWith("/complete-stage")) return { data: stagePreview };
      throw new Error("Documents unavailable");
    });
    const listDocuments = vi.spyOn(adminApi, "listProjectDocuments");
    const save = vi.spyOn(api, "post").mockResolvedValue({ data: {} });
    const prefix = "designProjects.reviews.complete";
    render(
      <CompleteDesignStageDialog
        project={conceptProject}
        stage="Concept"
        onChanged={() => undefined}
        onOpenReviews={() => undefined}
      />,
    );

    fireEvent.click(screen.getByRole("button", { name: prefix + ".title" }));
    fireEvent.change(await screen.findByLabelText(prefix + ".decision"), {
      target: { value: decision },
    });
    for (const [field, value] of [
      ["reason", "Adjust the entry"],
      ["speaker", "Client"],
      ["channel", "Meeting"],
      ["date", "2026-10-21"],
    ])
      fireEvent.change(screen.getByLabelText(prefix + "." + field), { target: { value } });
    fireEvent.click(screen.getByRole("button", { name: prefix + ".save" }));

    expect(listDocuments).toHaveBeenCalledWith(2, 7);
    await waitFor(() =>
      expect(save).toHaveBeenCalledWith(
        "/design-projects/7/reviews/complete-stage",
        expect.objectContaining({
          decision,
          conceptRevisionId: 4,
          clientDecisionStatedOn: "2026-10-21",
        }),
        expect.anything(),
      ),
    );
  },
);

it("keeps the only Concept option selected and retries a lost upload response with the same key", async () => {
  vi.spyOn(api, "get").mockImplementation(async (url) => ({
    data: url.endsWith("/complete-stage") ? stagePreview : [],
  }));
  const upload = vi
    .spyOn(api, "post")
    .mockRejectedValueOnce(new Error("Upload response lost"))
    .mockResolvedValueOnce({ data: { id: 9 } });
  const prefix = "designProjects.reviews.complete";
  render(
    <CompleteDesignStageDialog
      project={conceptProject}
      stage="Concept"
      onChanged={() => undefined}
      onOpenReviews={() => undefined}
    />,
  );
  fireEvent.click(screen.getByRole("button", { name: prefix + ".title" }));
  const option = await screen.findByLabelText(prefix + ".option");
  expect(option).toHaveValue("3");
  expect(within(option).getByRole("option", { name: prefix + ".choose" })).toBeDisabled();

  const uploadButton = screen.getByRole("button", { name: "concepts.dossier.uploadAcceptance" });
  const file = new File(["signed"], "TK-M03.pdf", { type: "application/pdf" });
  const input = screen.getByRole("dialog").querySelector('input[type="file"]')!;
  fireEvent.change(input, { target: { files: [file] } });
  fireEvent.click(uploadButton);
  await waitFor(() => expect(upload).toHaveBeenCalledTimes(1));
  await waitFor(() => expect(uploadButton).toBeEnabled());
  fireEvent.click(uploadButton);
  await waitFor(() => expect(upload).toHaveBeenCalledTimes(2));
  expect(upload.mock.calls[0][2]?.headers?.["Idempotency-Key"]).toBeTruthy();
  expect(upload.mock.calls[1][2]?.headers?.["Idempotency-Key"]).toBe(
    upload.mock.calls[0][2]?.headers?.["Idempotency-Key"],
  );
});

it("redirects old coordination links to the second design tab with the task intact", async () => {
  vi.spyOn(api, "get").mockResolvedValue({
    data: {
      id: 7,
      projectCode: "DP-7",
      name: "West site",
      currentStage: "Concept",
      status: "Active",
    },
    headers: {},
  });
  render(
    <MemoryRouter initialEntries={["/admin/design-projects/7/coordination?tab=schedule&taskId=12"]}>
      <Location />
      <Routes>
        <Route
          path="/admin/design-projects/:id/coordination"
          element={<DesignProjectDetail group="coordination" />}
        />
        <Route path="/admin/design-projects/:id" element={<DesignProjectDetail />} />
      </Routes>
    </MemoryRouter>,
  );
  const tabs = await screen.findAllByRole("tab");
  expect(tabs[0]).toHaveTextContent("designProjects.detail.tab.overview");
  expect(tabs[1]).toHaveTextContent("designProjects.detail.tab.schedule");
  expect(tabs[1]).toHaveAttribute("aria-selected", "true");
  expect(screen.getByText("/admin/design-projects/7?tab=schedule&taskId=12")).toBeVisible();
});

it("shows pending and returned assignments while plan progress is unavailable", async () => {
  vi.spyOn(api, "get").mockImplementation(async (url, config) => {
    if (url.endsWith("/design-schedule")) {
      const query = config?.params as { assignedToMe?: boolean; page?: number } | undefined;
      return {
        data: {
          progressPercent: null,
          tasks: {
            page: query?.page ?? 1,
            totalCount: 101,
            items:
              query?.page === 2
                ? [
                    {
                      id: 101,
                      name: "Approved drawing on the last page",
                      status: "Completed",
                      approvalStatus: "Approved",
                      plannedEnd: "2026-09-04",
                    },
                  ]
                : query?.assignedToMe
                  ? [
                      {
                        id: 1,
                        name: "Pending drawing",
                        status: "Completed",
                        approvalStatus: "Pending",
                        plannedEnd: "2026-09-02",
                        overdue: true,
                      },
                      {
                        id: 2,
                        name: "Returned drawing",
                        status: "InProgress",
                        approvalStatus: "Rejected",
                        reviewComment: "Check the dimensions",
                        plannedEnd: "2026-09-03",
                      },
                    ]
                  : [],
          },
        },
        headers: {},
      };
    }
    if (url.endsWith("/reviews")) return { data: [], headers: {} };
    return {
      data: {
        id: 7,
        projectCode: "DP-7",
        name: "West site",
        currentStage: "Concept",
        status: "Active",
        operationalProjectId: 8,
      },
      headers: {},
    };
  });
  render(
    <MemoryRouter initialEntries={["/admin/design-projects/7"]}>
      <Routes>
        <Route path="/admin/design-projects/:id" element={<DesignProjectDetail />} />
      </Routes>
    </MemoryRouter>,
  );
  expect(await screen.findByText("Pending drawing")).toBeVisible();
  expect(screen.getByText("designProjects.overview.mine.pending")).toBeVisible();
  expect(screen.getByText(/Check the dimensions/)).toBeVisible();
  expect(screen.getByText("designProjects.overview.mine.noProgress")).toBeVisible();
  fireEvent.click(screen.getByTestId("pagination-next"));
  expect(await screen.findByText("Approved drawing on the last page")).toBeVisible();
  expect(screen.getByText("designProjects.overview.mine.done")).toBeVisible();
  expect(screen.getByTestId("pagination-next")).toBeDisabled();
});
