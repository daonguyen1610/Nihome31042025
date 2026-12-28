import api from "@/lib/api";
import type { DaysSetting } from "@/services/admin/myWorkApi";
import { postIdempotent } from "@/services/admin/helpers";

export const COMPLAINT_KINDS = ["Complaint", "Warranty"] as const;
export type ComplaintKind = (typeof COMPLAINT_KINDS)[number];
export type ComplaintStatus = "New" | "Assigned" | "InProgress" | "Closed";
export type ComplaintResolutionMode = "WrittenReply" | "FixPlan";
export type ComplaintFileKind = "Photo" | "CustomerConfirmation";

export interface ComplaintFile {
  id: number;
  kind: ComplaintFileKind;
  fileName: string;
  fileSize: number;
  createdAt: string;
}

export interface ComplaintEvent {
  fromStatus: ComplaintStatus;
  toStatus: ComplaintStatus;
  actorUserId: number;
  actorName: string;
  note: string | null;
  createdAt: string;
  dueOn: string | null;
}

export interface ComplaintImprovement {
  ownerUserId: number;
  ownerName: string;
  cause: string | null;
  prevention: string | null;
  dueOn: string | null;
  effectivenessNote: string | null;
  createdAt: string;
  doneAt: string | null;
  canEdit: boolean;
}

export interface ComplaintTask {
  step: "FixPlan" | "Improvement";
  taskId: number;
  workPackageId: number;
  title: string;
  assigneeName: string;
  plannedEnd: string;
  status: string;
}
export interface Complaint {
  id: number;
  operationalProjectId: number;
  code: string;
  projectCode: string;
  projectName: string;
  customerName: string;
  customerArchived?: boolean;
  kind: ComplaintKind;
  content: string;
  receivedOn: string;
  lateEntryDays: number;
  dueOn: string | null;
  isOverdue: boolean;
  status: ComplaintStatus;
  createdByUserId: number;
  createdByName: string;
  assigneeUserId: number | null;
  assigneeName: string | null;
  resolutionMode: ComplaintResolutionMode | null;
  resolutionNote: string | null;
  customerConfirmationNote: string | null;
  customerConfirmedOn: string | null;
  isJustified: boolean | null;
  closedAt: string | null;
  createdAt: string;
  rowVersion: string;
  canAssign: boolean;
  canHandle: boolean;
  onBehalfOfName: string | null;
  ownTicketHandlerName: string | null;
  files: ComplaintFile[];
  events: ComplaintEvent[];
  improvement: ComplaintImprovement | null;
  tasks: ComplaintTask[];
}

export interface ComplaintReferences {
  projects: {
    id: number;
    code: string;
    name: string;
    customerName: string;
    customerArchived?: boolean;
  }[];
  handlers: { userId: number; name: string }[];
}

export interface ComplaintDraft {
  operationalProjectId: number;
  kind: ComplaintKind;
  content: string;
  receivedOn: string;
}

export type ComplaintTurn = "assign" | "resolve" | "close";

/** The step this person owes the ticket right now, or null when the ball is not in their court. */
export function complaintTurn(complaint: Complaint): ComplaintTurn | null {
  if (complaint.status === "New") return complaint.canAssign ? "assign" : null;
  if (!complaint.canHandle) return null;
  if (complaint.status === "Assigned") return "resolve";
  if (complaint.status === "InProgress") return "close";
  return null;
}

const base = "/complaints";

export const complaintsApi = {
  handlingDaysSetting: (kind: ComplaintKind) =>
    api.get<DaysSetting>(`/site-settings/complaint-handling-days/${kind}`),
  setHandlingDaysSetting: (kind: ComplaintKind, days: number) =>
    api.put<DaysSetting>(`/site-settings/complaint-handling-days/${kind}`, { days }),
  list: (status?: ComplaintStatus) => api.get<Complaint[]>(base, { params: { status } }),
  references: () => api.get<ComplaintReferences>(`${base}/references`),
  file: (id: number, fileId: number) =>
    api.get<Blob>(`${base}/${id}/files/${fileId}`, { responseType: "blob" }),
  create: (draft: ComplaintDraft) => postIdempotent<Complaint>(base, draft),
  addFile: (id: number, kind: ComplaintFileKind, file: File) => {
    const form = new FormData();
    form.append("kind", kind);
    form.append("file", file);
    return api.post<Complaint>(`${base}/${id}/files`, form);
  },
  assign: (id: number, assigneeUserId: number, rowVersion: string) =>
    postIdempotent<Complaint>(`${base}/${id}/assign`, { assigneeUserId, rowVersion }),
  taskPeople: (id: number) =>
    api.get<{ userId: number; name: string }[]>(`${base}/${id}/task-people`),
  resolution: (
    id: number,
    body: {
      mode: ComplaintResolutionMode;
      note: string;
      taskAssigneeUserId: number | null;
      taskDueOn: string | null;
    },
    rowVersion: string,
  ) => api.post<Complaint>(`${base}/${id}/resolution`, { ...body, rowVersion }),
  close: (
    id: number,
    body: {
      customerConfirmationNote: string;
      customerConfirmedOn: string | null;
      isJustified: boolean;
      improvementDueOn: string | null;
    },
    rowVersion: string,
  ) => postIdempotent<Complaint>(`${base}/${id}/close`, { ...body, rowVersion }),
  reopen: (id: number, reason: string, rowVersion: string) =>
    postIdempotent<Complaint>(`${base}/${id}/reopen`, { reason, rowVersion }),
  saveImprovement: (
    id: number,
    body: {
      cause: string;
      prevention: string;
      dueOn: string | null;
      effectivenessNote: string;
      done: boolean;
    },
  ) => api.put<Complaint>(`${base}/${id}/improvement`, body),
};
