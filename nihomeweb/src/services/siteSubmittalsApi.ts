import type { ConstructionProjectPageParams } from "@/services/constructionProjectPage";
import api, { withIdempotencyKey } from "@/lib/api";
import { randomId } from "@/lib/randomId";
import { postIdempotent } from "@/services/admin/helpers";

export type SiteSubmittalSource = "Nicon" | "Owner" | "Consultant" | "Subcontractor";
export type SiteSubmittalStatus =
  | "Planned"
  | "Submitted"
  | "ChangesRequested"
  | "Approved"
  | "Distributed"
  | "Recalled"
  | "Cancelled";

export interface SiteSubmittalRecipient {
  userId: number;
  name: string;
  distributedAt: string;
}

export interface SiteSubmittalRound {
  id: number;
  round: number;
  kind: "Submitted" | "Issued";
  submittedDate: string;
  recipient: string;
  fileName: string;
  fileSize: number;
  reviewComment: string | null;
  reviewedAt: string | null;
  approvedFileName: string | null;
  approvedFileSize: number | null;
  recalledAt: string | null;
  recalledByName: string | null;
  recallReason: string | null;
  recordedByName: string;
  createdAt: string;
  recipients: SiteSubmittalRecipient[];
}

export interface SiteSubmittal {
  id: number;
  operationalProjectId: number;
  number: number;
  workItem: string;
  source: SiteSubmittalSource;
  contractStartDate: string | null;
  plannedSubmitDate: string | null;
  actualSubmitDate: string | null;
  approvalRequiredDate: string | null;
  actualApprovalDate: string | null;
  note: string | null;
  status: SiteSubmittalStatus;
  lateDays: number;
  responsibleUserId: number;
  responsibleName: string;
  cancelReason: string | null;
  cancelledAt: string | null;
  createdAt: string;
  updatedAt: string;
  rowVersion: string;
  submissions: SiteSubmittalRound[];
}

export interface SiteSubmittalMember {
  userId: number;
  name: string;
  position: string | null;
  canReceive: boolean;
}

export interface SiteSubmittalPlan {
  workItem: string;
  source: SiteSubmittalSource;
  contractStartDate: string | null;
  plannedSubmitDate: string | null;
  responsibleUserId: number;
  note: string | null;
}

/** A file step is sent as multipart: the row version rides in the form beside the file. */
const form = (
  fields: Record<string, string | number | null | undefined>,
  files: Record<string, File>,
) => {
  const data = new FormData();
  for (const [key, value] of Object.entries(fields))
    if (value !== null && value !== undefined && value !== "") data.append(key, String(value));
  for (const [key, file] of Object.entries(files)) data.append(key, file);
  return data;
};
const postForm = (url: string, data: FormData) =>
  api.post<SiteSubmittal>(url, data, withIdempotencyKey(randomId()));

const base = (projectId: number) =>
  `/operational-projects/${projectId}/construction/site-submittals`;
const at = (projectId: number, id: number) => `${base(projectId)}/${id}`;

export const siteSubmittalsApi = {
  list: (projectId: number, params?: ConstructionProjectPageParams) =>
    api.get<SiteSubmittal[]>(base(projectId), { params }),
  members: (projectId: number) => api.get<SiteSubmittalMember[]>(`${base(projectId)}/members`),
  create: (projectId: number, plan: SiteSubmittalPlan) =>
    postIdempotent<SiteSubmittal>(base(projectId), plan),
  createIssued: (
    projectId: number,
    fields: {
      workItem: string;
      source: SiteSubmittalSource;
      receivedDate: string;
      issuer: string;
      responsibleUserId: number;
      note: string | null;
    },
    file: File,
  ) => postForm(`${base(projectId)}/issued`, form(fields, { file })),
  update: (projectId: number, id: number, plan: SiteSubmittalPlan, rowVersion: string) =>
    api.patch<SiteSubmittal>(
      at(projectId, id),
      { ...plan, rowVersion },
      withIdempotencyKey(randomId()),
    ),
  submit: (
    projectId: number,
    id: number,
    fields: { submittedDate: string; recipient: string; approvalRequiredDate: string },
    file: File,
    rowVersion: string,
  ) => postForm(`${at(projectId, id)}/submit`, form({ ...fields, rowVersion }, { file })),
  requestChanges: (
    projectId: number,
    id: number,
    body: { reviewComment: string; reviewedAt: string },
    rowVersion: string,
  ) =>
    postIdempotent<SiteSubmittal>(`${at(projectId, id)}/request-changes`, { ...body, rowVersion }),
  approve: (
    projectId: number,
    id: number,
    reviewedAt: string,
    approvedFile: File,
    rowVersion: string,
  ) => postForm(`${at(projectId, id)}/approve`, form({ reviewedAt, rowVersion }, { approvedFile })),
  distribute: (projectId: number, id: number, recipientUserIds: number[], rowVersion: string) =>
    postIdempotent<SiteSubmittal>(`${at(projectId, id)}/distribute`, {
      recipientUserIds,
      rowVersion,
    }),
  recall: (projectId: number, id: number, reason: string, rowVersion: string) =>
    postIdempotent<SiteSubmittal>(`${at(projectId, id)}/recall`, { reason, rowVersion }),
  cancel: (projectId: number, id: number, reason: string, rowVersion: string) =>
    postIdempotent<SiteSubmittal>(`${at(projectId, id)}/cancel`, { reason, rowVersion }),
  file: (projectId: number, id: number, roundId: number, approved: boolean) =>
    api.get<Blob>(
      `${at(projectId, id)}/submissions/${roundId}/${approved ? "approved-content" : "content"}`,
      { responseType: "blob" },
    ),
  /** PH-07: the register as form TC-M04, also filed in the project documents. */
  exportRegister: (projectId: number) =>
    api.post<Blob>(`${base(projectId)}/export`, null, { responseType: "blob" }),
};
