import { STATUS_TONE_CLASSES } from "@/components/admin/StatusPill";
import type {
  CustomerRelationshipStatus,
  LeadStatus,
  MaterialRateRevisionStatus,
  OpportunityStage,
  QuoteStatus,
  SurveyDriveSyncStatus,
  TenderStatus,
} from "@/services/adminApi";

/**
 * Shared CRM & Sales status pill classes mapped to DESIGN.md's semantic tones.
 * Never uses `destructive` as a status fill; rejected/lost/failed states use `danger`.
 */
export const LEAD_STATUS_STYLES: Record<LeadStatus, string> = {
  New: STATUS_TONE_CLASSES.info,
  Contacted: STATUS_TONE_CLASSES.warning,
  Interested: STATUS_TONE_CLASSES.success,
  NotInterested: STATUS_TONE_CLASSES.neutral,
  Converted: STATUS_TONE_CLASSES.success,
  Junk: STATUS_TONE_CLASSES.danger,
};

export const CUSTOMER_STATUS_STYLES: Record<CustomerRelationshipStatus, string> = {
  Prospect: STATUS_TONE_CLASSES.info,
  InProgress: STATUS_TONE_CLASSES.info,
  Signed: STATUS_TONE_CLASSES.success,
  Suspended: STATUS_TONE_CLASSES.neutral,
};

export const OPPORTUNITY_STAGE_STYLES: Record<OpportunityStage, string> = {
  Prospecting: STATUS_TONE_CLASSES.info,
  Qualification: STATUS_TONE_CLASSES.info,
  Proposal: STATUS_TONE_CLASSES.info,
  Negotiation: STATUS_TONE_CLASSES.warning,
  Won: STATUS_TONE_CLASSES.success,
  Lost: STATUS_TONE_CLASSES.danger,
};

export const OPPORTUNITY_STAGE_DOT: Record<OpportunityStage, string> = {
  Prospecting: "bg-info",
  Qualification: "bg-info",
  Proposal: "bg-info",
  Negotiation: "bg-warning",
  Won: "bg-success",
  Lost: "bg-danger",
};

export function quoteStatusLabelKey(status: string): string {
  if (status === "CustomerApproved") return "quotes.status.Closed";
  if (status === "Rejected") return "quotes.status.Unsuccessful";
  return `quotes.status.${status}`;
}

export const QUOTE_STATUS_STYLES: Record<QuoteStatus, string> = {
  Draft: STATUS_TONE_CLASSES.neutral,
  PendingApproval: STATUS_TONE_CLASSES.warning,
  Approved: STATUS_TONE_CLASSES.success,
  SentToCustomer: STATUS_TONE_CLASSES.info,
  CustomerApproved: STATUS_TONE_CLASSES.success,
  Rejected: STATUS_TONE_CLASSES.danger,
  Expired: STATUS_TONE_CLASSES.warning,
  Cancelled: STATUS_TONE_CLASSES.neutral,
};

export const SURVEY_DRIVE_STATUS_STYLES: Record<SurveyDriveSyncStatus, string> = {
  NotSynced: STATUS_TONE_CLASSES.neutral,
  Syncing: STATUS_TONE_CLASSES.warning,
  Synced: STATUS_TONE_CLASSES.success,
  Failed: STATUS_TONE_CLASSES.danger,
};

export const TENDER_STATUS_STYLES: Record<TenderStatus, string> = {
  Preparing: STATUS_TONE_CLASSES.neutral,
  Submitted: STATUS_TONE_CLASSES.info,
  Won: STATUS_TONE_CLASSES.success,
  Lost: STATUS_TONE_CLASSES.danger,
  Cancelled: STATUS_TONE_CLASSES.neutral,
};

export const MATERIAL_RATE_STATUS_STYLES: Record<MaterialRateRevisionStatus, string> = {
  Draft: STATUS_TONE_CLASSES.neutral,
  Approved: STATUS_TONE_CLASSES.success,
  Rejected: STATUS_TONE_CLASSES.danger,
  Retired: STATUS_TONE_CLASSES.neutral,
};
