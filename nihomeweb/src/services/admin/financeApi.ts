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

export const financeApi = {
  contractOverview: () => api.get<FinanceContractOverview>("/finance/overview/contracts"),
  cashOverview: (year: number) =>
    api.get<FinanceCashOverview>("/finance/overview/cash", { params: { year } }),
};
