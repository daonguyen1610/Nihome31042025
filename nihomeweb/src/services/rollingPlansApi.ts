import type { ConstructionProjectPageParams } from "@/services/constructionProjectPage";
import api, { withIdempotencyKey } from "@/lib/api";

export interface RollingPlanSummary {
  id: number;
  weekStart: string;
  isClosed: boolean;
  lineCount: number;
  lateLineCount: number;
  createdByName: string | null;
}

export interface RollingPlanLine {
  id: number;
  taskId: number;
  wbs: string | null;
  taskName: string;
  responsibleUserId: number;
  responsibleName: string | null;
  expectedWeek1Percent: number;
  expectedWeek2Percent: number;
  obstacle: string | null;
  lateCause: string | null;
  actualPercent: number | null;
  isActualFrozen: boolean;
  hasActual: boolean;
  deviation: number | null;
  isLate: boolean;
  needsCause: boolean;
  isCancelledTask: boolean;
  changes: RollingPlanChange[];
}

export interface RollingPlanChange {
  field: string;
  oldValue: string | null;
  newValue: string | null;
  changedByName: string | null;
  changedAt: string;
}

export interface RollingPlan {
  id: number;
  operationalProjectId: number;
  weekStart: string;
  windowEnd: string;
  isClosed: boolean;
  thresholdPercent: number;
  rowVersion: string;
  nextWeekPlanExists: boolean;
  lines: RollingPlanLine[];
}

export interface RollingPlanSuggestedLine {
  taskId: number;
  wbs: string | null;
  taskName: string;
  plannedStart: string;
  plannedEnd: string;
  progressPercent: number;
  carriedOver: boolean;
}

export interface RollingPlanMember {
  userId: number;
  name: string;
}

export interface RollingPlanMissingCause {
  lineId: number;
  taskName: string;
  deviation: number;
}

export interface RollingPlanPrefill {
  weekStart: string;
  thresholdPercent: number;
  lines: RollingPlanSuggestedLine[];
  members: RollingPlanMember[];
  missingCauses: RollingPlanMissingCause[];
}

export interface RollingPlanLineInput {
  taskId: number;
  responsibleUserId: number;
  expectedWeek1Percent: number;
  expectedWeek2Percent: number;
  obstacle: string | null;
  lateCause: string | null;
}

const base = (projectId: number) => `/operational-projects/${projectId}/construction/rolling-plans`;

export const rollingPlansApi = {
  list: (projectId: number, params?: ConstructionProjectPageParams) =>
    api.get<RollingPlanSummary[]>(base(projectId), { params }),
  /** Without a week, the server picks the current week of the site time zone. */
  prefill: (projectId: number, weekStart?: string) =>
    api.get<RollingPlanPrefill>(`${base(projectId)}/prefill`, { params: { weekStart } }),
  get: (projectId: number, id: number) => api.get<RollingPlan>(`${base(projectId)}/${id}`),
  create: (
    projectId: number,
    weekStart: string,
    lines: RollingPlanLineInput[],
    idempotencyKey: string,
  ) =>
    api.post<RollingPlan>(
      base(projectId),
      { weekStart, lines },
      withIdempotencyKey(idempotencyKey),
    ),
  update: (
    projectId: number,
    id: number,
    lines: RollingPlanLineInput[],
    rowVersion: string,
    idempotencyKey: string,
  ) =>
    api.put<RollingPlan>(
      `${base(projectId)}/${id}`,
      { rowVersion, lines },
      withIdempotencyKey(idempotencyKey),
    ),
  setLateCause: (
    projectId: number,
    id: number,
    lineId: number,
    lateCause: string,
    rowVersion: string,
    idempotencyKey: string,
  ) =>
    api.patch<RollingPlan>(
      `${base(projectId)}/${id}/lines/${lineId}/late-cause`,
      { rowVersion, lateCause },
      withIdempotencyKey(idempotencyKey),
    ),
};
