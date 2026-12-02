import api from "@/lib/api";

export interface MyWorkItem {
  source: "WorkTask" | "DesignTask";
  id: number;
  code: string;
  title: string;
  containerCode?: string | null;
  containerName?: string | null;
  isInternal: boolean;
  relation: "Assigned" | "Created";
  assigneeName?: string | null;
  status: string;
  isOpen: boolean;
  progressPercent: number;
  plannedStart?: string | null;
  plannedEnd?: string | null;
  isToday: boolean;
  isDueSoon: boolean;
  isOverdue: boolean;
  overdueDays?: number | null;
  isPriority: boolean;
  linkUrl: string;
  /** Work tasks only: what the status endpoints need. */
  containerId?: number | null;
  rowVersion?: string | null;
  /** True when the task waits for its assigner after the work is done. */
  requiresVerification: boolean;
}

export interface MyWorkResponse {
  today: string;
  dueSoonDays: number;
  items: MyWorkItem[];
}

/** The "sắp đến hạn" window ADMIN sets, with the range the server accepts. */
export interface MyWorkDueSoonSetting {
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

export const myWorkApi = {
  get: (params: { from?: string; to?: string } = {}) =>
    api.get<MyWorkResponse>("/my-work", { params }),
  dueSoonSetting: () => api.get<MyWorkDueSoonSetting>("/site-settings/my-work-due-soon"),
  setDueSoonSetting: (days: number) =>
    api.put<MyWorkDueSoonSetting>("/site-settings/my-work-due-soon", { days }),
  /** Days between two overdue reminders of one work task; same shape as the due-soon setting. */
  overdueReminderSetting: () =>
    api.get<MyWorkDueSoonSetting>("/site-settings/work-task-overdue-reminder"),
  setOverdueReminderSetting: (days: number) =>
    api.put<MyWorkDueSoonSetting>("/site-settings/work-task-overdue-reminder", { days }),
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
