import type { QuoteApprovalCandidate, QuoteApprovalChainStep } from "./quotes";

export const CONTRACT_PHASES = ["Negotiation", "Execution", "Completion", "Liquidation"] as const;
export type ContractPhase = (typeof CONTRACT_PHASES)[number];

export type ContractStatus =
  | "Draft"
  | "UnderReview"
  | "Approved"
  | "Signed"
  | "InProgress"
  | "OnHold"
  | "Settled"
  | "Liquidated"
  | "Cancelled";

export const CONTRACT_STATUSES: ContractStatus[] = [
  "Draft",
  "UnderReview",
  "Approved",
  "Signed",
  "InProgress",
  "OnHold",
  "Settled",
  "Liquidated",
  "Cancelled",
];

/** One BOQ item a purchase contract takes over its ceiling (GET /contracts/{id}/boq-ceiling). Prices are VND. */
export interface BoqCeilingViolation {
  itemCode: string;
  description: string;
  unit: string;
  quantity: number;
  committedElsewhere: number;
  boqQuantity: number;
  negotiatedUnitPrice: number;
  budgetUnitPrice: number | null;
  priceExceeded: boolean;
  quantityExceeded: boolean;
  removedFromBoq: boolean;
  otherContractNumbers: string[];
  otherContractCount: number;
}

export type BoqCeilingMode = "Warn" | "Block";

export interface ContractBoqCeiling {
  applies: boolean;
  mode: BoqCeilingMode;
  /** True once the contract went to review: the lines are the ones found when it was sent. */
  recorded: boolean;
  violations: BoqCeilingViolation[];
}

/** Who a contract can be sent to for internal review (GET /contracts/{id}/review-chain). */
export interface ContractReviewChain {
  steps: QuoteApprovalChainStep[];
  reviewers: QuoteApprovalCandidate[];
}
