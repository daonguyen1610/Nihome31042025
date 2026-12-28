export interface PaymentAttachmentRequest {
  fileName: string;
  filePath: string;
}

export interface PaymentAttachmentResponse extends PaymentAttachmentRequest {
  id: number;
}

export interface PaymentRequestEventResponse {
  id: number;
  fromStatus?: string | null;
  toStatus: string;
  reason?: string | null;
  changedByUserId: number;
  changedByName?: string | null;
  changedAt: string;
}

export interface PaymentReferencesResponse {
  contracts: Array<{
    id: number;
    contractNumber: string;
    vendorId: number;
    vendorName: string;
    requiresQs: boolean;
    paymentMilestones: Array<{ id: number; order: number; name: string }>;
  }>;
  vendors: Array<{ id: number; vendorCode: string; companyName: string }>;
  accountants: Array<{
    id: number;
    fullName: string | null;
    roleCode: string;
    roleName: string;
    roleLabelKey?: string | null;
    departmentId?: number | null;
    departmentLabelKey?: string | null;
  }>;
  qsBatches: Array<{ id: number; contractId: number; code: string; certifiedAmount: number }>;
}

export interface PaymentRequestResponse {
  batchId?: number | null;
  batchCode?: string | null;
  batchPayDate?: string | null;
  id: number;
  code: string;
  contractId: number;
  contractNumber: string;
  vendorId: number;
  vendorName: string;
  contractPaymentMilestoneId?: number | null;
  constructionQsBatchId?: number | null;
  constructionQsCode?: string | null;
  requiresQs: boolean;
  noQsReason: string | null;
  pendingQsCodes: string[];
  supplierInvoiceNumber: string;
  invoiceDate: string;
  invoiceAmount: number;
  currency: string;
  status: string;
  revisionNumber: number;
  revisions: PaymentRequestRevisionResponse[];
  receivedAt: string;
  validatedAt?: string | null;
  assignedAccountantUserId: number;
  assignedAccountantName?: string | null;
  submittedAt?: string | null;
  submittedByUserId?: number | null;
  approvedAt?: string | null;
  approvedByUserId?: number | null;
  paidAt?: string | null;
  reversedOn?: string | null;
  reversalReason?: string | null;
  paidByUserId?: number | null;
  rejectedAt?: string | null;
  cancelledAt?: string | null;
  decisionReason?: string | null;
  rowVersion: string;
  attachments: PaymentAttachmentResponse[];
  events: PaymentRequestEventResponse[];
}

export interface PaymentRequestRevisionResponse {
  revisionNumber: number;
  status: string;
  constructionQsBatchId?: number | null;
  supplierInvoiceNumber: string;
  invoiceAmount: number;
  currency: string;
  capturedAt: string;
  revisionReason: string;
  attachments: PaymentAttachmentResponse[];
}

export interface PaymentRequestUpsertRequest {
  contractId: number;
  vendorId: number;
  contractPaymentMilestoneId?: number | null;
  constructionQsBatchId?: number | null;
  supplierInvoiceNumber: string;
  invoiceDate: string;
  invoiceAmount: number;
  currency: string;
  receivedAt: string;
  assignedAccountantUserId: number;
  attachments: PaymentAttachmentRequest[];
  rowVersion?: string;
}

export interface AccountingPeriodResponse {
  id: number;
  year: number;
  month: number;
  periodStartUtc: string;
  periodEndUtc: string;
  status: string;
  closingAt?: string | null;
  closedAt?: string | null;
  closeReason?: string | null;
  rowVersion: string;
}

export interface AccountingCorrectionResponse {
  id: number;
  code: string;
  operationalProjectId: number;
  projectName: string;
  accountingPeriodId: number;
  periodLabel: string;
  sourceEntityType: string;
  sourceEntityId: number;
  reasonCode: string;
  originalValue: number;
  correctedValue: number;
  currency: string;
  note?: string | null;
  responsibleAccountantUserId: number;
  responsibleAccountantName?: string | null;
  status: string;
  recordedByUserId: number;
  submittedByUserId?: number | null;
  submittedAt?: string | null;
  approvedAt?: string | null;
  rejectedAt?: string | null;
  decisionReason?: string | null;
  reversalOfCorrectionId?: number | null;
  reversedAt?: string | null;
  rowVersion: string;
}

export interface AccountingCorrectionUpsertRequest {
  operationalProjectId: number;
  accountingPeriodId: number;
  sourceEntityType: string;
  sourceEntityId: number;
  reasonCode: string;
  originalValue: number;
  correctedValue: number;
  currency: string;
  note?: string | null;
  responsibleAccountantUserId: number;
  rowVersion?: string;
}

export type AcceptanceStatus = "Draft" | "Submitted" | "Approved" | "Rejected" | "Cancelled";

export interface AcceptanceRecordResponse {
  archivedAt?: string | null;
  archivedByName?: string | null;
  archiveReason?: string | null;
  restoreUntil?: string | null;
  id: number;
  operationalProjectId: number;
  operationalProjectCode?: string | null;
  operationalProjectName?: string | null;
  /** Source design dossier; null when the record was made for the Project directly (Q-16). */
  designProjectId: number | null;
  designProjectName: string;
  acceptanceCode: string;
  title: string;
  description?: string | null;
  constructionTaskId?: number | null;
  constructionTaskName?: string | null;
  acceptanceDate: string;
  location?: string | null;
  participants?: string | null;
  findings?: string | null;
  resolutionNote?: string | null;
  documents?: string | null;
  status: AcceptanceStatus;
  isOverdue: boolean;
  revisionCount: number;
  submittedAt?: string | null;
  submittedByUserId?: number | null;
  submittedByName?: string | null;
  approvedAt?: string | null;
  approvedByUserId?: number | null;
  approvedByName?: string | null;
  rejectedAt?: string | null;
  rejectedByUserId?: number | null;
  rejectedByName?: string | null;
  createdAt: string;
  createdByUserId?: number | null;
  updatedAt: string;
  updatedByUserId?: number | null;
}

export interface AcceptanceRecordListResponse {
  items: AcceptanceRecordResponse[];
  total: number;
  page: number;
  pageSize: number;
  statusCounts: Partial<Record<AcceptanceStatus, number>>;
  overdueCount: number;
}

export interface AcceptanceRecordListParams {
  archived?: boolean;
  operationalProjectId?: number;
  designProjectId?: number;
  status?: string;
  constructionTaskId?: number;
  responsibleUserId?: number;
  acceptanceFrom?: string;
  acceptanceTo?: string;
  search?: string;
  overdueOnly?: boolean;
  openOnly?: boolean;
  sortBy?: "date" | "code" | "title" | "project" | "status" | "updatedAt";
  sortDirection?: "asc" | "desc";
  page?: number;
  pageSize?: number;
}

export interface CreateAcceptanceRecordRequest {
  /** The Project; when null, the source dossier's Project. */
  operationalProjectId?: number | null;
  /** Optional source design dossier of the same Project. */
  designProjectId?: number | null;
  title: string;
  description?: string | null;
  constructionTaskId?: number | null;
  acceptanceDate: string;
  location?: string | null;
  participants?: string | null;
  findings?: string | null;
  documents?: string | null;
}

export interface UpdateAcceptanceRecordRequest {
  title: string;
  description?: string | null;
  constructionTaskId?: number | null;
  acceptanceDate: string;
  location?: string | null;
  participants?: string | null;
  findings?: string | null;
  documents?: string | null;
}

export interface TransitionAcceptanceStatusRequest {
  status: AcceptanceStatus;
  resolutionNote?: string | null;
}

export type PaymentBatchStatus = "AwaitingApproval" | "AwaitingPayment" | "Completed";

export interface PaymentBatchItemResponse {
  id: number;
  paymentRequestId: number;
  code: string;
  vendorName: string;
  projectCode: string;
  projectName: string;
  contractNumber: string;
  supplierInvoiceNumber: string;
  amount: number;
  currency: string;
  decision: "Pending" | "Approved" | "Returned" | "Withdrawn";
  decisionReason?: string | null;
  decidedByName?: string | null;
  paymentStatus: string;
  paymentRowVersion: string;
  canDecide: boolean;
  canPay: boolean;
  qs: {
    code: string | null;
    noQsReason: string | null;
    pendingCodes: string[];
    otherBasisTotals: Array<{ currency: string; amount: number }>;
  } | null;
}

export interface PaymentBatchTotalResponse {
  currency: string;
  amount: number;
  approvedAmount: number;
}

export interface PaymentBatchProjectTotalResponse extends PaymentBatchTotalResponse {
  projectCode: string;
  projectName: string;
}

export interface PaymentBatchBoardResponse {
  openRun: {
    cutoffDate: string;
    cutoffAt: string;
    payDate: string;
    cutoffPassed: boolean;
    canSubmit: boolean;
    laterCount: number;
    items: PaymentBatchItemResponse[];
    totals: PaymentBatchTotalResponse[];
    projectTotals: PaymentBatchProjectTotalResponse[];
    blockedByQs: string[];
  };
  batches: Array<{
    id: number;
    code: string;
    cutoffDate: string;
    payDate: string;
    status: PaymentBatchStatus;
    approverName: string;
    itemCount: number;
    totals: PaymentBatchTotalResponse[];
  }>;
}

export interface PaymentBatchResponse {
  id: number;
  code: string;
  cutoffDate: string;
  payDate: string;
  status: PaymentBatchStatus;
  submittedByName: string;
  submittedAt: string;
  approverUserId: number;
  approverName: string;
  canReassign: boolean;
  rowVersion: string;
  items: PaymentBatchItemResponse[];
  totals: PaymentBatchTotalResponse[];
  projectTotals: PaymentBatchProjectTotalResponse[];
}

export interface PaymentBatchApproverResponse {
  id: number;
  name: string;
  roleLabelKey?: string | null;
  roleName?: string | null;
  departmentId?: number | null;
  departmentLabelKey?: string | null;
  email?: string | null;
}

export interface ContractReceiptResponse {
  id: number;
  contractPaymentMilestoneId: number;
  amount: number;
  currency: string;
  exchangeRateToVnd: number;
  receivedOn: string;
  reference: string;
  note?: string | null;
  isUnverified: boolean;
  reversedOn?: string | null;
  reversalReason?: string | null;
  rowVersion: string;
}

export interface RecordReceiptRequest {
  contractPaymentMilestoneId: number;
  amount: number;
  receivedOn: string;
  reference: string;
  exchangeRateToVnd?: number | null;
  note?: string | null;
}

export interface CashFlowTotals {
  opening: number | null;
  in: number;
  unverifiedIn: number;
  out: number;
  closing: number | null;
  hasTransactions: boolean;
}

export interface CashFlowProject {
  projectId: number;
  projectCode: string;
  projectName: string;
  balanceDate?: string | null;
  totals: CashFlowTotals;
}

export interface CashOpeningResponse {
  balanceDate: string;
  amountVnd: number;
  note: string;
  rowVersion: string;
}

export type CashFlowKind = "Receipt" | "ReceiptReversal" | "Payment" | "PaymentReversal";

export interface CashFlowTransaction {
  date: string;
  kind: CashFlowKind;
  amount: number;
  currency: string;
  exchangeRateToVnd: number;
  amountVnd: number;
  counterparty: string;
  contractId: number;
  contractNumber: string;
  sourceId: number;
  sourceCode: string;
  unverified: boolean;
  countedInBalance: boolean;
}

export interface CashFlowReport {
  project: CashFlowProject;
  year: number;
  openingBalance?: CashOpeningResponse | null;
  months: Array<{ month: number; totals: CashFlowTotals }>;
  transactions: CashFlowTransaction[];
}
