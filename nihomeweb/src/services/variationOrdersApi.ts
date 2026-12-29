import type { ConstructionProjectPageParams } from "@/services/constructionProjectPage";
import api, { withIfMatch } from "@/lib/api";
import { postIdempotent } from "@/services/admin/helpers";

export type VariationOrderStatus = "Draft" | "Submitted" | "Checked" | "Approved" | "Returned";

export interface VariationOrderLine {
  id: number;
  projectBoqLineId: number | null;
  itemCode: string;
  description: string;
  unit: string;
  currentQuantity: number | null;
  quantityDelta: number;
  unitPrice: number;
  amount: number;
  /** How much approval moves this line's amount in the BOQ. */
  boqAmount: number;
}

export interface VariationOrder {
  id: number;
  operationalProjectId: number;
  code: string;
  contractId: number;
  contractNumber: string;
  title: string;
  reason: string;
  status: VariationOrderStatus;
  totalAmount: number;
  /** Sum over the lines of the larger of |amount| and |boqAmount|: what limit B is compared with. */
  grossAbsoluteAmount: number;
  sourceBoqRevisionId: number;
  sourceBoqRevisionNumber: number;
  preparedByUserId: number;
  preparedByName: string;
  submittedAt: string | null;
  checkedByUserId: number | null;
  checkedByName: string | null;
  checkedAt: string | null;
  requiresBoardApproval: boolean;
  approvalLimit: number | null;
  approvedByUserId: number | null;
  approvedByName: string | null;
  approvedAt: string | null;
  returnedAt: string | null;
  returnReason: string | null;
  contractAppendixId: number | null;
  resultBoqRevisionId: number | null;
  resultBoqRevisionNumber: number | null;
  updatedAt: string;
  rowVersion: string;
  lines: VariationOrderLine[];
  /** QT-05 step 10: the client pays, so approval sends a contract appendix for approval. */
  changesContractPrice: boolean;
  contractAppendixStatus: "Draft" | "Submitted" | "Approved" | "Rejected" | null;
  /** The day the client (chủ đầu tư) confirmed this price-changing VO; null until recorded. */
  clientConfirmedOn: string | null;
  clientConfirmationFileName: string | null;
  clientConfirmedByName: string | null;
}

export interface VariationOrderReferences {
  contracts: { id: number; contractNumber: string; customerName: string }[];
  boqRevisionId: number | null;
  boqRevisionNumber: number | null;
  boqLines: {
    id: number;
    itemCode: string;
    description: string;
    unit: string;
    approvedQuantity: number;
    budgetUnitPrice: number;
    committedQuantity: number;
  }[];
  approvalLimit: number | null;
  /** The project's PM: the only approver of a VO within limit B, besides BGĐ. */
  projectManagerUserId: number | null;
}

export interface VariationOrderLineDraft {
  projectBoqLineId: number | null;
  itemCode?: string;
  description?: string;
  unit?: string;
  quantityDelta: number;
  unitPrice: number | null;
}

export interface VariationOrderDraft {
  contractId: number;
  title: string;
  reason: string;
  changesContractPrice: boolean;
  lines: VariationOrderLineDraft[];
  rowVersion?: string;
}

const base = (projectId: number) =>
  `/operational-projects/${projectId}/construction/variation-orders`;

export const variationOrdersApi = {
  list: (projectId: number, params?: ConstructionProjectPageParams) =>
    api.get<VariationOrder[]>(base(projectId), { params }),
  references: (projectId: number) =>
    api.get<VariationOrderReferences>(`${base(projectId)}/references`),
  create: (projectId: number, draft: VariationOrderDraft) =>
    postIdempotent<VariationOrder>(base(projectId), draft),
  update: (projectId: number, id: number, draft: VariationOrderDraft) =>
    api.put<VariationOrder>(`${base(projectId)}/${id}`, draft, withIfMatch(draft.rowVersion)),
  submit: (projectId: number, id: number, rowVersion: string) =>
    postIdempotent<VariationOrder>(`${base(projectId)}/${id}/submit`, { rowVersion }),
  check: (projectId: number, id: number, approved: boolean, reason: string, rowVersion: string) =>
    postIdempotent<VariationOrder>(`${base(projectId)}/${id}/cm-check`, {
      approved,
      reason,
      rowVersion,
    }),
  decide: (projectId: number, id: number, approved: boolean, reason: string, rowVersion: string) =>
    postIdempotent<VariationOrder>(`${base(projectId)}/${id}/decision`, {
      approved,
      reason,
      rowVersion,
    }),
  confirmByClient: (
    projectId: number,
    id: number,
    file: File,
    confirmedOn: string,
    rowVersion: string,
  ) => {
    const form = new FormData();
    form.append("file", file);
    form.append("confirmedOn", confirmedOn);
    form.append("rowVersion", rowVersion);
    return postIdempotent<VariationOrder>(`${base(projectId)}/${id}/client-confirmation`, form);
  },
  withdrawClientConfirmation: (projectId: number, id: number, reason: string, rowVersion: string) =>
    api.delete<VariationOrder>(`${base(projectId)}/${id}/client-confirmation`, {
      data: { reason, rowVersion },
    }),
  clientConfirmationFile: (projectId: number, id: number) =>
    api.get<Blob>(`${base(projectId)}/${id}/client-confirmation/file`, { responseType: "blob" }),
  limit: () => api.get<{ limit: number | null }>("/site-settings/variation-order-limit"),
  setLimit: (limit: number | null) =>
    api.put<{ limit: number | null }>("/site-settings/variation-order-limit", { limit }),
};
