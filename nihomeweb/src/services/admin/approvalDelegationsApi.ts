import api from "@/lib/api";

export type ApprovalDelegationStatus = "Upcoming" | "Active" | "Ended" | "Revoked";

/** The decide action an on-behalf decision names. */
export type ApprovalDelegationAction = "approve" | "reject" | "return" | "confirm";

export interface ApprovalDelegationUse {
  source: string;
  recordId: number;
  /** The record's code and title when it was decided; older rows have none. */
  recordCode?: string | null;
  recordTitle?: string | null;
  linkUrl?: string | null;
  action: ApprovalDelegationAction;
  decidedAt: string;
}

/** A record the signed-in user decides today for an away approver. */
export interface ApprovalDelegationOnBehalf {
  source: string;
  /** The id the decide endpoint names (the work package for a finance review). */
  recordId: number;
  delegatorUserId: number;
  delegatorName: string;
}

/** One "<delegate> duyệt thay <delegator>" decision of a record. */
export interface ApprovalDelegationRecordUse {
  action: ApprovalDelegationAction;
  decidedAt: string;
  delegateName: string;
  delegatorName: string;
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
  /** Older delegations exist beyond the newest ones listed. */
  hasMore: boolean;
}

export interface DelegationPerson {
  id: number;
  name: string;
  roleLabelKey?: string | null;
  roleName?: string | null;
  departmentId?: number | null;
  departmentLabelKey?: string | null;
  canHandleComplaints: boolean;
}

export interface DelegationCandidate extends DelegationPerson {
  canApprove: boolean;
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
    api.get<DelegationCandidate[]>("/approval-delegations/candidates", {
      params: delegatorUserId ? { delegatorUserId } : {},
    }),
  delegators: () => api.get<DelegationPerson[]>("/approval-delegations/delegators"),
  create: (body: CreateApprovalDelegation) =>
    api.post<ApprovalDelegation>("/approval-delegations", body),
  revoke: (id: number) => api.post<ApprovalDelegation>(`/approval-delegations/${id}/revoke`, {}),
  onBehalf: () => api.get<ApprovalDelegationOnBehalf[]>("/approval-delegations/on-behalf"),
  uses: (source: string, recordId: number) =>
    api.get<ApprovalDelegationRecordUse[]>("/approval-delegations/uses", {
      params: { source, recordId },
    }),
};
