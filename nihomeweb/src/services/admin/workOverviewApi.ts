import api from "@/lib/api";

export type OverviewScope = "company" | "department" | "mine";
export type OverviewMeasure = "projects" | "progress" | "quantity" | "cost";

export interface OverviewSegment {
  key: string;
  value: number;
}

export interface OverviewRow {
  projectId: number;
  projectCode: string;
  projectName: string;
  status?: string | null;
  percent?: number | null;
  planPercent?: number | null;
  delayPercent?: number | null;
  isDelayed: boolean;
  snapshotDate?: string | null;
  actual?: number | null;
  budget?: number | null;
  reason?: string | null;
  unmatchedCodeCount?: number;
  segments?: OverviewSegment[] | null;
}

export interface WorkOverview {
  state: "Ready" | "NoProjects" | "NoData";
  percent?: number | null;
  planPercent?: number | null;
  delayPercent?: number | null;
  segments: OverviewSegment[];
  includedCount: number;
  totalCount: number;
  delayedCount: number;
  oldestSnapshot?: string | null;
  unpricedProjectCount: number;
  contractCount?: number | null;
  actualTotal?: number | null;
  budgetTotal?: number | null;
  rows: OverviewRow[];
}

export interface OverviewDepartment {
  key: string;
  kind: "Design" | "Construction" | "Department";
  labelKey?: string | null;
}

export const workOverviewApi = {
  get: (measure: OverviewMeasure, scope: OverviewScope, department?: string) =>
    api.get<WorkOverview>(`/work-overview/${measure}`, {
      params: { scope, department: department || undefined },
    }),
  departments: () => api.get<OverviewDepartment[]>("/work-overview/departments"),
};
