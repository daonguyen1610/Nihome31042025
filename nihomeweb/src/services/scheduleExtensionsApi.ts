import type { ConstructionProjectPageParams } from "@/services/constructionProjectPage";
import api, { withIfMatch } from "@/lib/api";
import { postIdempotent } from "@/services/admin/helpers";

export type ScheduleExtensionStatus = "Draft" | "Submitted" | "Approved" | "Returned";

export const SCHEDULE_EXTENSION_CAUSES = [
  "ClientChange",
  "Weather",
  "Design",
  "Material",
  "Subcontractor",
  "Other",
] as const;
export type ScheduleExtensionCause = (typeof SCHEDULE_EXTENSION_CAUSES)[number];

export interface ScheduleExtension {
  id: number;
  projectId: number;
  code: string;
  taskId: number;
  taskCode: string;
  taskName: string;
  taskPlannedEnd: string;
  extraDays: number;
  newEnd: string;
  cause: ScheduleExtensionCause;
  explanation: string;
  evidenceDocumentIds: number[];
  evidenceFiles: { id: number; fileName: string }[];
  status: ScheduleExtensionStatus;
  requestedByUserId: number;
  requestedByName: string;
  approverUserId: number | null;
  approverName: string | null;
  submittedAt: string | null;
  decidedAt: string | null;
  decisionNote: string | null;
  contractEndDate: string | null;
  exceedsContractEnd: boolean;
  updatedAt: string;
  rowVersion: string;
}

export interface ScheduleExtensionReferences {
  tasks: { id: number; code: string; name: string; plannedEnd: string }[];
  approverUserId: number | null;
  approverName: string | null;
  approverCanApprove: boolean;
  contractEndDate: string | null;
}

export interface ScheduleExtensionDraft {
  constructionTaskId: number;
  extraDays: number;
  cause: ScheduleExtensionCause;
  explanation: string;
  evidenceDocumentIds: number[];
  rowVersion?: string;
}

const base = (projectId: number) =>
  `/operational-projects/${projectId}/construction/schedule-extensions`;

export const scheduleExtensionsApi = {
  list: (projectId: number, params?: ConstructionProjectPageParams) =>
    api.get<ScheduleExtension[]>(base(projectId), { params }),
  references: (projectId: number) =>
    api.get<ScheduleExtensionReferences>(`${base(projectId)}/references`),
  evidence: (projectId: number, id: number, documentId: number) =>
    api.get<Blob>(`${base(projectId)}/${id}/evidence/${documentId}`, { responseType: "blob" }),
  create: (projectId: number, draft: ScheduleExtensionDraft) =>
    postIdempotent<ScheduleExtension>(base(projectId), draft),
  update: (projectId: number, id: number, draft: ScheduleExtensionDraft) =>
    api.put<ScheduleExtension>(`${base(projectId)}/${id}`, draft, withIfMatch(draft.rowVersion)),
  submit: (projectId: number, id: number, rowVersion: string) =>
    postIdempotent<ScheduleExtension>(`${base(projectId)}/${id}/submit`, { rowVersion }),
  decide: (projectId: number, id: number, approved: boolean, note: string, rowVersion: string) =>
    postIdempotent<ScheduleExtension>(`${base(projectId)}/${id}/decision`, {
      approved,
      note,
      rowVersion,
    }),
};
