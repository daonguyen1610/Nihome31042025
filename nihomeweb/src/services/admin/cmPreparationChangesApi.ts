import api from "@/lib/api";
import { postIdempotent } from "./helpers";
import type { CmMailPreview, CmVariationOrder } from "./cmScheduleApi";
import type { UpdateConstructionPreparationRequest } from "./types/operationalProjects";

export interface PreparationChangeOptions {
  approver: string | null;
  variationOrders: CmVariationOrder[];
}

export type FieldValue = string | boolean | null;

export interface PreparationChange {
  id: number;
  baseVersion: number;
  status: "PendingApproval" | "Approved" | "Rejected" | "Withdrawn";
  submittedBy: string;
  submittedAt: string;
  approver: string;
  reason: string;
  decidedBy: string | null;
  decidedAt: string | null;
  decisionNote: string | null;
  variationOrderId: number | null;
  variationOrder: CmVariationOrder | null;
  original: Record<string, FieldValue> | null;
  diff: { field: string; before: FieldValue; after: FieldValue }[];
  canDecide: boolean;
  rowVersion: string;
}

interface Proposal {
  preparation: UpdateConstructionPreparationRequest;
  reason: string;
  variationOrderId: number | null;
}

const root = (id: number) => `/operational-projects/${id}/construction/preparation-changes`;

export const preparationChangesApi = {
  list: (id: number) => api.get<PreparationChange[]>(root(id)),
  options: (id: number) => api.get<PreparationChangeOptions>(`${root(id)}/options`),
  preview: (id: number, body: Proposal) =>
    api.post<CmMailPreview>(`${root(id)}/email-preview`, body),
  submit: (id: number, body: Proposal, previewToken: string) =>
    postIdempotent(root(id), { ...body, previewToken }),
  decide: (id: number, row: PreparationChange, approve: boolean, note: string) =>
    postIdempotent(`${root(id)}/${row.id}/decision`, { rowVersion: row.rowVersion, approve, note }),
  withdraw: (id: number, row: PreparationChange) =>
    postIdempotent(`${root(id)}/${row.id}/withdraw`, { rowVersion: row.rowVersion }),
};
