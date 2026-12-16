export type IfcReleaseStatus =
  "Draft" | "PendingCheck" | "PendingApproval" | "Released" | "Cancelled";

export interface IfcReleaseItemResponse {
  id: number;
  shopDrawingId: number;
  drawingCode?: string | null;
  title?: string | null;
  disciplineCode?: string | null;
  disciplineLabel?: string | null;
  status?: string | null;
}

export interface IfcReleaseRecipientResponse {
  recipientUserId?: number | null;
  acknowledgedByUserId?: number | null;
  acknowledgedByName?: string | null;
  id: number;
  name: string;
  recipientTypeCode: string;
  recipientTypeLabel?: string | null;
  acknowledgedAt?: string | null;
  isAcknowledged: boolean;
  acknowledgementNote?: string | null;
}

export interface IfcReleaseApprovalStep {
  order: number;
  name: string;
  state: "Approved" | "Current" | "Waiting";
  approverUserId?: number | null;
  approverName?: string | null;
  decidedAt?: string | null;
}

export interface IfcReleaseWaitingBlock {
  reason: "Missing" | "IsAuthor" | "AlreadyDecided" | "Inactive" | "NoPermission";
  stepName: string;
  personName?: string | null;
}

export interface IfcReleaseApproval {
  submittedByUserId?: number | null;
  submittedByName?: string | null;
  submittedAt?: string | null;
  currentStepOrder?: number | null;
  currentStepName?: string | null;
  currentApproverUserId?: number | null;
  currentApproverName?: string | null;
  dueAt?: string | null;
  isOverdue: boolean;
  steps: IfcReleaseApprovalStep[];
  canSubmit: boolean;
  canDecide: boolean;
  canWithdraw: boolean;
  waitingBlock?: IfcReleaseWaitingBlock | null;
}

export interface IfcReleaseDecision {
  action: "Submit" | "Approve" | "Return" | "Withdraw";
  stepOrder?: number | null;
  stepName?: string | null;
  actorUserId: number;
  actorName?: string | null;
  onBehalfOfUserId?: number | null;
  onBehalfOfName?: string | null;
  reason?: string | null;
  at: string;
}

export interface IfcReleaseChainStep {
  order: number;
  name: string;
  permission: string;
  slaHours: number;
  approverUserId?: number | null;
  approverName?: string | null;
  candidates: {
    userId: number;
    name: string;
    roleLabelKey?: string | null;
    roleName?: string | null;
    departmentId?: number | null;
    departmentLabelKey?: string | null;
  }[];
}

export interface IfcReleaseApprovalChain {
  steps: IfcReleaseChainStep[];
  blockers: {
    code: string;
    message: string;
    stepName?: string | null;
    personName?: string | null;
    /** For APPROVAL_NO_HOLDER: the translation key of the permission to grant. */
    reason?: string | null;
  }[];
}

export interface SubmitIfcReleaseRequest {
  rowVersion: string;
  approverUserIds: number[];
}

export interface IfcReleaseDecisionRequest {
  rowVersion: string;
  reason?: string | null;
}

export interface WithdrawIfcReleaseRequest {
  rowVersion: string;
}

export interface IfcReleaseResponse {
  id: number;
  designProjectId: number;
  designProjectCode?: string | null;
  releaseNumber: string;
  title: string;
  releaseDate?: string | null;
  issuedByUserId?: number | null;
  issuedByName?: string | null;
  status: IfcReleaseStatus;
  /** Why the record was cancelled before it reached the customer; null otherwise. */
  cancelReason?: string | null;
  note?: string | null;
  items: IfcReleaseItemResponse[];
  recipients: IfcReleaseRecipientResponse[];
  rowVersion: string;
  approval: IfcReleaseApproval;
  decisions: IfcReleaseDecision[];
  createdAt: string;
  updatedAt: string;
}

export interface IfcReleaseListResponse {
  total: number;
  page: number;
  pageSize: number;
  items: IfcReleaseResponse[];
  statusCounts: Partial<Record<IfcReleaseStatus, number>>;
}

export interface IfcReleaseListParams {
  designProjectId?: number;
  status?: string;
  dateFrom?: string;
  dateTo?: string;
  search?: string;
  page?: number;
  pageSize?: number;
}

export interface CreateIfcReleaseRequest {
  designProjectId: number;
  title: string;
  note?: string | null;
}

export interface UpdateIfcReleaseRequest {
  title: string;
  note?: string | null;
}

export interface AddIfcReleaseItemsRequest {
  shopDrawingIds: number[];
}

export interface AddIfcReleaseRecipientRequest {
  recipientUserId?: number | null;
  name: string;
  recipientTypeCode: string;
}

export interface AcknowledgeIfcReleaseRecipientRequest {
  acknowledgementNote?: string | null;
}

export interface ProcurementIfcPacket {
  recipientId: number;
  releaseId: number;
  releaseNumber: string;
  title: string;
  releaseDate: string | null;
  dossierCode: string;
  acknowledgedAt: string | null;
  acknowledgedByUserId: number | null;
  acknowledgementNote: string | null;
  rowVersion: string;
  drawings: { itemId: number; code: string; title: string; hasFile: boolean }[];
}
