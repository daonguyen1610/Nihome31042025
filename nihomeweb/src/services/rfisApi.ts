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
}

export interface RfiResponder {
  userId: number;
  name: string;
  position: string | null;
}

export interface RfiDraft {
  issuingUnit: string;
  issuerReference: string;
  workItem: string;
  subject: string;
  question: string;
  requiredBy: string;
  assignedToUserId: number;
}

const base = (projectId: number) => `/operational-projects/${projectId}/construction/rfis`;

export const rfisApi = {
  list: (projectId: number) => api.get<Rfi[]>(base(projectId)),
  responders: (projectId: number) => api.get<RfiResponder[]>(`${base(projectId)}/responders`),
  create: (projectId: number, draft: RfiDraft) => postIdempotent<Rfi>(base(projectId), draft),
  answer: (projectId: number, id: number, text: string, rowVersion: string) =>
    postIdempotent<Rfi>(`${base(projectId)}/${id}/answer`, { text, rowVersion }),
  followUp: (projectId: number, id: number, text: string, rowVersion: string) =>
    postIdempotent<Rfi>(`${base(projectId)}/${id}/follow-up`, { text, rowVersion }),
  close: (projectId: number, id: number, rowVersion: string) =>
    postIdempotent<Rfi>(`${base(projectId)}/${id}/close`, { rowVersion }),
};
