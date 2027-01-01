import type { ReactNode } from "react";
import "@testing-library/jest-dom/vitest";
import { cleanup, render, screen } from "@testing-library/react";
import { MemoryRouter, Route, Routes, useLocation } from "react-router-dom";
import { afterEach, expect, it, vi } from "vitest";
import api from "@/lib/api";
import DesignProjectDetail from "./DesignProjectDetail";

vi.mock("@/components/layout/AdminLayout", () => ({
  default: ({ children }: { children: ReactNode }) => children,
}));
vi.mock("@/lib/i18n", () => {
  const t = (key: string) => key;
  return { useI18n: () => ({ t, lang: "en" }) };
});
vi.mock("@/hooks/usePermissions", () => ({ usePermissions: () => ({ has: () => false }) }));
vi.mock("@/components/ui/scrollable-tabs-list", async () => ({
  ScrollableTabsList: (await import("@/components/ui/tabs")).TabsList,
}));
vi.mock("./design/DesignScheduleTab", () => ({ DesignScheduleTab: () => null }));

afterEach(() => {
  cleanup();
  vi.restoreAllMocks();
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
      return {
        data: {
          progressPercent: null,
          tasks: {
            totalCount: 2,
            items: (config?.params as { assignedToMe?: boolean } | undefined)?.assignedToMe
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
});
