import type { QuoteApprovalStep } from "./quotes";
import type { BoqUsageLevel, ContractDirection, ContractType } from "./operationalProjects";
import type { ContractStatus } from "./contracts";
import type { MaterialSampleWarning } from "@/services/materialSamplesApi";

export interface CostPlanReport {
  state: "Ready" | "NoContract" | "NoApprovedBoq" | "OtherTemplate";
  projectCode: string;
  projectName: string;
  originalAmount: number | null;
  currentAmount: number | null;
  unconfirmedAmount: number | null;
  projectedAmount: number | null;
  usdVndRate: number;
  staleMrBoq: boolean;
  lines: CostPlanLine[];
  unallocated: {
    contractId: number | null;
    contractNumber: string | null;
    counterparty: string | null;
    hasLines: boolean;
    amount: number | null;
  }[];
}

export interface CostPlanLine {
  itemCode: string;
  description: string;
  unit: string;
  sheetName: string | null;
  groupName: string | null;
  kind: "Boq" | "Variation" | "Outside";
  originalQuantity: number;
  currentQuantity: number;
  unconfirmedQuantity: number;
  unitPrice: number | null;
  currentAmount: number | null;
  boughtQuantity: number;
  pendingQuantity: number;
  percent: number | null;
  projectedAmount: number | null;
  overPlan: boolean;
  mixedSources: boolean;
  partialPrice: boolean;
  basis: "BoqEstimate" | "VatInclusive" | "Unpriced" | null;
  contracts: CostPlanContract[] | null;
}

export interface CostPlanContract {
  contractId: number;
  contractNumber: string;
  counterparty: string;
  signed: boolean;
  cancelled: boolean;
  ordered: number;
  delivered: number;
}

export interface BoqForecastEntry {
  id: number;
  quantity: number;
  usedQuantity: number;
  approvedQuantity: number;
  unit: string;
  recordedByName: string;
  createdAt: string;
}

export interface BoqLineForecast {
  applies: boolean;
  due: boolean;
  used: number;
  over: number | null;
  latest: BoqForecastEntry | null;
}

export interface BoqForecastRequest {
  itemCode: string;
  quantity: number;
  seenUsed: number;
  seenApproved: number;
  seenUnit: string;
}

export interface ProjectBoqLineResponse {
  boqUsageLevel?: BoqUsageLevel | null;
  forecast?: BoqLineForecast | null;
  id: number;
  itemCode: string;
  description: string;
  unit: string;
  approvedQuantity: number;
  budgetUnitPrice: number;
  amount: number;
  sheetName?: string | null;
  sourceRow?: number | null;
  stt?: string | null;
  groupName?: string | null;
  priceMissing?: boolean;
  /** The other columns of the 18-column template; absent on lines of the other templates. */
  detail?: ProjectBoqLineDetail | null;
}

export interface ProjectBoqLineDetail {
  customerCode?: string | null;
  brand?: string | null;
  note?: string | null;
  workCode?: string | null;
  isMaterial: boolean;
  materialUnitPrice?: number | null;
  labourUnitPrice?: number | null;
  materialAmount?: number | null;
  labourAmount?: number | null;
  plannedMaterial?: number | null;
  plannedLabour?: number | null;
  plannedMachine?: number | null;
}

export interface ProjectBoqSheetResponse {
  name: string;
  itemCount: number;
  missingPriceCount: number;
  total: number;
}

export interface WorkPackageBoqWorkbook {
  id: number;
  revisionNumber: number;
  status: string;
  templateCode?: string | null;
  sourceFileName?: string | null;
  currency: string;
  total: number;
  lineCount: number;
  missingPriceCount: number;
  preparedByUserId: number;
  preparedByName?: string | null;
  createdAt: string;
  submittedAt?: string | null;
  approvedAt?: string | null;
  rejectedAt?: string | null;
  decisionReason?: string | null;
  /** The approver the sender chose; only they may decide. */
  approvalApproverUserId?: number | null;
  approvalApproverName?: string | null;
  /** The current user may approve or reject this submitted record. */
  canDecide?: boolean;
  rowVersion: string;
}

export interface BoqLibraryTemplate {
  code: string;
  nameKey: string;
  descriptionKey?: string | null;
  file: string;
  sheets: { name: string; isData: boolean; itemCount: number }[];
}

export interface BoqLibrarySheetOutline {
  name: string;
  isData: boolean;
  itemCount: number;
  rows: {
    row: number;
    stt?: string | null;
    description: string;
    unit?: string | null;
    kind: "group" | "item" | "subtotal" | "total";
  }[];
}

export interface BoqTemplateResponse {
  code: string;
  nameKey: string;
  /** Says which workbooks the template fits; only some templates have one. */
  descriptionKey?: string | null;
  file: string;
}

export interface ProjectBoqWorkbookPreviewResponse {
  templateCode: string;
  sourceHash: string;
  sheets: (ProjectBoqSheetResponse & {
    skippedCount: number;
    missingUnitCount: number;
    negativeQuantityCount?: number;
  })[];
  itemCount: number;
  negativeQuantityCount?: number;
  skippedCount: number;
  missingPriceCount: number;
  allowsUnpricedSubmit?: boolean;
  missingUnitCount: number;
  total: number;
  // Parts of the template the file lacks; the import needs acceptWarnings when there are any.
  warningCount: number;
  warnings: { code: string; sheet?: string | null; cell?: string | null; limit?: string | null }[];
}

// What the BOQ file holds; the whole revision is a superset.
export type BoqLines = Pick<ProjectBoqRevisionResponse, "currency" | "sheets" | "lines">;

export interface ProjectBoqRevisionResponse {
  id: number;
  /** Detail read only: the caller is the project's PM or BGĐ and did not prepare it. */
  canDecide?: boolean;
  operationalProjectId: number;
  upstreamContractId?: number | null;
  upstreamContractNumber?: string | null;
  revisionNumber: number;
  currency: string;
  status: string;
  sourceTenderEstimateRevisionId?: number | null;
  sourceContractAppendixId?: number | null;
  costTotal: number;
  preparedByUserId: number;
  preparedByName?: string | null;
  submittedAt?: string | null;
  approvedAt?: string | null;
  rejectedAt?: string | null;
  decisionReason?: string | null;
  isFinal: boolean;
  createdAt: string;
  updatedAt: string;
  rowVersion: string;
  templateCode?: string | null;
  sourceFileName?: string | null;
  hasWorkbook?: boolean;
  allowsUnpricedSubmit?: boolean;
  sourceWorkPackageId?: number | null;
  sheets?: ProjectBoqSheetResponse[];
  lines: ProjectBoqLineResponse[];
}

export interface ProjectBoqRevisionListItemResponse {
  id: number;
  operationalProjectId: number;
  upstreamContractId?: number | null;
  upstreamContractNumber?: string | null;
  revisionNumber: number;
  currency: string;
  status: string;
  costTotal: number;
  lineCount: number;
  unpricedConfirmCount?: number;
  itemCodes: string[];
  preparedByUserId: number;
  preparedByName?: string | null;
  submittedAt?: string | null;
  approvedAt?: string | null;
  rejectedAt?: string | null;
  isFinal: boolean;
  createdAt: string;
  updatedAt: string;
  rowVersion: string;
}

export interface ProjectBoqRevisionListResponse {
  total: number;
  page: number;
  pageSize: number;
  items: ProjectBoqRevisionListItemResponse[];
}

export interface ProjectBoqRevisionListParams {
  search?: string;
  status?: string;
  sortBy?: "revision" | "status" | "total" | "preparedBy" | "createdAt" | "updatedAt";
  sortDirection?: "asc" | "desc";
  page?: number;
  pageSize?: number;
}

export interface MaterialRequestLineResponse {
  siteLocation?: string | null;
  siteNote?: string | null;
  id: number;
  projectBoqLineId: number;
  itemCode: string;
  description: string;
  unit: string;
  requestedQuantity: number;
  receivedQuantity: number;
  boqApprovedQuantity: number;
  boqRemainingQuantity: number;
  boqUsageLevel?: BoqUsageLevel | null;
  materialSampleWarnings?: MaterialSampleWarning[];
}

export interface MaterialRequestResponse {
  fromSiteProposal?: boolean;
  siteProposalId?: number | null;
  siteProposalCode?: string | null;
  approvalHistory?: ResourceApprovalHistoryItem[];
  waitingForVariation: boolean;
  waitingSourceCode: string | null;
  id: number;
  operationalProjectId: number;
  code: string;
  status: string;
  siteRequesterUserId: number;
  siteRequesterName?: string | null;
  responsibleSiteUserId: number;
  responsibleSiteUserName?: string | null;
  assignedProcurementUserId: number;
  assignedProcurementUserName?: string | null;
  requiredAt: string;
  note?: string | null;
  submittedAt?: string | null;
  submittedByUserId?: number | null;
  submittedByName?: string | null;
  /** Requested quantity × BOQ unit price, summed over the lines (VND before VAT). */
  requestedAmount: number;
  unpricedLineCount?: number;
  /** Limit A when the request was sent; null when none was set. */
  approvalLimit?: number | null;
  /** Above limit A when sent: only BGĐ decides it. */
  requiresBoardApproval?: boolean;
  approvedAt?: string | null;
  approvedByUserId?: number | null;
  approvedByName?: string | null;
  rejectedAt?: string | null;
  rejectedByUserId?: number | null;
  rejectedByName?: string | null;
  fulfilledAt?: string | null;
  cancelledAt?: string | null;
  decisionReason?: string | null;
  createdAt: string;
  updatedAt: string;
  rowVersion: string;
  lines: MaterialRequestLineResponse[];
}

export interface BoqExcessRow {
  boqLineId: number;
  itemCode: string;
  unit: string;
  requested: number;
  sent: number;
  waiting: number;
}

export type ConfirmedBoqSplit = Pick<BoqExcessRow, "boqLineId" | "sent">[];

export interface ResourceApprovalHistoryItem {
  userId: number;
  userName?: string | null;
  state: string;
  reason?: string | null;
  at: string;
  daysLeft?: number | null;
  requiredDays?: number | null;
}

export interface MaterialRequestDetailResponse extends MaterialRequestResponse {
  /** The caller may decide: the project's PM (within limit A) or BGĐ, and not the requester. */
  canDecide?: boolean;
  canSiteCheck?: boolean;
  canReturnFromSiteCheck?: boolean;
  approvalSteps?: QuoteApprovalStep[];
  operationalProjectCode: string;
  operationalProjectName: string;
  customerId: number;
  customerName: string;
  contracts: Array<{
    id: number;
    contractNumber: string;
    direction: ContractDirection;
    type: ContractType;
    vendorId?: number | null;
    vendorName?: string | null;
    status: ContractStatus;
  }>;
}

export interface MaterialRequestBoqLineOptionResponse {
  id: number;
  itemCode: string;
  description: string;
  unit: string;
  approvedQuantity: number;
  remainingQuantity: number;
  boqUsageLevel?: BoqUsageLevel;
}

export interface MaterialRequestBoqContextResponse {
  revisionId: number;
  revisionNumber: number;
  lines: MaterialRequestBoqLineOptionResponse[];
}

export interface MaterialRequestListResponse {
  total: number;
  page: number;
  pageSize: number;
  items: MaterialRequestResponse[];
  currentApprovedBoq?: MaterialRequestBoqContextResponse | null;
}

export interface MaterialRequestListParams {
  pendingDelivery?: boolean;
  search?: string;
  status?: string;
  siteRequesterUserId?: number;
  responsibleSiteUserId?: number;
  assignedProcurementUserId?: number;
  requiredFrom?: string;
  requiredTo?: string;
  sortBy?: "code" | "status" | "requiredAt" | "updatedAt";
  sortDirection?: "asc" | "desc";
  page?: number;
  pageSize?: number;
}

export interface ProcurementContractLineResponse {
  id: number;
  contractId: number;
  contractNumber: string;
  projectBoqLineId: number;
  itemCode: string;
  procurementOwnerUserId: number;
  procurementOwnerName?: string | null;
  quantity: number;
  budgetUnitPrice: number;
  negotiatedUnitPrice: number;
  rowVersion: string;
}

export interface WarehouseReceiptLineResponse {
  id: number;
  materialRequestLineId: number;
  contractLineId?: number | null;
  materialRequestCode: string;
  itemCode: string;
  description: string;
  unit: string;
  requestedQuantity: number;
  netReceivedQuantity: number;
  contractNumber?: string | null;
  vendorName?: string | null;
  receivedQuantity: number;
}

export interface WarehouseReceiptResponse {
  id: number;
  operationalProjectId: number;
  code: string;
  status: string;
  reversalOfReceiptId?: number | null;
  reversalTransactionId?: number | null;
  receivedByUserId: number;
  receivedByName?: string | null;
  inspectedAt: string;
  postedAt?: string | null;
  postedByUserId?: number | null;
  postedByName?: string | null;
  reversalReason?: string | null;
  createdAt: string;
  updatedAt: string;
  rowVersion: string;
  lines: WarehouseReceiptLineResponse[];
}

export interface WarehouseIssueLineResponse {
  id: number;
  projectBoqLineId: number;
  itemCode: string;
  description: string;
  unit: string;
  boqApprovedQuantity: number;
  stockOnHand: number;
  issuedQuantity: number;
}

export interface WarehouseIssueResponse {
  id: number;
  operationalProjectId: number;
  code: string;
  status: string;
  reversalOfIssueId?: number | null;
  reversalTransactionId?: number | null;
  responsibleSiteUserId: number;
  responsibleSiteUserName?: string | null;
  issuedByUserId: number;
  issuedByName?: string | null;
  issuedAt: string;
  postedAt?: string | null;
  postedByUserId?: number | null;
  postedByName?: string | null;
  workItemCode?: string | null;
  reversalReason?: string | null;
  createdAt: string;
  updatedAt: string;
  rowVersion: string;
  lines: WarehouseIssueLineResponse[];
}

export interface WarehouseBusinessContext {
  operationalProjectCode: string;
  operationalProjectName: string;
  customerId: number;
  customerName: string;
  contracts: MaterialRequestDetailResponse["contracts"];
}

export interface WarehouseReceiptDetailResponse
  extends WarehouseReceiptResponse, WarehouseBusinessContext {}

export interface WarehouseIssueDetailResponse
  extends WarehouseIssueResponse, WarehouseBusinessContext {}

export interface WarehouseTransactionListItemResponse {
  id: number;
  operationalProjectId: number;
  type: "Receipt" | "Issue";
  code: string;
  status: string;
  occurredAt: string;
  postedAt?: string | null;
  actorUserId: number;
  actorName?: string | null;
  responsibleUserId?: number | null;
  responsibleUserName?: string | null;
  workItemCode?: string | null;
  reversalOfId?: number | null;
  reversalReason?: string | null;
  lineCount: number;
  totalQuantity: number;
  itemCodes: string[];
  createdAt: string;
  updatedAt: string;
  rowVersion: string;
}

export interface WarehouseStockItemResponse {
  projectBoqLineId: number;
  itemCode: string;
  description: string;
  unit: string;
  boqApprovedQuantity: number;
  receivedQuantity: number;
  issuedQuantity: number;
  onHandQuantity: number;
}

export interface WarehouseTransactionListResponse {
  total: number;
  page: number;
  pageSize: number;
  items: WarehouseTransactionListItemResponse[];
  stock: WarehouseStockItemResponse[];
}

export interface WarehouseTransactionListParams {
  search?: string;
  status?: string;
  type?: "receipt" | "issue";
  responsibleUserId?: number;
  occurredFrom?: string;
  occurredTo?: string;
  sortBy?: "occurredAt" | "code" | "status" | "type" | "updatedAt";
  sortDirection?: "asc" | "desc";
  page?: number;
  pageSize?: number;
}

export type MaterialAlertType = "OverBoq" | "Shortage";

export type MaterialAlertStatus = "Open" | "Acknowledged" | "Resolved";

export type MaterialAlertSeverity = "Warning" | "Critical";

export interface MaterialAlertEventResponse {
  id: number;
  type: string;
  fromStatus?: string | null;
  toStatus: MaterialAlertStatus;
  reason?: string | null;
  changedByUserId: number;
  changedByName?: string | null;
  changedAt: string;
}

export interface MaterialAlertResponse {
  id: number;
  operationalProjectId: number;
  projectManagerUserId?: number | null;
  operationalProjectCode: string;
  operationalProjectName: string;
  customerId: number;
  customerName: string;
  projectBoqLineId?: number | null;
  code: string;
  type: MaterialAlertType;
  status: MaterialAlertStatus;
  severity: MaterialAlertSeverity;
  itemCode: string;
  description: string;
  unit: string;
  boqAllowance: number;
  requiredQuantity: number;
  receivedQuantity: number;
  issuedQuantity: number;
  onHandQuantity: number;
  varianceQuantity: number;
  sourceEntityType: string;
  sourceEntityId: number;
  assignedToUserId: number;
  assignedToUserName?: string | null;
  detectedAt: string;
  acknowledgedAt?: string | null;
  acknowledgedByUserId?: number | null;
  acknowledgedByName?: string | null;
  acknowledgementNote?: string | null;
  resolvedAt?: string | null;
  lastEvaluatedAt: string;
  createdAt: string;
  updatedAt: string;
  rowVersion: string;
  contracts: MaterialRequestDetailResponse["contracts"];
  events: MaterialAlertEventResponse[];
}

export interface MaterialAlertListResponse {
  total: number;
  page: number;
  pageSize: number;
  statusCounts: Partial<Record<MaterialAlertStatus, number>>;
  items: MaterialAlertResponse[];
}

export interface MaterialAlertListParams {
  search?: string;
  type?: MaterialAlertType;
  status?: MaterialAlertStatus;
  severity?: MaterialAlertSeverity;
  assignedToUserId?: number;
  sortBy?: "detectedAt" | "updatedAt" | "severity" | "variance" | "itemCode";
  sortDirection?: "asc" | "desc";
  page?: number;
  pageSize?: number;
}

export interface WarehouseReceiptUpsertRequest {
  inspectedAt: string;
  receivedByUserId: number;
  lines: Array<{
    materialRequestLineId: number;
    contractLineId?: number | null;
    receivedQuantity: number;
  }>;
  rowVersion?: string;
}

export interface WarehouseIssueUpsertRequest {
  issuedAt: string;
  responsibleSiteUserId: number;
  issuedByUserId: number;
  workItemCode?: string | null;
  lines: Array<{ projectBoqLineId: number; issuedQuantity: number }>;
  rowVersion?: string;
}

export interface VendorRatingResponse {
  id: number;
  operationalProjectId: number;
  contractId: number;
  contractNumber: string;
  vendorId: number;
  vendorName: string;
  versionNumber: number;
  status: string;
  procurementOwnerUserId: number;
  procurementOwnerName?: string | null;
  qualityScore: number;
  scheduleScore: number;
  costScore: number;
  hseScore: number;
  overallScore: number;
  comments?: string | null;
  preparedByUserId: number;
  submittedAt?: string | null;
  approvedAt?: string | null;
  decisionReason?: string | null;
  supersedesVendorRatingId?: number | null;
  rowVersion: string;
}

export interface ProcurementWorkspaceResponse {
  boqRevisions: ProjectBoqRevisionResponse[];
  materialRequests: MaterialRequestResponse[];
  contractLines: ProcurementContractLineResponse[];
  receipts: WarehouseReceiptResponse[];
  issues: WarehouseIssueResponse[];
  vendorRatings: VendorRatingResponse[];
}

export interface ProjectBoqRevisionRequest {
  upstreamContractId: number;
  currency: string;
  sourceTenderEstimateRevisionId?: number | null;
  sourceContractAppendixId?: number | null;
  lines: Array<{
    itemCode: string;
    description: string;
    unit: string;
    approvedQuantity: number;
    budgetUnitPrice: number;
  }>;
  rowVersion?: string;
}

export interface MaterialRequestUpsertRequest {
  responsibleSiteUserId: number;
  assignedProcurementUserId: number;
  requiredAt: string;
  note?: string | null;
  lines: Array<{ projectBoqLineId: number; requestedQuantity: number }>;
  rowVersion?: string;
}

export interface ProcurementContractLineRequest {
  contractId: number;
  projectBoqLineId: number;
  procurementOwnerUserId: number;
  quantity: number;
  negotiatedUnitPrice: number;
  rowVersion?: string;
}

export interface VendorRatingUpsertRequest {
  contractId: number;
  qualityScore: number;
  scheduleScore: number;
  costScore: number;
  hseScore: number;
  comments?: string | null;
  rowVersion?: string;
}
