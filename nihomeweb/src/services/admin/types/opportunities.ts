import type { QuoteApprovalChainStep, QuoteApprovalStep } from "./quotes";

export type OpportunityStage =
  "Prospecting" | "Qualification" | "Proposal" | "Negotiation" | "Won" | "Lost";

export const OPPORTUNITY_STAGES: OpportunityStage[] = [
  "Prospecting",
  "Qualification",
  "Proposal",
  "Negotiation",
  "Won",
  "Lost",
];

export type OpportunityExpectedContract =
  "Design" | "DesignAndBuildSeparate" | "DesignBuildQuoted" | "DesignBuildTender";

export const OPPORTUNITY_EXPECTED_CONTRACTS: OpportunityExpectedContract[] = [
  "Design",
  "DesignAndBuildSeparate",
  "DesignBuildQuoted",
  "DesignBuildTender",
];

export type AssessmentRisk = "Low" | "Medium" | "High";

export const ASSESSMENT_RISKS: AssessmentRisk[] = ["Low", "Medium", "High"];

export type OpportunityAssessmentStatus = "Draft" | "PendingApproval" | "Approved" | "Stopped";

/** The four risk groups of the assessment (PH-01), in the order of the form. */
export const ASSESSMENT_RISK_GROUPS = [
  "legalRisk",
  "customerFinanceRisk",
  "technicalRisk",
  "companyCapacityRisk",
] as const;

export type AssessmentRiskGroup = (typeof ASSESSMENT_RISK_GROUPS)[number];

/** What blocks sending the assessment; the code is translated, the link is where to fix it. */
export interface OpportunityAssessmentMissing {
  code: string;
  linkUrl?: string | null;
}

/** GET /opportunities/{id}/assessment: the inputs, what is read from other records, and what is missing. */
export interface OpportunityAssessment {
  opportunityId: number;
  opportunityStage: OpportunityStage;
  ownerUserId?: number | null;
  customerId: number;
  customerName: string;
  customerArchived?: boolean;
  contactName?: string | null;
  contactPhone?: string | null;
  contactEmail?: string | null;
  operationalProjectId?: number | null;
  projectCode?: string | null;
  siteAddress?: string | null;
  siteAreaM2?: number | null;
  surveys: {
    id: number;
    code: string;
    status: "Planned" | "Completed";
    surveyDate: string;
    archived?: boolean;
  }[];
  expectedContract?: OpportunityExpectedContract | null;
  customerRequirements?: string | null;
  legalRisk?: AssessmentRisk | null;
  legalRiskNote?: string | null;
  customerFinanceRisk?: AssessmentRisk | null;
  customerFinanceRiskNote?: string | null;
  technicalRisk?: AssessmentRisk | null;
  technicalRiskNote?: string | null;
  companyCapacityRisk?: AssessmentRisk | null;
  companyCapacityRiskNote?: string | null;
  status: OpportunityAssessmentStatus;
  steps: QuoteApprovalStep[];
  stepIndex?: number | null;
  submittedByUserId?: number | null;
  returnReason?: string | null;
  missing: OpportunityAssessmentMissing[];
  /** Empty until the owner saves the assessment the first time. */
  rowVersion: string;
}

export type SaveOpportunityAssessment = Partial<
  Pick<
    OpportunityAssessment,
    | "expectedContract"
    | "customerRequirements"
    | "legalRisk"
    | "legalRiskNote"
    | "customerFinanceRisk"
    | "customerFinanceRiskNote"
    | "technicalRisk"
    | "technicalRiskNote"
    | "companyCapacityRisk"
    | "companyCapacityRiskNote"
  >
> & { rowVersion?: string };

/** GET /opportunities/{id}/assessment/chain. */
export interface OpportunityAssessmentChain {
  steps: QuoteApprovalChainStep[];
}
