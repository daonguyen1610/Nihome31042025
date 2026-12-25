import api from "@/lib/api";
import type { QuoteApprovalChainStep } from "@/services/admin/types/quotes";

export const HR_REQUEST_TYPES = ["Leave", "Resignation", "Recruitment"] as const;
export type HrRequestType = (typeof HR_REQUEST_TYPES)[number];

export const HR_REQUEST_STATUSES = [
  "Pending",
  "Returned",
  "Approved",
  "Rejected",
  "Withdrawn",
] as const;
export type HrRequestStatus = (typeof HR_REQUEST_STATUSES)[number];

export const HR_RECRUIT_REASONS = ["Reserve", "Replacement", "Seasonal", "Collaborator"] as const;
export const HR_WORKING_TIMES = ["FullTime", "PartTime", "Seasonal"] as const;

export interface HrRequestSummary {
  id: number;
  code: string;
  type: HrRequestType;
  status: HrRequestStatus;
  requesterName: string;
  currentApproverName: string | null;
  leaveFrom: string | null;
  leaveTo: string | null;
  lastWorkingDate: string | null;
  position: string | null;
  quantity: number | null;
  neededBy: string | null;
}

export interface HrRequestList {
  items: HrRequestSummary[];
  total: number;
  statusCounts: Partial<Record<HrRequestStatus, number>>;
  creatableTypes: HrRequestType[];
  canViewAll: boolean;
}

export interface HrCalendarLeave {
  id: number;
  code: string;
  requesterName: string;
  from: string;
  to: string;
  status: "Pending" | "Approved";
  mine: boolean;
}

export interface HrCalendar {
  holidays: { date: string; name: string }[];
  leaves: HrCalendarLeave[];
  workingDays: string[];
}

export interface HrRequestDetail extends HrRequestSummary {
  requesterUserId: number;
  submittedAt: string;
  currentStepName: string | null;
  decisionNumber: string | null;
  accessLockedAt: string | null;
  driveRemovedAt: string | null;
  reason: string;
  rowVersion: string;
  handoverUserId: number | null;
  handoverName: string | null;
  recruitReason: (typeof HR_RECRUIT_REASONS)[number] | null;
  workingTime: (typeof HR_WORKING_TIMES)[number] | null;
  requirements: string | null;
  departmentLabelKey: string | null;
  noticeDays: number | null;
  leaveWorkingDays: number | null;
  decisionDate: string | null;
  driveRemovedByName: string | null;
  noEligibleDelegate: boolean;
  steps: {
    order: number;
    name: string;
    approverName: string;
    state: "Approved" | "Current" | "Waiting";
    decidedAt: string | null;
  }[];
  events: {
    action: string;
    actorName: string | null;
    onBehalfOfName: string | null;
    note: string | null;
    at: string;
  }[];
  openWork: {
    kind: "Task" | "Approval" | "Package";
    code: string;
    title: string;
    linkUrl: string;
  }[];
  openWorkCounts: Record<string, number>;
  actions: {
    canDecide: boolean;
    needsReceiver: boolean;
    canResubmit: boolean;
    canWithdraw: boolean;
    canChangeReceiver: boolean;
    canCancel: boolean;
    canCorrectApprovedLeave: boolean;
    canRecordDecision: boolean;
    canConfirmDrive: boolean;
  };
}

export interface HrRequestInput {
  type: HrRequestType;
  reason: string;
  approverUserIds: number[];
  leaveFrom?: string | null;
  leaveTo?: string | null;
  lastWorkingDate?: string | null;
  handoverUserId?: number | null;
  position?: string | null;
  quantity?: number | null;
  recruitReason?: string | null;
  workingTime?: string | null;
  neededBy?: string | null;
  requirements?: string | null;
  rowVersion?: string;
}

export interface HrReceiver {
  id: number;
  name: string;
  departmentLabelKey: string | null;
}

export const hrRequestsApi = {
  list: (
    params: {
      type?: HrRequestType;
      status?: HrRequestStatus;
      search?: string;
      skip: number;
      take: number;
    },
    signal?: AbortSignal,
  ) => api.get<HrRequestList>("/hr-requests", { params, signal }),
  calendar: (params: { from: string; to: string; lang: string }, signal?: AbortSignal) =>
    api.get<HrCalendar>("/hr-requests/calendar", { params, signal }),
  get: (id: number) => api.get<HrRequestDetail>(`/hr-requests/${id}`),
  chain: (type: HrRequestType) =>
    api.get<QuoteApprovalChainStep[]>("/hr-requests/approval-chain", { params: { type } }),
  receivers: (leaverUserId: number) =>
    api.get<HrReceiver[]>("/hr-requests/people", { params: { leaverUserId } }),
  create: (body: HrRequestInput) => api.post<HrRequestDetail>("/hr-requests", body),
  resubmit: (id: number, body: HrRequestInput) =>
    api.put<HrRequestDetail>(`/hr-requests/${id}`, body),
  decide: (
    id: number,
    body: {
      action: "Approve" | "Return" | "Reject";
      note?: string;
      handoverUserId?: number | null;
      rowVersion: string;
    },
  ) => api.post<HrRequestDetail>(`/hr-requests/${id}/decision`, body),
  withdraw: (id: number, rowVersion: string) =>
    api.post<HrRequestDetail>(`/hr-requests/${id}/withdraw`, { rowVersion }),
  cancel: (id: number, note: string, rowVersion: string) =>
    api.post<HrRequestDetail>(`/hr-requests/${id}/cancel`, { note, rowVersion }),
  correctApprovedLeave: (
    id: number,
    action: "cancel" | "return",
    note: string,
    rowVersion: string,
  ) =>
    api.post<HrRequestDetail>(`/hr-requests/${id}/${action}-approved-leave`, { note, rowVersion }),
  setReceiver: (id: number, handoverUserId: number, rowVersion: string) =>
    api.put<HrRequestDetail>(`/hr-requests/${id}/receiver`, { handoverUserId, rowVersion }),
  recordDecision: (
    id: number,
    body: { decisionNumber: string; decisionDate: string; rowVersion: string },
  ) => api.post<HrRequestDetail>(`/hr-requests/${id}/resignation-decision`, body),
  confirmDriveRemoved: (id: number, rowVersion: string) =>
    api.post<HrRequestDetail>(`/hr-requests/${id}/drive-access-removed`, { rowVersion }),
};
