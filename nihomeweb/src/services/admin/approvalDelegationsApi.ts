import api from "@/lib/api";

export type ApprovalDelegationStatus = "Upcoming" | "Active" | "Ended" | "Revoked";

export interface ApprovalDelegationUse {
  source: string;
  recordId: number;
  action: string;
  decidedAt: string;
}

/** An approver who is away hands their approvals to a colleague of the same role for a date range. */
export interface ApprovalDelegation {
  id: number;
  delegatorUserId: number;
  delegatorName: string;
  delegateUserId: number;
  delegateName: string;
  startDate: string;
  endDate: string;
  /** Empty means every kind of approval. */
  sources: string[];
  reason: string;
  createdByName: string;
  createdAt: string;
  revokedAt?: string | null;
  revokedByName?: string | null;
  status: ApprovalDelegationStatus;
  canRevoke: boolean;
  uses: ApprovalDelegationUse[];
}

export interface ApprovalDelegationList {
  today: string;
  canManageAll: boolean;
  /** The approval kinds a delegation can cover. */
  sources: string[];
  items: ApprovalDelegation[];
}

export interface DelegationPerson {
  id: number;
  name: string;
}

export interface CreateApprovalDelegation {
  delegatorUserId?: number | null;
  delegateUserId: number;
  startDate: string;
  endDate: string;
  sources: string[];
  reason: string;
}

export const approvalDelegationsApi = {
  list: () => api.get<ApprovalDelegationList>("/approval-delegations"),
  candidates: (delegatorUserId?: number | null) =>
    api.get<DelegationPerson[]>("/approval-delegations/candidates", {
      params: delegatorUserId ? { delegatorUserId } : {},
    }),
  delegators: () => api.get<DelegationPerson[]>("/approval-delegations/delegators"),
  create: (body: CreateApprovalDelegation) =>
    api.post<ApprovalDelegation>("/approval-delegations", body),
  revoke: (id: number) => api.post<ApprovalDelegation>(`/approval-delegations/${id}/revoke`, {}),
};
