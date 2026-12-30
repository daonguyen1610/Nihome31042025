import type { TaskPriority } from "@/lib/taskPriority";
import api, { withIdempotencyKey } from "@/lib/api";

export interface MyWorkItem {
  source: "WorkTask" | "DesignTask" | "ConstructionTask";
  id: number;
  code: string;
  title: string;
  containerCode?: string | null;
  containerName?: string | null;
  isInternal: boolean;
  /** Related: copied (CC) on the task, or assignee of a task linked to it before or after. */
  relation: "Assigned" | "Created" | "Related";
  assigneeName?: string | null;
  status: string;
  isOpen: boolean;
  progressPercent: number;
  plannedStart?: string | null;
  plannedEnd?: string | null;
  isToday: boolean;
  /** Open and due today; `isToday` means today falls inside the planned range. */
  isDueToday: boolean;
  /** Open, not late and ahead of the plan for today. */
  isEarly: boolean;
  /** A task the caller added for themselves, which they may edit. */
  isPersonal: boolean;
  note?: string | null;
  isDueSoon: boolean;
  isOverdue: boolean;
  overdueDays?: number | null;
  priority: TaskPriority;
  isPriority: boolean;
  linkUrl: string;
  /** Work tasks only: what the status endpoints need. */
  containerId?: number | null;
  rowVersion?: string | null;
  /** True when the task waits for its assigner after the work is done. */
  requiresVerification: boolean;
  /** True when the caller is the person who confirms or returns the task. */
  canVerify: boolean;
}

export interface MyWorkResponse {
  today: string;
  dueSoonDays: number;
  items: MyWorkItem[];
}

/** A setting in whole days ADMIN sets (sắp đến hạn, nhắc quá hạn), with the range the server accepts. */
export interface DaysSetting {
  days: number;
  min: number;
  max: number;
}

/** A record waiting for the signed-in person to decide it, from any flow. */
export interface PendingApprovalItem {
  source: string;
  id: number;
  code: string;
  title: string;
  projectCode?: string | null;
  submittedAt?: string | null;
  submittedByName?: string | null;
  stepName?: string | null;
  stepNameKey?: string | null;
  /** A completed task the assigner confirms: not an approval flow. */
  isConfirmation: boolean;
  /** Set when the caller decides it as a delegate ("Duyệt thay ..."). */
  onBehalfOfUserName?: string | null;
  linkUrl: string;
}

export interface DailyWorkReportItem {
  sourceType?: string | null;
  sourceId?: number | null;
  title: string;
  progressPercent: number;
  note?: string | null;
}

export interface DailyWorkReport {
  id: number;
  userId: number;
  userName: string;
  reportDate: string;
  proposals?: string | null;
  tomorrowPlan: string;
  submittedAt?: string | null;
  updatedAt?: string | null;
  reviewComment?: string | null;
  reviewedByName?: string | null;
  reviewedAt?: string | null;
  canEdit: boolean;
  canReview: boolean;
  rowVersion: string;
  items: DailyWorkReportItem[];
}

export interface DepartmentDailyReports {
  reportDate: string;
  departmentRoleGroupId: number;
  departmentLabelKey: string;
  reports: DailyWorkReport[];
  missingMembers: { userId: number; name: string }[];
}

/** A task a person adds for themselves; the assignee is always the caller. */
export interface PersonalTask {
  name: string;
  plannedStart: string;
  plannedEnd: string;
  priority: TaskPriority;
  note?: string;
}

export interface PersonalTaskSaved {
  id: number;
  workPackageId: number;
  code: string;
  rowVersion: string;
}

export const myWorkApi = {
  get: (params: { from?: string; to?: string } = {}) =>
    api.get<MyWorkResponse>("/my-work", { params }),
  dueSoonSetting: () => api.get<DaysSetting>("/site-settings/my-work-due-soon"),
  setDueSoonSetting: (days: number) =>
    api.put<DaysSetting>("/site-settings/my-work-due-soon", { days }),
  /** Days between two overdue reminders of one work task; same shape as the due-soon setting. */
  overdueReminderSetting: () => api.get<DaysSetting>("/site-settings/work-task-overdue-reminder"),
  setOverdueReminderSetting: (days: number) =>
    api.put<DaysSetting>("/site-settings/work-task-overdue-reminder", { days }),
  weeklySummaryTime: () => api.get<{ time: string }>("/site-settings/weekly-summary-time"),
  setWeeklySummaryTime: (time: string) =>
    api.put<{ time: string }>("/site-settings/weekly-summary-time", { time }),
  addTask: (body: PersonalTask, idempotencyKey: string) =>
    api.post<PersonalTaskSaved>("/my-work/tasks", body, withIdempotencyKey(idempotencyKey)),
  updateTask: (id: number, body: PersonalTask & { rowVersion: string }) =>
    api.put<PersonalTaskSaved>(`/my-work/tasks/${id}`, body),
  approvals: () => api.get<{ items: PendingApprovalItem[] }>("/my-work/approvals"),
  todayReport: () => api.get<DailyWorkReport>("/my-work/daily-reports/today"),
  myReports: () => api.get<DailyWorkReport[]>("/my-work/daily-reports/mine"),
  submitToday: (body: {
    items: DailyWorkReportItem[];
    proposals?: string | null;
    tomorrowPlan: string;
    rowVersion?: string;
  }) => api.put<DailyWorkReport>("/my-work/daily-reports/today", body),
  departmentReports: (params: { date?: string; departmentId?: number }) =>
    api.get<DepartmentDailyReports>("/my-work/daily-reports/department", { params }),
  review: (id: number, comment: string, rowVersion: string) =>
    api.post<DailyWorkReport>(`/my-work/daily-reports/${id}/review`, { comment, rowVersion }),
};
