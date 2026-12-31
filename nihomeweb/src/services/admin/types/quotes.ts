import type { RecordArchiveFields } from "../recordArchiveApi";
export type QuoteMethod = "UnitCost" | "Boq" | "File";

/** The contract types a quote can have; the contract form is pre-filled with it. */
export type QuoteType = "Design" | "Construction" | "DesignAndBuild";
export const QUOTE_TYPES: QuoteType[] = ["Design", "Construction", "DesignAndBuild"];

export const QUOTE_METHODS: QuoteMethod[] = ["UnitCost", "Boq"];

export type QuoteStatus =
  | "Draft"
  | "PendingApproval"
  | "Approved"
  | "SentToCustomer"
  | "CustomerApproved"
  | "Rejected"
  | "Expired"
  | "Cancelled";

export const QUOTE_STATUSES: QuoteStatus[] = [
  "Draft",
  "PendingApproval",
  "Approved",
  "SentToCustomer",
  "CustomerApproved",
  "Rejected",
  "Expired",
  "Cancelled",
];

export interface QuoteItemInput {
  itemCode?: string | null;
  name: string;
  unit: string;
  quantity: number | string;
  unitPrice: number | string;
  sortOrder?: number;
}

export interface QuoteItemResponse {
  id: number;
  itemCode?: string;
  name: string;
  unit: string;
  quantity: string;
  unitPrice: string;
  amount: string;
  sortOrder: number;
  sheetName?: string | null;
  priceMissing?: boolean;
}

export interface QuoteApprovalLogResponse {
  id: number;
  action: string;
  fromStatus?: string;
  toStatus: string;
  byUserId?: number;
  byUserName?: string;
  note?: string;
  createdAt: string;
  submitLogId?: number | null;
  evidence?: {
    schemaVersion: number;
    quoteVersion: number;
    mainDocumentId?: number | null;
    attachmentDocumentIds: number[];
    subtotalBeforeTax: number;
    grandTotal: number;
    expectedCost?: number | null;
    quoteType?: QuoteType | null;
    submittedByUserId?: number | null;
    submittedAt: string;
    selectedApprovers: { step: number; userId: number }[];
  } | null;
}

export interface QuoteVersionResponse {
  version: number;
  method: QuoteMethod;
  currency: string;
  type?: QuoteType | null;
  expectedCost?: number | null;
  expectedMarginPercent?: number | null;
  areaSqm?: number;
  unitPricePerSqm?: number;
  packageDescription?: string;
  materialRateRevisionId?: number | null;
  materialRateCatalogId?: number | null;
  materialRateCatalogCode?: string | null;
  materialRateCatalogName?: string | null;
  materialRateRevisionVersion?: number | null;
  pricingEffectiveDate?: string | null;
  catalogUnitPricePerSqm?: number | null;
  rateSource: "Catalog" | "Override" | "CatalogReference";
  rateOverrideReason?: string | null;
  rateOverrideByUserId?: number | null;
  rateOverrideAt?: string | null;
  inputPriceOfferId?: number | null;
  inputPriceVendorName?: string | null;
  inputPriceSupplierReference?: string | null;
  inputPriceSnapshotJson?: string | null;
  subtotal: number;
  discountPercent: number;
  vatPercent: number;
  grandTotal: number;
  items: QuoteItemResponse[];
  capturedAt: string;
  isCurrent: boolean;
}

export interface QuoteResponse extends RecordArchiveFields {
  id: number;
  code: string;
  opportunityId: number | null;
  projectNameText?: string | null;
  projectName?: string | null;
  operationalProjectId?: number | null;
  opportunityName?: string;
  customerId?: number;
  customerName?: string;
  customerArchived?: boolean;
  ownerUserId?: number;
  ownerName?: string;
  method: QuoteMethod;
  version: number;
  currency: string;
  type?: QuoteType | null;
  expectedCost?: number | null;
  /** Percent of the price before VAT after discount; null while the price or cost is missing. */
  expectedMarginPercent?: number | null;
  areaSqm?: number;
  unitPricePerSqm?: number;
  packageDescription?: string;
  materialRateRevisionId?: number | null;
  materialRateCatalogId?: number | null;
  materialRateCatalogCode?: string | null;
  materialRateCatalogName?: string | null;
  materialRateRevisionVersion?: number | null;
  projectBoqRevisionId?: number | null;
  projectBoqRevisionNumber?: number | null;
  pricingEffectiveDate?: string | null;
  catalogUnitPricePerSqm?: number | null;
  rateSource: "Catalog" | "Override" | "CatalogReference";
  rateOverrideReason?: string | null;
  rateOverrideByUserId?: number | null;
  rateOverrideAt?: string | null;
  inputPriceOfferId?: number | null;
  inputPriceVendorName?: string | null;
  inputPriceSupplierReference?: string | null;
  inputPriceSnapshotJson?: string | null;
  subtotal: number;
  discountPercent: number;
  vatPercent: number;
  grandTotal: number;
  grandTotalInWords: string;
  status: QuoteStatus;
  validUntil: string | null;
  expiryReminderDays: number;
  isExpired: boolean;
  note?: string;
  submittedAt?: string;
  approvalApproverUserId?: number | null;
  approvalApproverName?: string | null;
  /** While waiting: false when the person it is with can no longer approve it. */
  approvalApproverAvailable?: boolean | null;
  approvalEmailStatus?: "Pending" | "Sending" | "Sent" | "NeedsAction" | "Cancelled" | null;
  approvalEmailSentAt?: string | null;
  /** The contract already raised from this quote (any status but Cancelled). */
  contractId?: number | null;
  contractNumber?: string | null;
  financeReviewApproved?: boolean;
  approvedAt?: string;
  sentAt?: string;
  closedAt?: string;
  createdAt: string;
  updatedAt: string;
  rowVersion: string;
  items: QuoteItemResponse[];
  approvalLogs: QuoteApprovalLogResponse[];
  /** The approval chain fixed when the quote was sent (empty for a quote sent before chains). */
  approvalSteps?: QuoteApprovalStep[];
}

export interface QuoteDocumentResponse {
  isMain: boolean;
  addedAfterApproval: boolean;
  id: number;
  quoteId: number;
  filePath: string;
  originalFileName: string;
  fileSize: number;
  contentType: string;
  label?: string;
  createdAt: string;
  uploadedByUserId?: number;
  uploadedByName?: string;
}

export interface QuoteListItemResponse extends RecordArchiveFields {
  projectName?: string | null;
  projectNameText?: string | null;
  operationalProjectId?: number | null;
  id: number;
  code: string;
  opportunityId: number | null;
  opportunityName?: string;
  customerName?: string;
  customerArchived?: boolean;
  ownerUserId?: number;
  ownerName?: string;
  approvalApproverUserId?: number | null;
  version: number;
  method: QuoteMethod;
  type?: QuoteType | null;
  currency: string;
  grandTotal: number;
  status: QuoteStatus;
  validUntil: string | null;
  expiryReminderDays: number;
  isExpiringSoon: boolean;
  updatedAt: string;
  rowVersion: string;
}

export interface QuoteListResponse {
  statusCounts?: Record<string, number>;
  total: number;
  page: number;
  pageSize: number;
  items: QuoteListItemResponse[];
}

export interface QuoteVersionsResponse {
  quoteId: number;
  versions: QuoteVersionResponse[];
}

export interface QuotePickerOption {
  id: number;
  name: string;
  code?: string | null;
}

export interface QuoteCreationOptions {
  warnings?: { code: string; field: string }[] | null;
  customers: QuotePickerOption[];
  projects: QuotePickerOption[];
  opportunities: {
    id: number;
    name: string;
    projectId: number | null;
    projectName: string | null;
    projectCode: string | null;
  }[];
  customer?: QuotePickerOption | null;
  emptyReason?: "scope" | "gateRequired" | "projectRequired" | "noOpportunity" | null;
  blockers?: QuotePickerOption[] | null;
  canCreateOpportunity: boolean;
}

export interface CreateFileQuoteRequest {
  customerId: number;
  opportunityId?: number;
  operationalProjectId?: number;
  projectNameText?: string;
  file: File;
}

export interface CreateQuoteRequest {
  draftOnly?: boolean;
  opportunityId: number;
  customerId?: number;
  operationalProjectId?: number;
  ownerUserId?: number | null;
  inputPriceOfferId?: number | null;
  method?: QuoteMethod;
  type?: QuoteType | null;
  expectedCost?: number | null;
  areaSqm?: number | null;
  unitPricePerSqm?: number | null;
  materialRateCatalogId?: number | null;
  pricingEffectiveDate?: string | null;
  rateOverrideReason?: string | null;
  packageDescription?: string;
  items?: QuoteItemInput[];
  discountPercent: number;
  vatPercent: number;
  validUntil?: string | null;
  /** Days before validUntil to remind the owner (0 = on the day). */
  expiryReminderDays?: number;
  note?: string;
}

export interface UpdateQuoteRequest {
  subtotalBeforeTax?: number | null;
  projectNameText?: string | null;
  rowVersion?: string;
  method?: QuoteMethod | null;
  type?: QuoteType | null;
  expectedCost?: number | null;
  ownerUserId?: number | null;
  inputPriceOfferId?: number | null;
  areaSqm?: number | null;
  unitPricePerSqm?: number | null;
  materialRateCatalogId?: number | null;
  pricingEffectiveDate?: string | null;
  rateOverrideReason?: string | null;
  packageDescription?: string;
  // BOQ quotes copy their lines from this approved project BOQ revision.
  projectBoqRevisionId?: number | null;
  boqManualSubtotal?: number | null;
  items?: QuoteItemInput[];
  discountPercent: number;
  vatPercent: number;
  validUntil?: string | null;
  /** Days before validUntil to remind the owner (0 = on the day). */
  expiryReminderDays?: number;
  note?: string;
}

export interface QuoteProjectBoq {
  revisionId: number;
  revisionNumber: number;
  status: string;
  currency: string;
  total: number;
  lineCount: number;
  approvedAt?: string | null;
  upstreamContractNumber?: string | null;
  sourceFileName?: string | null;
  templateCode?: string | null;
}

export interface QuoteWorkflowRequest {
  rowVersion?: string;
  note?: string;
}

export interface QuoteApprovalCandidate {
  id: number;
  name: string;
  email: string;
  roleName: string;
  roleLabelKey?: string | null;
  departmentId?: number | null;
  departmentLabelKey?: string | null;
}

export interface QuoteApprovalStep {
  order: number;
  name: string;
  approverUserId: number;
  approverName: string;
  state: "Approved" | "Current" | "Waiting";
  decidedAt?: string | null;
  dueAt?: string | null;
  /** False when this approver can no longer approve (deactivated, other role, no permission). */
  available?: boolean;
  /** A person tagged by name, not picked from the workflow's roles. */
  tagged?: boolean;
}

/** A step of the quote workflow for the next submission, with who may approve it. */
export interface QuoteApprovalChainStep {
  order: number;
  name: string;
  slaHours: number;
  candidates: QuoteApprovalCandidate[];
}

export interface QuoteApprovalPreview {
  previewToken: string;
  approverUserId: number;
  approverName: string;
  toEmail: string;
  ccEmails: string[];
  subject: string;
  body: string;
  /** False when ADMIN turned this email off: the quote is still sent for approval, without an email. */
  emailEnabled: boolean;
}

export interface QuoteEmailPreviewResponse {
  toEmail: string;
  subject: string;
  body: string;
  canEdit: boolean;
  attachmentFileName: string;
  attachmentContentType: string;
}

export interface SendQuoteEmailRequest extends QuoteWorkflowRequest {
  toEmail: string;
  subject: string;
  body: string;
  languageCode: string;
}

export interface ExtendQuoteValidityRequest {
  rowVersion?: string;
  newValidUntil: string;
  note?: string;
}

export type MaterialRateRevisionStatus = "Draft" | "Approved" | "Rejected" | "Retired";

export type MaterialRateCatalogType = "InvestmentRate" | "Boq";

export interface MaterialRateCatalogResponse {
  id: number;
  catalogType: MaterialRateCatalogType;
  code: string;
  name: string;
  description?: string | null;
  currency: string;
  isActive: boolean;
  revisionCount: number;
  createdAt: string;
  updatedAt: string;
}

export interface MaterialRateLineResponse {
  id: number;
  materialCode: string;
  materialName: string;
  unit: string;
  quantity: string;
  normPerSqm: string;
  unitRate: string;
  wastePercent: string;
  amountPerSqm: string;
  sortOrder: number;
}

export interface MaterialRateRevisionResponse {
  id: number;
  catalogId: number;
  catalogType: MaterialRateCatalogType;
  catalogCode: string;
  catalogName: string;
  currency: string;
  version: number;
  status: MaterialRateRevisionStatus;
  effectiveFrom: string;
  effectiveTo?: string | null;
  note?: string | null;
  decisionNote?: string | null;
  decidedAt?: string | null;
  createdAt: string;
  updatedAt: string;
  importSourceFileName?: string | null;
  importSourceHash?: string | null;
  importedAt?: string | null;
  totalRatePerSqm: string;
  totalAmount: string;
  lines: MaterialRateLineResponse[];
}

export interface UpsertMaterialRateCatalogRequest {
  catalogType: MaterialRateCatalogType;
  code: string;
  name: string;
  description?: string | null;
  currency: string;
  isActive: boolean;
}

export interface CreateMaterialRateRevisionRequest {
  effectiveFrom: string;
  effectiveTo?: string | null;
  note?: string | null;
}

export interface UpsertInvestmentRateLineRequest {
  materialCode: string;
  materialName: string;
  unit: string;
  normPerSqm: string;
  unitRate: string;
  wastePercent: string;
}

export interface CsvImportError {
  row?: number | null;
  column?: number | null;
  message: string;
  messageKey?: string | null;
  messageArgs?: Record<string, string | number> | null;
}

export interface MaterialRateImportResponse {
  importedCount: number;
  errors: CsvImportError[];
}

export interface QuoteListParams {
  archived?: boolean;
  status?: QuoteStatus;
  opportunityId?: number;
  customerId?: number;
  ownerUserId?: number;
  createdFrom?: string;
  createdTo?: string;
  minValue?: number;
  maxValue?: number;
  search?: string;
  page?: number;
  pageSize?: number;
}

export interface CsvImportError {
  row?: number | null;
  column?: number | null;
  message: string;
}
