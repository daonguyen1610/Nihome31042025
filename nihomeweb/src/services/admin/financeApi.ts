import api, { withIfMatch } from "@/lib/api";
import type { TaskPriority } from "@/lib/taskPriority";
import type { WorkTaskStatus } from "@/services/admin/types/operationalProjects";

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
    api.post("/finance/tax-tasks", input, { headers: { "Idempotency-Key": idempotencyKey } }),
  update: (id: number, input: TaxTaskInput) =>
    api.put(`/finance/tax-tasks/${id}`, input, withIfMatch(input.rowVersion)),
  archive: (id: number, rowVersion: string) =>
    api.delete(`/finance/tax-tasks/${id}`, withIfMatch(rowVersion)),
};
