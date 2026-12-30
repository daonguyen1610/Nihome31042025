import "@testing-library/jest-dom/vitest";
import { cleanup, render, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter, useLocation } from "react-router-dom";
import { afterEach, expect, it, vi } from "vitest";
import api from "@/lib/api";
import { ProjectMasterSchedule } from "./ProjectMasterSchedule";

vi.mock("@/lib/i18n", () => {
  const t = (key: string) => key;
  return { useI18n: () => ({ t, lang: "en" }) };
});
vi.mock("@/store", () => ({ useAppSelector: () => 7 }));
vi.mock("@/hooks/usePermissions", () => ({ usePermissions: () => ({ has: () => false }) }));
vi.mock("@/hooks/useApprovalEmailSwitches", () => ({
  useApprovalEmailSwitches: () => () => false,
}));
vi.mock("@/hooks/useOnBehalfDecisions", () => ({ useOnBehalfDecisions: () => () => null }));
vi.mock("@/components/admin/DelegatedDecisions", () => ({ DelegatedDecisionHistory: () => null }));

afterEach(() => {
  cleanup();
  vi.restoreAllMocks();
  vi.unstubAllGlobals();
});

function Search() {
  return <output>{useLocation().search}</output>;
}

function showSchedule(subPlan: string) {
  vi.stubGlobal("matchMedia", () => ({ matches: false }));
  const items = ["Foundation", "Drawings", "Excavation"].map((title, index) => ({
    title,
    nodeId: String(index + 1),
    parentNodeId: index ? "1" : null,
    wbsCode: index ? `1.${index}` : "1",
    plannedStart: "2026-06-01",
    plannedEnd: "2026-06-10",
    sortOrder: index,
  }));
  const schedule = {
    publishedRevisionId: 3,
    revisions: [{ id: 3, version: 1, status: "Published", items }],
  };
  const counts = { uncountedCount: 0, overdueCount: 0, unlinkedOpenCount: 0 };
  const progress = {
    revisionVersion: 1,
    status: "OnTrack",
    actualPercent: 45,
    planPercent: 50,
    leafCount: 2,
    linkedLeafCount: 2,
    thresholdPercent: 5,
    contract: { daysDifference: null },
    quantity: { state: "Hidden" },
    subPlans: [
      { ...counts, key: "design", kind: "Design", linkedCount: 1, actualPercent: 90 },
      { ...counts, key: "construction", kind: "Construction", linkedCount: 1, actualPercent: 0 },
      {
        ...counts,
        key: "department:4",
        kind: "Department",
        departmentLabelKey: "rbac.group.finance",
        linkedCount: 0,
        actualPercent: null,
        unlinkedOpenCount: 3,
      },
    ],
    rows: [
      { ...items[1], status: "OnTrack", linkedCount: 1, subPlanKeys: ["design"] },
      { ...items[2], status: "Delayed", linkedCount: 1, subPlanKeys: ["construction"] },
    ],
  };
  vi.spyOn(api, "get").mockImplementation(async (url) => ({
    data: url.endsWith("/progress") ? progress : schedule,
    headers: {},
  }));
  render(
    <MemoryRouter initialEntries={[`/?tab=schedule&subPlan=${subPlan}`]}>
      <ProjectMasterSchedule projectId={7} />
      <Search />
    </MemoryRouter>,
  );
}

it("keeps ancestors and project totals while filtering the WBS and status counts", async () => {
  showSchedule("design");
  const plans = within(
    await screen.findByRole("table", { name: "projectScheduleProgress.subPlans.title" }),
  );
  const rows = within(screen.getByTestId("master-schedule-rows"));
  expect(rows.getByText("Foundation")).toBeVisible();
  expect(rows.getByText("Drawings")).toBeVisible();
  expect(rows.queryByText("Excavation")).toBeNull();
  expect(rows.getByRole("button", { name: "projectScheduleProgress.row.Delayed 0" })).toBeVisible();
  expect(plans.getByText("projectScheduleProgress.row.Unlinked")).toBeVisible();
  expect(plans.getByText("0%")).toBeVisible();
  await userEvent.click(
    plans.getByRole("button", { name: "projectScheduleProgress.work.source.Construction" }),
  );
  expect(screen.getByText("?tab=schedule&subPlan=construction")).toBeVisible();
  expect(rows.queryByText("Drawings")).toBeNull();
  expect(rows.getByText("Excavation")).toBeVisible();
  expect(screen.getByText("45%")).toBeVisible();
  await userEvent.click(
    rows.getByRole("button", { name: "projectScheduleProgress.row.Delayed 1" }),
  );
  expect(rows.queryByText("Foundation")).toBeNull();
  expect(rows.getByText("Excavation")).toBeVisible();
});

it("ignores unknown keys and lets the viewer clear a department filter with no matches", async () => {
  showSchedule("unknown");
  const supply = await screen.findByRole("button", { name: "rbac.group.finance" });
  expect(screen.getByText("Drawings")).toBeVisible();
  expect(screen.getByText("Excavation")).toBeVisible();
  await userEvent.click(supply);
  expect(screen.getByText("common.noResults")).toBeVisible();
  await userEvent.click(
    screen.getByRole("button", { name: "projectScheduleProgress.subPlans.showAll" }),
  );
  expect(screen.getByText("?tab=schedule")).toBeVisible();
  expect(screen.getByText("Excavation")).toBeVisible();
});
