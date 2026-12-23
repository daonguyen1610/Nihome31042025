import api, { withIdempotencyKey } from "@/lib/api";
import type { PendingApprovalItem } from "./myWorkApi";

export interface MeetingSource {
  minuteId: number;
  operationalProjectId: number;
  title: string;
  meetingDate: string;
  confirmers: MeetingPerson[];
}

export interface MeetingPerson {
  id: number;
  name: string;
  email: string | null;
  roleLabelKey: string | null;
  roleName: string | null;
  departmentId: number | null;
  departmentLabelKey: string | null;
}

type MeetingFields = {
  meetingDate: string;
  title: string;
  attendees?: string | null;
  content?: string | null;
};

export interface MeetingTask {
  taskId: number;
  workPackageId: number;
  assigneeName: string;
  confirmerName?: string | null;
  dueOn: string;
  status: string;
  progressPercent: number;
}

export interface MeetingConclusion {
  id: number;
  text: string;
  task: MeetingTask | null;
}

export interface ProjectMeeting extends MeetingFields {
  id: number;
  rowVersion: string;
  createdByName: string;
  createdAt: string;
  updatedAt: string;
  conclusions: MeetingConclusion[];
  history: {
    changedByName: string;
    changedAt: string;
    before: MeetingFields & { conclusions: string[] };
  }[];
}

export interface MeetingDraft extends MeetingFields {
  conclusions: { id: number | null; text: string }[];
}

interface MeetingList {
  canManage: boolean;
  assignees: MeetingPerson[];
  confirmers: MeetingPerson[];
  meetings: ProjectMeeting[];
}

type WeeklyTask = Pick<
  MeetingTask,
  "taskId" | "workPackageId" | "assigneeName" | "dueOn" | "status"
> & {
  title: string;
};

interface WeeklySummary {
  from: string;
  to: string;
  completed: WeeklyTask[];
  overdue: WeeklyTask[];
  pendingApprovals: PendingApprovalItem[];
}

const base = (projectId: number) => `/operational-projects/${projectId}/meetings`;

export const projectMeetingsApi = {
  list: (projectId: number, signal?: AbortSignal) =>
    api.get<MeetingList>(base(projectId), { signal }),
  weeklySummary: (projectId: number, signal?: AbortSignal) =>
    api.get<WeeklySummary>(`${base(projectId)}/weekly-summary`, { signal }),
  create: (projectId: number, draft: MeetingDraft, key: string) =>
    api.post<ProjectMeeting>(base(projectId), draft, withIdempotencyKey(key)),
  update: (projectId: number, minuteId: number, draft: MeetingDraft, rowVersion: string) =>
    api.put<ProjectMeeting>(`${base(projectId)}/${minuteId}`, { ...draft, rowVersion }),
  assignTask: (
    projectId: number,
    minuteId: number,
    conclusionId: number,
    body: {
      assigneeUserId: number;
      confirmerUserId: number;
      dueOn: string;
      projectScheduleNodeId?: string;
      scheduleOverrunReason?: string;
    },
  ) =>
    api.post<ProjectMeeting>(
      `${base(projectId)}/${minuteId}/conclusions/${conclusionId}/task`,
      body,
    ),
};
