import type { ConstructionProjectPageParams } from "@/services/constructionProjectPage";
import api from "@/lib/api";
import { postIdempotent } from "@/services/admin/helpers";

export type RfiStatus = "Open" | "Answered" | "Closed";

export interface RfiEntry {
  id: number;
  kind: "Question" | "Answer" | "FollowUp";
  text: string;
  userId: number;
  userName: string;
  createdAt: string;
}

export interface Rfi {
  id: number;
  operationalProjectId: number;
  code: string;
  issuingUnit: string;
  issuerReference: string | null;
  workItem: string;
  subject: string;
  requiredBy: string;
  status: RfiStatus;
  overdue: boolean;
  requestedByUserId: number;
  requestedByName: string;
  assignedToUserId: number;
  assignedToName: string;
  createdAt: string;
  answeredAt: string | null;
  closedAt: string | null;
  rowVersion: string;
  entries: RfiEntry[];
  /** Sent to Thiết kế without a person: waiting for the design department head. */
  awaitingAssignment: boolean;
}

export interface RfiResponder {
  userId: number;
  name: string;
  position: string | null;
}

export interface RfiResponders {
  members: RfiResponder[];
  designHead: RfiResponder | null;
}

export interface RfiQueueItem {
  id: number;
  operationalProjectId: number;
  projectCode: string;
  projectName: string;
  code: string;
  workItem: string;
  subject: string;
  requiredBy: string;
  requestedByName: string;
  createdAt: string;
  rowVersion: string;
}

/** A design task Pháp lý raised for an authority request, waiting for the design head to name a designer. */
export interface PermitDesignQueueItem {
  taskId: number;
  workPackageId: number;
  operationalProjectId: number;
  projectCode: string;
  projectName: string;
  title: string;
  request: string | null;
  dueDate: string;
  rowVersion: string;
}

export interface RfiDraft {
  issuingUnit: string;
  issuerReference: string;
  workItem: string;
  subject: string;
  question: string;
  requiredBy: string;
  assignedToUserId: number;
  routeToDesignHead: boolean;
}

const base = (projectId: number) => `/operational-projects/${projectId}/construction/rfis`;

export const rfisApi = {
  list: (projectId: number, params?: ConstructionProjectPageParams) =>
    api.get<Rfi[]>(base(projectId), { params }),
  responders: (projectId: number) => api.get<RfiResponders>(`${base(projectId)}/responders`),
  queue: (page?: number) => api.get<RfiQueueItem[]>("/rfi-queue", { params: { page } }),
  designers: () => api.get<RfiResponder[]>("/rfi-queue/designers"),
  assign: (id: number, userId: number, rowVersion: string) =>
    postIdempotent<Rfi>(`/rfi-queue/${id}/assign`, { userId, rowVersion }),
  permitDesignQueue: (page?: number) =>
    api.get<PermitDesignQueueItem[]>("/permit-design-queue", { params: { page } }),
  assignPermitDesign: (taskId: number, userId: number, rowVersion: string) =>
    postIdempotent<void>(`/permit-design-queue/${taskId}/assign`, { userId, rowVersion }),
  /** PH-08: the register as form TC-CB-M16, also filed in the project documents (Drive 05_ThiCong). */
  exportRegister: (projectId: number) =>
    api.post<Blob>(`${base(projectId)}/export`, null, { responseType: "blob" }),
  create: (projectId: number, draft: RfiDraft) => postIdempotent<Rfi>(base(projectId), draft),
  answer: (projectId: number, id: number, text: string, rowVersion: string) =>
    postIdempotent<Rfi>(`${base(projectId)}/${id}/answer`, { text, rowVersion }),
  followUp: (projectId: number, id: number, text: string, rowVersion: string) =>
    postIdempotent<Rfi>(`${base(projectId)}/${id}/follow-up`, { text, rowVersion }),
  close: (projectId: number, id: number, rowVersion: string) =>
    postIdempotent<Rfi>(`${base(projectId)}/${id}/close`, { rowVersion }),
};
