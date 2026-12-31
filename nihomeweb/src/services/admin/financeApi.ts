import api from "@/lib/api";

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
