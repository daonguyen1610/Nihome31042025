import { ADMIN_PERMS } from "@/lib/adminPermissions";

type Has = (code: string) => boolean;

export type FinanceTab = { to: string; labelKey: string; allowed: (has: Has) => boolean };

// The same gate as the contract list (007 FR-065).
const contractSide = (has: Has, direction: string) =>
  has(ADMIN_PERMS.contracts) && (has(ADMIN_PERMS.contractsViewAll) || has(direction));

/** The company-wide contract gate of either direction (007 FR-065). */
export const canSeeContractOverview = (has: Has) =>
  has(ADMIN_PERMS.contracts) &&
  (has(ADMIN_PERMS.contractsViewAll) ||
    (has(ADMIN_PERMS.operationalProjectsViewAll) &&
      (has(ADMIN_PERMS.contractsViewUpstreamAll) || has(ADMIN_PERMS.contractsViewDownstreamAll))));

export const canSeeCashOverview = (has: Has) =>
  has(ADMIN_PERMS.financeCashFlow) && has(ADMIN_PERMS.financeCashFlowViewAll);

export const financeSections = {
  contracts: {
    labelKey: "financeNav.contracts",
    tabs: [
      {
        to: "/admin/finance/contracts",
        labelKey: "financeNav.tab.receivable",
        allowed: (has: Has) => contractSide(has, ADMIN_PERMS.contractsViewUpstreamAll),
      },
      {
        to: "/admin/finance/input-contracts",
        labelKey: "financeNav.tab.payable",
        allowed: (has: Has) => contractSide(has, ADMIN_PERMS.contractsViewDownstreamAll),
      },
    ],
  },
  cash: {
    labelKey: "financeNav.cash",
    tabs: [
      {
        to: "/admin/finance/cash-flow",
        labelKey: "financeNav.tab.cashFlow",
        allowed: (has: Has) => has(ADMIN_PERMS.financeCashFlow),
      },
      {
        to: "/admin/finance/cash-flow/vouchers",
        labelKey: "financeNav.tab.vouchers",
        allowed: (has: Has) => has(ADMIN_PERMS.financeCashFlow),
      },
      {
        to: "/admin/finance/project-profit",
        labelKey: "financeNav.tab.profit",
        allowed: (has: Has) => has(ADMIN_PERMS.financeProfit),
      },
      {
        to: "/admin/finance-control",
        labelKey: "financeNav.tab.control",
        allowed: (has: Has) =>
          [
            ADMIN_PERMS.financePayments,
            ADMIN_PERMS.financePeriods,
            ADMIN_PERMS.financeCorrections,
          ].some(has),
      },
    ],
  },
} satisfies Record<string, { labelKey: string; tabs: FinanceTab[] }>;

export type FinanceSectionId = keyof typeof financeSections;

export const permittedTabs = (section: FinanceSectionId, has: Has): FinanceTab[] =>
  financeSections[section].tabs.filter((tab) => tab.allowed(has));
