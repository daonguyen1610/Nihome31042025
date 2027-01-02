import api, { newIdempotencyKey, withIdempotencyKey, withIfMatch } from "@/lib/api";
import type { TaskPriority } from "@/lib/taskPriority";
import type { WorkTaskStatus } from "@/services/admin/types/operationalProjects";
import { postIdempotent } from "./helpers";
import type {
  PaymentReferencesResponse,
  PaymentRequestResponse,
  PaymentRequestUpsertRequest,
} from "./types/finance";

const sitePaymentPath = (projectId: number) =>
  `/operational-projects/${projectId}/finance/payment-requests`;

export const sitePaymentApi = {
  projects: () =>
    api.get<Array<{ id: number; code: string; name: string }>>("/finance/site-payment-projects"),
  list: (projectId: number) => api.get<PaymentRequestResponse[]>(sitePaymentPath(projectId)),
  references: (projectId: number) =>
    api.get<PaymentReferencesResponse>(`${sitePaymentPath(projectId)}/references`),
  create: (projectId: number, body: PaymentRequestUpsertRequest) =>
    postIdempotent<PaymentRequestResponse>(sitePaymentPath(projectId), body),
  update: (projectId: number, id: number, body: PaymentRequestUpsertRequest) =>
    api.put<PaymentRequestResponse>(
      `${sitePaymentPath(projectId)}/${id}`,
      body,
      withIdempotencyKey(newIdempotencyKey()),
    ),
  submit: (projectId: number, id: number, rowVersion: string) =>
    postIdempotent<PaymentRequestResponse>(`${sitePaymentPath(projectId)}/${id}/submit`, {
      rowVersion,
    }),
  upload: (projectId: number, id: number, file: File, retryKey: string, rowVersion: string) => {
    const body = new FormData();
    body.append("file", file);
    body.append("retryKey", retryKey);
    body.append("rowVersion", rowVersion);
    return api.post<PaymentRequestResponse>(
      `${sitePaymentPath(projectId)}/${id}/attachments`,
      body,
    );
  },
  remove: (projectId: number, id: number, attachmentId: number, rowVersion: string) =>
    api.delete<PaymentRequestResponse>(
      `${sitePaymentPath(projectId)}/${id}/attachments/${attachmentId}`,
      withIfMatch(rowVersion),
    ),
};

export const getPaymentAttachment = (id: number, attachmentId: number, revisionNumber?: number) =>
  api.get<Blob>(`/finance/payment-requests/${id}/attachments/${attachmentId}/content`, {
    params: { revisionNumber },
    responseType: "blob",
  });

export type FinanceContractRow = {
  contractId: number;
  contractNumber: string;
  counterparty: string;
  projectCode: string | null;
  projectName: string | null;
  status: string;
  signedValueVnd: number | null;
  performedQsVnd: number | null;
  performedReceiptVnd: number | null;
  remainingVnd: number | null;
  overdueVnd: number | null;
  dueSoonVnd: number | null;
  notScheduledVnd: number | null;
  liquidatedWithMoney: boolean;
  pendingReadyVnd: number | null;
  pendingApprovedVnd: number | null;
  paidByHandWithoutRequest: boolean | null;
};

export type FinanceDirection = "Upstream" | "Downstream";

export type FinanceContractOverview = {
  usdVndRate: number;
  directions: { direction: FinanceDirection; rows: FinanceContractRow[] }[];
};

export type FinanceCashOverview = {
  months: {
    month: number;
    receipts: number;
    payments: number;
    excluded: { receipts: number; payments: number; projects: number };
  }[];
  unassigned: {
    contractId: number;
    contractNumber: string;
    counterparty: string;
    receiptsVnd: number;
    paymentsVnd: number;
  }[];
};

export type VoucherLine = {
  date: string;
  kind: string;
  counterparty: string;
  contractId: number;
  contractNumber: string;
  projectId: number | null;
  projectCode: string | null;
  projectName: string | null;
  amount: number;
  currency: string;
  amountVnd: number;
  unverified: boolean;
  beforeOpening: boolean;
  sourceId: number;
  sourceCode: string;
};

export type VoucherContractOption = {
  contractId: number;
  contractNumber: string;
  counterparty: string;
  projectCode: string | null;
};

export type BudgetPosition = {
  state: "Ok" | "NoPermission" | "NotLinked" | "NoBudget";
  projectId: number | null;
  rows: {
    itemCode: string;
    description: string;
    unit: string;
    budget: number | null;
    projected: number;
    remaining: number | null;
    over: boolean;
  }[];
};

export const financeApi = {
  vouchers: (from: string, to: string) =>
    api.get<VoucherLine[]>("/finance/cash-flow/vouchers", { params: { from, to } }),
  voucherContracts: (direction: FinanceDirection) =>
    api.get<VoucherContractOption[]>("/finance/cash-flow/entry-contracts", {
      params: { direction },
    }),
  budgetPosition: (contractId: number) =>
    api.get<BudgetPosition>(`/finance/contracts/${contractId}/budget-position`),
  contractOverview: () => api.get<FinanceContractOverview>("/finance/overview/contracts"),
  cashOverview: (year: number) =>
    api.get<FinanceCashOverview>("/finance/overview/cash", { params: { year } }),
};

export type TaxTask = {
  id: number;
  workPackageId: number;
  wbsCode: string;
  title: string;
  description: string | null;
  assigneeUserId: number;
  assigneeName: string | null;
  approverUserId: number | null;
  approverName: string | null;
  dueDate: string;
  priority: TaskPriority;
  status: WorkTaskStatus;
  progressPercent: number;
  isOverdue: boolean;
  isDueSoon: boolean;
  daysToDue: number | null;
  ccUserIds: number[];
  rowVersion: string;
};

export type TaxTaskPerson = { id: number; name: string };

export type TaxTaskPeople = {
  assignees: TaxTaskPerson[];
  approvers: TaxTaskPerson[];
  viewers: TaxTaskPerson[];
};

export type TaxTaskInput = {
  title: string;
  description?: string;
  assigneeUserId: number;
  approverUserId: number;
  dueDate: string;
  priority: TaskPriority;
  priorityReason?: string;
  ccUserIds: number[];
  rowVersion?: string;
};

export const taxTasksApi = {
  list: () => api.get<TaxTask[]>("/finance/tax-tasks"),
  people: () => api.get<TaxTaskPeople>("/finance/tax-tasks/people"),
  create: (input: TaxTaskInput, idempotencyKey: string) =>
    api.post<TaxTask>("/finance/tax-tasks", input, {
      headers: { "Idempotency-Key": idempotencyKey },
    }),
  update: (id: number, input: TaxTaskInput) =>
    api.put<TaxTask>(`/finance/tax-tasks/${id}`, input, withIfMatch(input.rowVersion)),
  archive: (id: number, rowVersion: string) =>
    api.delete(`/finance/tax-tasks/${id}`, withIfMatch(rowVersion)),
};

export type LoanRow = {
  id: number;
  number: string;
  lender: string;
  signedOn: string;
  method: "PerDrawdown" | "CreditLine";
  amount: number;
  currency: "VND" | "USD";
  expiresOn: string;
  status: "Active" | "Settled" | "Cancelled";
  followerName: string | null;
  received: number;
  principalPaid: number;
  outstanding: number;
  available: number;
  overLimit: boolean;
  overdue: number;
  dueSoon: number;
  nextDueOn: string | null;
  nextDueAmount: number;
};

export type LoanTotals = {
  outstandingVnd: number;
  dueSoonVnd: number;
  overdueVnd: number;
  usdVndRate: number;
};

export type LoanList = LoanTotals & { items: LoanRow[] };

export type LoanScheduleLine = { dueOn: string; principal: number; interest: number };

export type LoanRepayment = {
  id: number;
  paidOn: string;
  principal: number;
  interest: number;
  bankReference: string;
  reversedOn: string | null;
  reversalReason: string | null;
};

export type LoanDrawdown = {
  id: number;
  number: string;
  receivedOn: string;
  amount: number;
  maturesOn: string;
  rateText: string | null;
  openingPrincipalPaid: number;
  openingNote: string | null;
  cancelled: boolean;
  cancelReason: string | null;
  principalPaid: number;
  interestPaid: number;
  outstanding: number;
  unscheduled: number;
  scheduledInterest: number;
  overduePrincipal: number;
  overdueInterest: number;
  dueSoon: number;
  nextDue: LoanScheduleLine | null;
  schedule: LoanScheduleLine[];
  repayments: LoanRepayment[];
};

export type LoanFile = {
  id: number;
  drawdownId: number | null;
  fileName: string;
  size: number;
  createdAt: string;
};

export type LoanDetail = {
  loan: LoanRow;
  purpose: string;
  interestTerms: string | null;
  collateral: string | null;
  note: string | null;
  followerUserId: number | null;
  settledOn: string | null;
  cancelReason: string | null;
  rowVersion: string;
  drawdowns: LoanDrawdown[];
  files: LoanFile[];
};

export type LoanHistoryRow = {
  id: number;
  action: string;
  beforeJson: string | null;
  afterJson: string | null;
  beforeFollowerName: string | null;
  afterFollowerName: string | null;
  reason: string | null;
  actorName: string;
  at: string;
};

/** Every write carries the version of the loan contract it was read at (007 FR-078). */
export const loansApi = {
  list: () => api.get<LoanList>("/finance/loans"),
  people: () => api.get<TaxTaskPerson[]>("/finance/loans/people"),
  get: (id: number) => api.get<LoanDetail>(`/finance/loans/${id}`),
  history: (id: number) => api.get<LoanHistoryRow[]>(`/finance/loans/${id}/history`),
  create: (body: object) => api.post<LoanDetail>("/finance/loans", body),
  update: (id: number, body: object) => api.put(`/finance/loans/${id}`, body),
  cancel: (id: number, body: object) => api.post(`/finance/loans/${id}/cancel`, body),
  settle: (id: number, body: object) => api.post(`/finance/loans/${id}/settle`, body),
  addDrawdown: (id: number, body: object) => api.post(`/finance/loans/${id}/drawdowns`, body),
  updateDrawdown: (id: number, drawdownId: number, body: object) =>
    api.put(`/finance/loans/${id}/drawdowns/${drawdownId}`, body),
  cancelDrawdown: (id: number, drawdownId: number, body: object) =>
    api.post(`/finance/loans/${id}/drawdowns/${drawdownId}/cancel`, body),
  replaceSchedule: (id: number, drawdownId: number, body: object) =>
    api.put(`/finance/loans/${id}/drawdowns/${drawdownId}/schedule`, body),
  repay: (id: number, drawdownId: number, body: object) =>
    api.post<{ warning: string | null }>(
      `/finance/loans/${id}/drawdowns/${drawdownId}/repayments`,
      body,
    ),
  reverse: (repaymentId: number, body: object) =>
    api.post(`/finance/loans/repayments/${repaymentId}/reverse`, body),
  addFile: (id: number, file: File, rowVersion: string, drawdownId?: number) => {
    const form = new FormData();
    form.append("file", file);
    form.append("rowVersion", rowVersion);
    if (drawdownId) form.append("drawdownId", String(drawdownId));
    return api.post(`/finance/loans/${id}/files`, form);
  },
  file: (id: number, fileId: number) =>
    api.get<Blob>(`/finance/loans/${id}/files/${fileId}`, { responseType: "blob" }),
  removeFile: (id: number, fileId: number, body: object) =>
    api.post(`/finance/loans/${id}/files/${fileId}/remove`, body),
};
