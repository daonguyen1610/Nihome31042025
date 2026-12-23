import type {
  ProjectScheduleResponse,
  ScheduleFrameResponse,
} from "@/services/admin/types/operationalProjects";

export const OVERRUN_REASON_MAX_LENGTH = 500;
const OVERRUN_CODE = "SCHEDULE_OVERRUN_REASON_REQUIRED";

export function publishedScheduleItems(schedule: ProjectScheduleResponse | null | undefined) {
  const published = schedule?.revisions.find(
    (revision) => revision.id === schedule.publishedRevisionId,
  );
  return published?.items ?? [];
}

export interface OverrunParams {
  wbsCode: string;
  itemEnd: string;
  taskEnd: string;
  daysOver: number;
  contractDaysOver: number;
}

/** The server's details when a save needs an explanation; null for any other failure. */
export function overrunParams(cause: unknown): OverrunParams | null {
  const data = (cause as { response?: { data?: { code?: string; params?: OverrunParams } } })
    ?.response?.data;
  return data?.code === OVERRUN_CODE && data.params ? data.params : null;
}

/** True when the task's dates still need a change or an explanation. */
export function needsScheduleAction(frame: ScheduleFrameResponse | null | undefined): boolean {
  return Boolean(
    frame &&
    (frame.startsBeforeItem ||
      frame.overrunState === "OverrunUnexplained" ||
      frame.overrunState === "OutsideFrame"),
  );
}
