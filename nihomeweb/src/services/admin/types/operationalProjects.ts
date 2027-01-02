import type { ResourceApprovalHistoryItem } from "./procurement";
import type { TaskPriority } from "@/lib/taskPriority";
import type { WorkPackageBoqWorkbook } from "./procurement";
import type { OpportunityStage } from "./opportunities";
import type { QuoteStatus, QuoteMethod, QuoteApprovalStep } from "./quotes";
import type { ContractPhase, ContractStatus } from "./contracts";
import type { MaterialSampleWarning } from "@/services/materialSamplesApi";
import type { DesignReviewStage } from "./designProjects";
import type { PersonIdentity } from "@/lib/people";
import type { VendorResponse } from "./vendors";
import type { MeetingSource } from "../projectMeetingsApi";

export type OperationalProjectStatus = "Planning" | "Active" | "OnHold" | "Completed" | "Cancelled";

export const OPERATIONAL_PROJECT_STATUSES: OperationalProjectStatus[] = [
  "Planning",
  "Active",
  "OnHold",
  "Completed",
  "Cancelled",
];

export type WorkPackageKind = "Project" | "Internal";

export type WorkPackagePurpose =
  | "General"
  | "ProcurementInputPricing"
  | "FinanceCommercialReview"
  | "FinanceTenderReview"
  | "TenderPlanning"
  | "LegalPermitting"
  | "Tax";

export type WorkPackageStatus = "Planned" | "Active" | "Completed" | "Cancelled";

export type WorkTaskStatus =
  "Planned" | "InProgress" | "Completed" | "Verified" | "Cancelled" | "Disabled";

export interface DepartmentWorkTaskResponse {
  id: number;
  meetingSource?: MeetingSource | null;
  workPackageId: number;
  parentTaskId?: number | null;
  hasSubtasks: boolean;
  wbsCode: string;
  title: string;
  description?: string | null;
  departmentRoleGroupId: number;
  departmentCode: string;
  departmentLabelKey: string;
  assigneeUserId: number;
  assigneeName: string;
  approverUserId?: number | null;
  approverName?: string | null;
  kpiDefinitionId?: number | null;
  projectScheduleNodeId?: string | null;
  kpiDefinitionCode?: string | null;
  kpiDefinitionNameKey?: string | null;
  status: WorkTaskStatus;
  progressPercent: number;
  priority: TaskPriority;
  canSetPriority: boolean;
  plannedStart: string;
  plannedEnd: string;
  actualStart?: string | null;
  completedAt?: string | null;
  verifiedAt?: string | null;
  verifiedByUserId?: number | null;
  disabledAt?: string | null;
  restoreUntil?: string | null;
  isDisabledRoot: boolean;
  ccUserIds: number[];
  ccUserNames: string[];
  predecessorTaskIds: number[];
  successorTaskIds: number[];
  blockingPredecessorTaskIds: number[];
  canUpdateProgress: boolean;
  canCancel: boolean;
  canDisable: boolean;
  canRestore: boolean;
  canPermanentlyDelete: boolean;
  canDeleteAttachments: boolean;
  canComplete: boolean;
  canVerify: boolean;
  isOverdue: boolean;
  overdueDays?: number | null;
  rowVersion: string;
  scheduleFrame?: ScheduleFrameResponse | null;
}

export interface DepartmentWorkTaskAttachmentResponse {
  id: number;
  workTaskId: number;
  originalFileName: string;
  fileSize: number;
  createdAt: string;
}

export interface DepartmentWorkPackageResponse {
  id: number;
  code: string;
  kind: WorkPackageKind;
  purpose: WorkPackagePurpose;
  name: string;
  description?: string | null;
  operationalProjectId?: number | null;
  operationalProjectCode?: string | null;
  operationalProjectName?: string | null;
  contractId?: number | null;
  contractNumber?: string | null;
  sourceOpportunityId?: number | null;
  sourceOpportunityName?: string | null;
  sourceQuoteId?: number | null;
  sourceQuoteCode?: string | null;
  sourceQuoteArchived?: boolean;
  sourceQuoteVersion?: number | null;
  sourceTenderId?: number | null;
  sourceTenderCode?: string | null;
  sourceTenderArchived?: boolean;
  departmentRoleGroupId: number;
  departmentCode: string;
  departmentLabelKey: string;
  participantDepartments: {
    id: number;
    code: string;
    labelKey: string;
    canReceiveProjectPackage: boolean;
  }[];
  leadUserId: number;
  leadUserName: string;
  status: WorkPackageStatus;
  plannedStart?: string | null;
  plannedEnd?: string | null;
  completedAt?: string | null;
  progressPercent: number;
  isOverdue: boolean;
  overdueDays?: number | null;
  completionBlockers: string[];
  canManagePackage: boolean;
  canAssignTasks: boolean;
  canReadProject?: boolean | null;
  rowVersion: string;
  tasks: DepartmentWorkTaskResponse[];
  inputPriceOffers: InputPriceOfferResponse[];
  boqWorkbooks: WorkPackageBoqWorkbook[];
  financeReview?: FinanceReviewResponse | null;
  approvalEmails: {
    id: number;
    recordType: string;
    recordId: number;
    toEmail: string;
    ccEmails: string[];
    status: string;
    createdAt: string;
    sentAt: string | null;
  }[];
}

export type BusinessReviewStatus = "Draft" | "Submitted" | "Approved" | "Rejected";

export interface InputPriceLineResponse {
  id: number;
  itemCode: string;
  description: string;
  unit: string;
  quantity: number;
  unitPrice: number;
  vatPercent: number;
  amount: number;
  sortOrder: number;
}

export interface InputPriceOfferResponse {
  id: number;
  workPackageId: number;
  vendorId: number;
  vendorCode: string;
  vendorName: string;
  vendorType: string;
  supplierReference: string;
  currency: string;
  validUntil: string;
  status: BusinessReviewStatus;
  note?: string | null;
  decisionReason?: string | null;
  subtotal: number;
  vatAmount: number;
  grandTotal: number;
  createdByUserId: number;
  lastEditedByUserId: number;
  /** The approver the sender chose; only they may decide. */
  approvalApproverUserId?: number | null;
  approvalApproverName?: string | null;
  /** The current user may approve or reject this submitted record. */
  canDecide?: boolean;
  rowVersion: string;
  lines: InputPriceLineResponse[];
}

export interface FinanceReviewResponse {
  id: number;
  workPackageId: number;
  status: BusinessReviewStatus;
  reviewedQuoteVersion: number | null;
  contractConditionsReviewed: boolean;
  guaranteesReviewed: boolean;
  paymentTermsReviewed: boolean;
  financialDossierReviewed: boolean;
  findings?: string | null;
  decisionReason?: string | null;
  createdByUserId: number;
  lastEditedByUserId: number;
  reviewedByUserId?: number | null;
  reviewedByName?: string | null;
  /** The approver the sender chose; only they may decide. */
  approvalApproverUserId?: number | null;
  approvalApproverName?: string | null;
  /** The current user may approve or reject this submitted record. */
  canDecide?: boolean;
  rowVersion: string;
}

export interface DepartmentWorkPackageListResponse {
  page: number;
  pageSize: number;
  totalCount: number;
  items: DepartmentWorkPackageResponse[];
}

export interface DepartmentWorkPackageOptionsResponse {
  departments: { id: number; code: string; labelKey: string; canReceiveProjectPackage: boolean }[];
  users: {
    userId: number;
    name: string;
    email: string;
    roleGroupId: number;
    canLead: boolean;
    roleCode: string;
    roleName: string;
    roleLabelKey?: string | null;
    departmentLabelKey?: string | null;
    kpiPositionId?: number | null;
  }[];
  kpiDefinitions: { id: number; code: string; nameKey: string; kpiPositionId?: number | null }[];
  vendors: { id: number; code: string; name: string; type: string }[];
}

export interface DepartmentWorkPackageQuery {
  kind?: WorkPackageKind;
  operationalProjectId?: number;
  contractId?: number;
  sourceOpportunityId?: number;
  sourceQuoteId?: number;
  sourceTenderId?: number;
  purpose?: WorkPackagePurpose;
  departmentRoleGroupId?: number;
  status?: WorkPackageStatus;
  search?: string;
  page?: number;
  pageSize?: number;
}

export interface CreateDepartmentWorkPackageRequest {
  kind: WorkPackageKind;
  purpose: WorkPackagePurpose;
  name: string;
  description?: string | null;
  operationalProjectId?: number | null;
  contractId?: number | null;
  sourceOpportunityId?: number | null;
  sourceQuoteId?: number | null;
  sourceTenderId?: number | null;
  departmentRoleGroupId: number;
  participantDepartmentRoleGroupIds: number[];
  leadUserId: number;
  plannedStart?: string | null;
  plannedEnd?: string | null;
}

export interface UpsertInputPriceOfferRequest {
  vendorId: number;
  supplierReference: string;
  currency: string;
  validUntil: string;
  note?: string | null;
  rowVersion?: string | null;
  lines: Array<{
    itemCode: string;
    description: string;
    unit: string;
    quantity: number;
    unitPrice: number;
    vatPercent: number;
    sortOrder: number;
  }>;
}

export interface UpsertFinanceReviewRequest {
  contractConditionsReviewed: boolean;
  guaranteesReviewed: boolean;
  paymentTermsReviewed: boolean;
  financialDossierReviewed: boolean;
  findings?: string | null;
  rowVersion?: string | null;
}

export interface UpdateDepartmentWorkPackageRequest {
  name: string;
  description?: string | null;
  contractId?: number | null;
  /** The new assigner; omitted keeps the current one. */
  leadUserId?: number;
  status: WorkPackageStatus;
  plannedStart?: string | null;
  plannedEnd?: string | null;
  rowVersion: string;
}

export interface UpsertDepartmentWorkTaskRequest {
  parentTaskId?: number | null;
  wbsCode: string;
  title: string;
  description?: string | null;
  departmentRoleGroupId?: number | null;
  assigneeUserId: number;
  approverUserId?: number | null;
  kpiDefinitionId?: number | null;
  projectScheduleNodeId?: string | null;
  priority: TaskPriority;
  /** Needed when an edit moves the level. */
  priorityReason?: string;
  plannedStart: string;
  plannedEnd: string;
  ccUserIds: number[];
  predecessorTaskIds: number[];
  rowVersion?: string;
  /** Why the task may end after its master-schedule item. */
  scheduleOverrunReason?: string;
}

export type DeletionImpactAction = "Delete" | "Unlink" | "Block";

export interface DeletionImpactLinkResponse {
  label: string;
  url: string;
}

export interface DeletionImpactItemResponse {
  key: string;
  action: DeletionImpactAction;
  count: number;
  examples: string[];
  resolutionLinks?: DeletionImpactLinkResponse[];
  resolutionUrl?: string | null;
}

export interface DeletionImpactResponse {
  rowVersion?: string | null;
  resourceType: string;
  resourceId: number;
  resourceLabel: string;
  requiredConfirmation: string;
  planToken: string;
  canDelete: boolean;
  totalAffected: number;
  items: DeletionImpactItemResponse[];
}

export interface ConfirmDeletionRequest {
  planToken: string;
  confirmation: string;
  rowVersion?: string;
}

export type HardDeleteOperationStatus =
  | "Preparing"
  | "Ready"
  | "Processing"
  | "Completed"
  | "ManualActionRequired"
  | "Failed"
  | "Cancelled";

export interface HardDeleteOperationResult {
  operationId: string;
  status: HardDeleteOperationStatus;
  isComplete: boolean;
  requiresManualAction: boolean;
  errorCode?: string | null;
  errorMessage?: string | null;
}

export interface OperationalProjectListItemResponse {
  id: number;
  code: string;
  name: string;
  customerId: number;
  customerName: string;
  customerArchived?: boolean;
  projectManagerUserId?: number | null;
  projectManagerName?: string | null;
  status: OperationalProjectStatus;
  startDate?: string | null;
  endDate?: string | null;
  siteAddress?: string | null;
  constructionKind?: ProjectConstructionKind | null;
  businessSectorCode?: string | null;
  siteAreaM2?: number | null;
  opportunityCount: number;
  quoteCount: number;
  contractCount: number;
  updatedAt: string;
}

export interface OperationalProjectResponse extends OperationalProjectListItemResponse {
  /** The sector's name in the user's language (also for one switched off). */
  businessSectorName?: string | null;
  designProjects: Array<{
    id: number;
    projectCode: string;
    name: string;
    contractId?: number | null;
    status: string;
  }>;
  note?: string | null;
  designProjectId?: number | null;
  designProjectCode?: string | null;
  rowVersion: string;
  createdAt: string;
  /** A contract is signed (gate 3), so the project code can no longer change. */
  codeLocked: boolean;
  /** The start or end date comes from the signed sale contracts, so the form shows it read-only. */
  startFromContracts: boolean;
  endFromContracts: boolean;
  /** Every category folder of the project's Drive tree exists; null while Drive is off. */
  driveFoldersReady?: boolean | null;
  /** Set by the detail read; false when the server would refuse the action. */
  canManage?: boolean | null;
  canAssignWork?: boolean | null;
  driveFoldersDeleted?: boolean | null;
  latestCodeChange?: {
    id: number;
    oldCode: string;
    newCode: string;
    reason: string;
    status: "Pending" | "Processing" | "Succeeded" | "Failed" | "NotRequired";
    attemptCount: number;
    error?: string | null;
    changedAt: string;
    renamedAt?: string | null;
  } | null;
  contractSummary: {
    activeContractCount: number;
    upstreamContractCount: number;
    upstreamCurrentValue: number;
    downstreamContractCount: number;
    downstreamCurrentValue: number;
    scheduledPaymentAmount: number;
    paidPaymentAmount: number;
    paymentProgressPercent: number;
  };
  opportunities: Array<{
    id: number;
    name: string;
    stage: OpportunityStage;
    estimatedValue: number;
    currency: string;
    winProbability: number;
    expectedCloseDate?: string | null;
    customerName?: string | null;
    ownerName?: string | null;
    lostReasonCode?: string | null;
  }>;
  quotes: Array<{
    id: number;
    code: string;
    status: QuoteStatus;
    method: QuoteMethod;
    version: number;
    areaSqm?: number | null;
    unitPricePerSqm?: number | null;
    packageDescription?: string | null;
    subtotal: number;
    discountPercent: number;
    vatPercent: number;
    grandTotal: number;
    currency: string;
    validUntil: string | null;
    isExpired: boolean;
    note?: string | null;
    customerName?: string | null;
    ownerName?: string | null;
    submittedAt?: string | null;
    approvedAt?: string | null;
    sentAt?: string | null;
    createdAt: string;
    items: Array<{
      id: number;
      itemCode?: string | null;
      name: string;
      unit: string;
      quantity: number;
      unitPrice: number;
      amount: number;
      sheetName?: string | null;
      priceMissing?: boolean;
    }>;
  }>;
  contracts: Array<{
    id: number;
    contractNumber: string;
    direction: ContractDirection;
    type: ContractType;
    vendorId?: number | null;
    vendorCode?: string | null;
    vendorName?: string | null;
    status: ContractStatus;
    value: number;
    currency: string;
    approvedVoTotal: number;
    currentValue: number;
    paymentMilestoneCount: number;
    paidMilestoneCount: number;
    scheduledPaymentAmount: number;
    paidPaymentAmount: number;
    paymentProgressPercent: number;
    signedDate?: string | null;
    startDate?: string | null;
    endDate?: string | null;
    scopeOfWork?: string | null;
    note?: string | null;
    customerName?: string | null;
    ownerName?: string | null;
    createdAt: string;
  }>;
}

export interface ProjectScheduleItemResponse {
  nodeId: string;
  parentNodeId?: string | null;
  wbsCode: string;
  title: string;
  plannedStart: string;
  plannedEnd: string;
  sortOrder: number;
  isMilestone?: boolean;
  baselineStart?: string | null;
  baselineEnd?: string | null;
  predecessors?: ProjectScheduleLink[];
}

/** A link from another item of the same revision, as in MS Project. */
export interface ProjectScheduleLink {
  predecessorNodeId: string;
  type: "FS" | "SS" | "FF" | "SF";
  lagDays: number;
}

/** An MS Project XML file read into draft rows; nothing is saved until the draft is saved. */
export interface ProjectScheduleImportResponse {
  sourceName: string;
  items: ProjectScheduleItemResponse[];
  /** What the import adjusted: translated from `scheduleUx.import.warning.{code}`. */
  warnings: { code: string; wbs: string; value?: string | null }[];
}

export type ScheduleOverrunState =
  "Inside" | "OverrunExplained" | "OverrunUnexplained" | "OutsideFrame";

/** Where an open task sits against its master-schedule item. */
export interface ScheduleFrameResponse {
  wbsCode: string;
  itemStart: string;
  itemEnd: string;
  startsBeforeItem: boolean;
  overrunState: ScheduleOverrunState;
  daysOver: number;
  lastReason?: string | null;
}

export interface ScheduleOverrunResponse {
  id: number;
  wbsCode: string;
  revisionVersion: number;
  itemEnd: string;
  previousTaskEnd?: string | null;
  taskEnd: string;
  daysOver: number;
  reason: string;
  recordedByName: string;
  recordedAt: string;
}

export interface ScheduleFrameWarning {
  source: "WorkTask" | "DesignTask" | "ConstructionTask";
  taskId: number;
  /** Code and name of the task, as one label. */
  reference: string;
  wbsCode: string;
  taskStart: string;
  taskEnd: string;
  itemStart: string;
  itemEnd: string;
  startsBeforeItem: boolean;
  endsAfterItem: boolean;
}

export interface ProjectScheduleRevisionResponse {
  id: number;
  version: number;
  status: "Draft" | "PendingApproval" | "Published" | "Rejected";
  changeReason?: string | null;
  approverUserId?: number | null;
  approverName?: string | null;
  submittedAt?: string | null;
  reviewedAt?: string | null;
  reviewedByUserId?: number | null;
  reviewComment?: string | null;
  publishedAt?: string | null;
  rowVersion: string;
  items: ProjectScheduleItemResponse[];
  /** Items outside the contract frame; a warning only. */
  frameWarnings?: Array<{ wbsCode: string; title: string; daysEarly: number; daysLate: number }>;
  /** Open tasks outside their item; null when an older published version has no record. */
  linkedTaskWarnings?: ScheduleFrameWarning[] | null;
}

export interface ProjectScheduleResponse {
  operationalProjectId: number;
  hasSignedUpstreamContract: boolean;
  contractStart?: string | null;
  contractEnd?: string | null;
  publishedRevisionId?: number | null;
  approverOptions: Array<{
    userId: number;
    name: string;
    email?: string | null;
    roleLabelKey?: string | null;
    roleName?: string | null;
    departmentId?: number | null;
    departmentLabelKey?: string | null;
  }>;
  revisions: ProjectScheduleRevisionResponse[];
}

export type ProjectScheduleProgressStatus =
  "NotPublished" | "NoData" | "Early" | "OnTrack" | "Delayed";
export type ProjectScheduleProgressRowStatus = "Unlinked" | "Early" | "OnTrack" | "Delayed";

export interface ProjectScheduleProgressRowResponse {
  nodeId: string;
  wbsCode: string;
  title: string;
  plannedStart: string;
  plannedEnd: string;
  planPercent: number;
  actualPercent?: number | null;
  delayPercent?: number | null;
  status: ProjectScheduleProgressRowStatus;
  subPlanKeys: string[];
  linkedCount: number;
  overrunCount: number;
}

export interface ProjectScheduleProgressResponse {
  asOfDate: string;
  revisionVersion: number;
  thresholdPercent: number;
  leafCount: number;
  linkedLeafCount: number;
  uncountedWorkCount: number;
  planPercent?: number | null;
  actualPercent?: number | null;
  delayPercent?: number | null;
  status: ProjectScheduleProgressStatus;
  quantity: {
    state: "Hidden" | "NoApprovedBoq" | "NoData" | "Ready";
    percent?: number | null;
    unmatchedCodeCount: number;
  };
  contract: {
    projectEndDate?: string | null;
    scheduleEndDate: string;
    daysDifference?: number | null;
  };
  rows: ProjectScheduleProgressRowResponse[];
  subPlans: {
    key: string;
    kind: "Design" | "Construction" | "Department";
    departmentLabelKey: string | null;
    linkedCount: number;
    actualPercent: number | null;
    uncountedCount: number;
    overdueCount: number;
    unlinkedOpenCount: number;
  }[];
  overrunTaskCount: number;
  needsActionCount: number;
}

export interface ProjectScheduleLinkedWorkResponse {
  source: "WorkPackage" | "Design" | "Construction";
  id: number;
  title: string;
  ownerName?: string | null;
  progressPercent: number;
  status: string;
  href: string;
  plannedStart?: string | null;
  plannedEnd?: string | null;
  parentId?: number | null;
  scheduleFrame?: ScheduleFrameResponse | null;
}

export interface SaveProjectScheduleItemRequest {
  nodeId?: string | null;
  parentNodeId?: string | null;
  wbsCode: string;
  title: string;
  plannedStart: string;
  plannedEnd: string;
  sortOrder: number;
  isMilestone?: boolean;
  baselineStart?: string | null;
  baselineEnd?: string | null;
  predecessors?: ProjectScheduleLink[];
}

export interface SaveProjectScheduleRevisionRequest {
  changeReason: string;
  items: SaveProjectScheduleItemRequest[];
  /** Concurrency token of the revision being edited; a stale value is rejected with 409. */
  rowVersion?: string | null;
}

export type ConstructionWorkflowStatus = "Draft" | "PendingCmReview" | "CmApproved" | "CmRejected";

export type ConstructionResourceType = "Material" | "Equipment" | "Labour";

export type ConstructionQsDirection = "Upstream" | "Downstream";

export type ConstructionQsAdjustmentKind = "Original" | "SupersedingCorrection" | "Reversal";

export type ConstructionQsRecordState = "Active" | "Superseded" | "Reversed";

export interface ConstructionProcurementResponse {
  id: number;
  operationalProjectId: number;
  code: string;
  type: "Equipment" | "Labour";
  wbsCode: string;
  needByDate: string;
  quantity: number;
  unit: string;
  reason: string;
  contractId: number | null;
  contractNumber: string | null;
  contractValid: boolean;
  suppliedAt: string | null;
  suppliedByUserId: number | null;
  supplyDocumentId: number | null;
  rowVersion: string;
  history: {
    id: number;
    previousContractId: number | null;
    contractId: number;
    supplyDocumentId: number | null;
    actorUserId: number;
    createdAt: string;
  }[];
}

export interface ResourceRequestRecordInfo {
  createdAt: string;
  createdByName: string | null;
  submittedAt: string | null;
  submittedByName: string | null;
  cmReviewedAt: string | null;
  cmReviewedByName: string | null;
  suppliedByName: string | null;
  responsibleSiteUserName: string | null;
  assignedProcurementUserName: string | null;
  boqLine: string | null;
}

export interface ConstructionResourceLine {
  id: number;
  projectBoqLineId?: number | null;
  quantity: number;
  unit: string;
  location?: string | null;
  note?: string | null;
  sortOrder: number;
  itemCode?: string | null;
  description?: string | null;
}

export interface ConstructionResourceRequestResponse {
  record?: ResourceRequestRecordInfo | null;
  archivedAt?: string | null;
  archivedByUserId?: number | null;
  archiveReason?: string | null;
  restoreUntil?: string | null;
  waitingForVariation: boolean;
  waitingSourceCode: string | null;
  id: number;
  code: string;
  type: ConstructionResourceType;
  wbsCode: string;
  projectScheduleNodeId?: string | null;
  needByDate: string;
  lines: ConstructionResourceLine[];
  plannedStart?: string | null;
  plannedEnd?: string | null;
  reason: string;
  responsibleSiteUserId?: number | null;
  assignedProcurementUserId?: number | null;
  status:
    | ConstructionWorkflowStatus
    | "PendingResourceSiteCheck"
    | "PendingResourceApproval"
    | "ResourceReturned"
    | "ResourceApproved"
    | "MaterialRequestSubmitted";
  approvalSteps?: QuoteApprovalStep[];
  approvalHistory?: ResourceApprovalHistoryItem[];
  canSiteCheck?: boolean;
  canReturnFromSiteCheck?: boolean;
  canWithdrawFromApproval?: boolean;
  submittedAmount?: number | null;
  approvalLimit?: number | null;
  submittedWithoutPrice?: boolean;
  createdByUserId: number;
  lastEditedByUserId: number;
  cmDecisionReason?: string | null;
  handoffEntityType?: string | null;
  handoffEntityId?: number | null;
  handoffStatus: "NotReady" | "ReadyForProcurementAndFinance" | "MaterialRequestCreated";
  procurementContractId?: number | null;
  suppliedAt?: string | null;
  suppliedByUserId?: number | null;
  supplyDocumentId?: number | null;
  boqUsageLevel?: BoqUsageLevel | null;
  materialSampleWarnings?: MaterialSampleWarning[] | null;
  rowVersion: string;
}

export type BoqUsageLevel = "Normal" | "Yellow" | "Orange" | "Red";

export interface ConstructionResourceRequestListResponse {
  items: ConstructionResourceRequestResponse[];
}

export interface ConstructionResourceReferenceDataResponse {
  boqLines: Array<{
    id: number;
    itemCode: string;
    description: string;
    unit: string;
    approvedQuantity: number;
    remainingQuantity: number;
    issuedQuantity: number;
    brand?: string | null;
    isMaterial?: boolean | null;
  }>;
  siteUsers: Array<{
    userId: number;
    userName: string;
    roleCode: string;
    roleName: string;
    roleLabelKey?: string | null;
    departmentId?: number | null;
    departmentLabelKey?: string | null;
  }>;
  procurementUsers: Array<{
    userId: number;
    userName: string;
    roleCode: string;
    roleName: string;
    roleLabelKey?: string | null;
    departmentId?: number | null;
    departmentLabelKey?: string | null;
  }>;
}

export interface CreateConstructionResourceRequest {
  type: ConstructionResourceType;
  projectScheduleNodeId?: string | null;
  wbsCode: string;
  needByDate: string;
  lines: Array<Omit<ConstructionResourceLine, "id"> & { id?: number }>;
  reason: string;
  responsibleSiteUserId?: number | null;
  assignedProcurementUserId?: number | null;
}

export interface UpdateConstructionResourceRequest extends CreateConstructionResourceRequest {
  rowVersion: string;
}

export interface QaQcTemplateResponse {
  id: number;
  code: string;
  nameVi: string;
  name: string;
  nameZh: string;
  nameJa: string;
  version: number;
  schemaJson: string;
  isPublished: boolean;
  rowVersion: string;
}

export type RequiredQaQcTemplateAction = "approve" | "require" | "not-applicable" | "remove";

export interface RequiredQaQcTemplateResponse {
  id: number;
  qaQcTemplateId: number;
  code: string;
  version: number;
  nameVi: string;
  name: string;
  nameZh: string;
  nameJa: string;
  selectedByName?: string | null;
  selectedAt: string;
  approvedByName?: string | null;
  approvedAt?: string | null;
  notApplicableReason?: string | null;
  notApplicableRequestedByName?: string | null;
  notApplicableRequestedAt?: string | null;
  notApplicableApprovedByName?: string | null;
  notApplicableApprovedAt?: string | null;
  hasApprovedDossier: boolean;
  rowVersion: string;
}

export interface QaQcDossierResponse {
  archivedAt?: string | null;
  archivedByUserId?: number | null;
  archiveReason?: string | null;
  restoreUntil?: string | null;
  id: number;
  code: string;
  templateId: number;
  templateVersion: number;
  templateSnapshotJson: string;
  ifcReleaseId?: number | null;
  checklistResultsJson: string;
  projectScheduleNodeId?: string | null;
  wbsCode: string;
  title: string;
  evidenceDocumentIds: number[];
  evidence: QaQcEvidence[];
  status: QaQcDossierStatus;
  createdByUserId: number;
  lastEditedByUserId: number;
  cmDecisionReason?: string | null;
  ownerInvitedDate?: string | null;
  reviews: QaQcReviewResponse[];
  rowVersion: string;
}
export type QaQcDossierStatus =
  | "Draft"
  | "PendingSiteCheck"
  | "PendingCm"
  | "InternallyAccepted"
  | "PendingOwner"
  | "OwnerAccepted";
export type QaQcReviewAction =
  | "Submitted"
  | "SiteChecked"
  | "SiteReturned"
  | "CmApproved"
  | "CmReturned"
  | "OwnerInvited"
  | "OwnerAccepted"
  | "OwnerRejected";
export interface QaQcReviewResponse {
  id: number;
  action: QaQcReviewAction;
  actorUserId: number;
  actorName: string;
  at: string;
  eventDate?: string | null;
  comment?: string | null;
  signedDocumentId?: number | null;
}
export interface QaQcOwnerResultRequest {
  accepted: boolean;
  resultDate: string;
  comment?: string;
  signedDocumentId?: number | null;
}

export type QaQcEvidenceType =
  | "General"
  | "AcceptanceRecord"
  | "Sample"
  | "LaboratoryResult"
  | "MaterialCertificate"
  | "SiteDiary";

export interface QaQcEvidence {
  projectDocumentId: number;
  evidenceType: QaQcEvidenceType;
}

export interface CreateQaQcDossierRequest {
  templateId: number;
  projectScheduleNodeId?: string | null;
  wbsCode: string;
  title: string;
  ifcReleaseId?: number | null;
  checklistResultsJson: string;
  evidenceDocumentIds?: number[];
  evidence?: QaQcEvidence[];
}

export interface UpdateQaQcDossierRequest extends CreateQaQcDossierRequest {
  rowVersion: string;
}

export interface ConstructionQsBatchResponse {
  archivedAt?: string | null;
  archivedByUserId?: number | null;
  archiveReason?: string | null;
  restoreUntil?: string | null;
  id: number;
  code: string;
  direction: ConstructionQsDirection;
  contractId: number;
  projectScheduleNodeId?: string | null;
  wbsCode: string;
  periodFrom: string;
  periodTo: string;
  projectBoqRevisionId?: number | null;
  contractAppendixId?: number | null;
  contractPaymentMilestoneId?: number | null;
  certifiedAmount: number;
  description: string;
  supersedesBatchId?: number | null;
  reversesBatchId?: number | null;
  adjustmentKind: ConstructionQsAdjustmentKind;
  recordState: ConstructionQsRecordState;
  lines: ConstructionQsBatchLineResponse[];
  /** False when no contract BOQ has lines to check against; null when the rule does not apply. */
  boqCheckAvailable?: boolean | null;
  /** A downstream batch past its purchase contract and approved appendices: a warning, not a block. */
  contractExcess?: {
    amount: number;
    currency: string;
    lines: Array<{ itemCode: string; unit: string; quantity: number; amount: number }>;
    /** The settlement value is the ceiling: no appendix can raise it. */
    settled: boolean;
  } | null;
  evidenceDocumentIds: number[];
  status: ConstructionWorkflowStatus | "PendingQsPmApproval";
  approvalHistory?: ResourceApprovalHistoryItem[];
  currentApproverName?: string | null;
  canDecide?: boolean;
  canWithdraw?: boolean;
  canTakeOver?: boolean;
  needsResubmission?: boolean;
  legacyApproval?: boolean;
  useBlock?: string | null;
  ownerDispatchRecorded?: boolean;
  createdByUserId: number;
  lastEditedByUserId: number;
  cmDecisionReason?: string | null;
  rowVersion: string;
}

export interface CreateConstructionQsBatchRequest {
  direction: ConstructionQsDirection;
  contractId: number;
  projectScheduleNodeId?: string | null;
  wbsCode: string;
  periodFrom: string;
  periodTo: string;
  projectBoqRevisionId?: number | null;
  contractAppendixId?: number | null;
  contractPaymentMilestoneId?: number | null;
  certifiedAmount: number;
  description: string;
  supersedesBatchId?: number | null;
  reversesBatchId?: number | null;
  lines: ConstructionQsBatchLineRequest[];
  evidenceDocumentIds: number[];
}

export interface UpdateConstructionQsBatchRequest extends CreateConstructionQsBatchRequest {
  rowVersion: string;
}

export interface ConstructionQsBatchLineRequest {
  itemCode: string;
  description: string;
  unit: string;
  quantity: number;
  unitPrice: number;
}

export interface ConstructionQsBatchLineResponse extends ConstructionQsBatchLineRequest {
  id: number;
  amount: number;
  sortOrder: number;
  /** Upstream quantity over the BOQ and confirmed VOs: `quantity` is billable, this waits for a VO. */
  pendingVoQuantity: number;
}

export interface ConstructionQsReferenceDataResponse {
  contracts: Array<{
    id: number;
    contractNumber: string;
    direction: ConstructionQsDirection;
    status: string;
    paymentMilestones: Array<{
      id: number;
      order: number;
      name: string;
      amount: number;
      status: string;
    }>;
    approvedAppendices: Array<{ id: number; voNumber: number; title: string }>;
    currency: string;
  }>;
  approvedBoqRevisions: Array<{ id: number; revisionNumber: number; currency: string }>;
}

export interface ConstructionPreparationResponse {
  id: number;
  operationalProjectId: number;
  version: number;
  status: "Draft" | "Published" | "ReadyToStart" | "InConstruction" | "Superseded";
  wbsBaselineReference: string;
  scheduleBaselineReference: string;
  sCurveBaselineReference: string;
  bchOrganizationReference: string;
  resourcePlanReference: string;
  budgetBaselineReference: string;
  wbsBaselineDocumentId?: number | null;
  scheduleBaselineDocumentId?: number | null;
  sCurveBaselineDocumentId?: number | null;
  bchOrganizationDocumentId?: number | null;
  resourcePlanDocumentId?: number | null;
  budgetBaselineDocumentId?: number | null;
  budgetBaselineLocked: boolean;
  siteHandoverRequired: boolean;
  siteHandoverComplete: boolean;
  methodStatementRequired: boolean;
  methodStatementApproved: boolean;
  hsePlanRequired: boolean;
  hsePlanApproved: boolean;
  siteHandoverDocumentId?: number | null;
  methodStatementDocumentId?: number | null;
  hsePlanDocumentId?: number | null;
  qualityPlanDocumentId?: number | null;
  missingConditions: string[];
  readinessSnapshotJson?: string | null;
  rowVersion: string;
  blockingPermits: ConstructionBlockingPermit[];
}

/** A permit that stops construction start. */
export interface ConstructionBlockingPermit {
  id: number;
  permitTypeCode: string;
  status: string;
  expiresAt: string | null;
  reason: "NotIssued" | "Expired";
  exemptionPending: boolean;
}

export interface ConstructionReadinessResponse {
  isReady: boolean;
  isStarted: boolean;
  blockers: Array<{ code: string; message: string }>;
  evaluatedAt: string;
  rowVersion?: string;
}

export interface UpdateConstructionPreparationRequest {
  wbsBaselineReference: string;
  scheduleBaselineReference: string;
  sCurveBaselineReference: string;
  bchOrganizationReference: string;
  resourcePlanReference: string;
  budgetBaselineReference: string;
  wbsBaselineDocumentId?: number | null;
  scheduleBaselineDocumentId?: number | null;
  sCurveBaselineDocumentId?: number | null;
  bchOrganizationDocumentId?: number | null;
  resourcePlanDocumentId?: number | null;
  budgetBaselineDocumentId?: number | null;
  budgetBaselineLocked: boolean;
  siteHandoverRequired: boolean;
  siteHandoverComplete: boolean;
  methodStatementRequired: boolean;
  methodStatementApproved: boolean;
  hsePlanRequired: boolean;
  hsePlanApproved: boolean;
  siteHandoverDocumentId?: number | null;
  methodStatementDocumentId?: number | null;
  hsePlanDocumentId?: number | null;
  qualityPlanDocumentId?: number | null;
  rowVersion?: string;
}

export interface CreateQaQcTemplateRequest {
  code: string;
  nameVi: string;
  name: string;
  nameZh: string;
  nameJa: string;
  schemaJson: string;
}

export interface OperationalProjectTimelineItem {
  id: number;
  contractId: number;
  contractNumber: string;
  currency: string;
  order: number;
  name: string;
  percentValue: number;
  amount: number;
  plannedDate?: string | null;
  actualDate?: string | null;
  status: PaymentMilestoneStatus;
  source: "ContractPaymentMilestone";
  note?: string | null;
  updatedAt: string;
}

export type KpiTargetDirection = "HigherIsBetter" | "LowerIsBetter";

export type KpiPeriodStatus = "Open" | "Locked";

export type KpiScoreStatus =
  "Available" | "MissingData" | "MissingConfiguration" | "DataError" | "SourceUnavailable";

export type KpiMetricUnit = "Percent" | "Hours" | "Days" | "Money" | "Count" | "Points";

/** Number fields are null while blank, so the server can refuse them by name. */
export type UpdateKpiSettingsRequest = {
  [Key in keyof KpiSettingsResponse]: KpiSettingsResponse[Key] extends number
    ? number | null
    : KpiSettingsResponse[Key];
};

export interface KpiDefinitionResponse {
  id: number;
  code: string;
  nameKey: string;
  names: Record<string, string>;
  sortOrder: number;
  sourceModule: string;
  metricCode: string;
  unit: KpiMetricUnit;
  hasSource: boolean;
  weight: number;
  targetValue?: number | null;
  zeroScoreValue?: number | null;
  minimumAcceptableScore?: number | null;
  targetDirection: KpiTargetDirection;
  version: number;
  isActive: boolean;
  rowVersion: string;
}

export interface KpiSettingsResponse {
  quantitativeSharePercent: number;
  scoreFloor: number;
  scoreCap: number;
  lockDayOfMonth: number;
  autoCalculationEnabled: boolean;
  requireQuantitativeData: boolean;
  internalRevisionReasonCodes: string[];
  paymentRunCutoffDay: number;
  paymentRunPayDay: number;
  paymentRunCutoffHour: number;
  complaintDays: number;
  rowVersion: string;
}

export interface KpiPositionResponse {
  id: number;
  code: string;
  nameKey: string;
  names: Record<string, string>;
  sortOrder: number;
  isActive: boolean;
  quantitativeSharePercent?: number | null;
  roleCodes: string[];
  indicators: KpiDefinitionResponse[];
  rowVersion: string;
}

export interface KpiManagerCriterionResponse {
  id: number;
  code: string;
  nameKey: string;
  names: Record<string, string>;
  weight: number;
  sortOrder: number;
  isActive: boolean;
  rowVersion: string;
}

export interface KpiOptionResponse {
  code: string;
  name: string;
  labelKey?: string | null;
}

export interface KpiMetricResponse {
  code: string;
  unit: KpiMetricUnit;
  sourceModule: string;
}

export interface SaveKpiCatalogueItemRequest {
  kind: "Position" | "Indicator" | "Criterion";
  /** Missing for a new item. */
  id?: number;
  positionId?: number;
  metricCode?: string | null;
  sortOrder: number;
  /** Vietnamese only; the other languages are translated in Content translations. */
  names: Record<string, string>;
  /** Existing items: the version the form was opened with. */
  rowVersion?: string;
}

export interface KpiConfigurationResponse {
  settings: KpiSettingsResponse;
  positions: KpiPositionResponse[];
  criteria: KpiManagerCriterionResponse[];
  roles: KpiOptionResponse[];
  metrics: KpiMetricResponse[];
  revisionReasons: KpiOptionResponse[];
}

export interface UpdateKpiPositionRequest {
  isActive: boolean;
  quantitativeSharePercent?: number | null;
  roleCodes: string[];
  indicators: {
    id: number;
    weight: number | null;
    targetValue?: number | null;
    zeroScoreValue?: number | null;
    minimumAcceptableScore?: number | null;
    targetDirection: KpiTargetDirection;
    isActive: boolean;
    rowVersion: string;
  }[];
  rowVersion: string;
}

export interface KpiUserOptionResponse {
  roleCode: string;
  roleName: string;
  roleLabelKey?: string | null;
  departmentId?: number | null;
  departmentLabelKey?: string | null;
  userId: number;
  userName: string;
  positionCode: string;
  positionNameKey: string;
}

export interface KpiScoreResponse {
  id: number;
  definitionId: number;
  code: string;
  nameKey: string;
  /** Name by language as it read when the month was locked; null while the month is open. */
  names?: Record<string, string> | null;
  sourceModule: string;
  unit: KpiMetricUnit;
  aggregation: "Rate" | "Average" | "Sum";
  weight: number;
  effectiveWeight?: number | null;
  targetValue?: number | null;
  zeroScoreValue?: number | null;
  targetDirection: KpiTargetDirection;
  minimumAcceptableScore?: number | null;
  rawValue?: number | null;
  numerator?: number | null;
  denominator?: number | null;
  score?: number | null;
  weightedScore?: number | null;
  status: KpiScoreStatus;
  evidenceJson: string;
  definitionVersion: number;
  calculatedAt: string;
}

export interface KpiCriterionScoreResponse {
  code: string;
  nameKey: string;
  weight: number;
  score: number;
}

export interface KpiManagerReviewResponse {
  reviewerUserId: number;
  reviewerName: string;
  score: number;
  comment?: string | null;
  reviewedAt: string;
  criteria: KpiCriterionScoreResponse[];
  rowVersion: string;
}

export interface KpiDashboardResponse {
  periodId: number;
  year: number;
  month: number;
  timeZoneId: string;
  periodStatus: KpiPeriodStatus;
  periodRowVersion: string;
  lockedAt?: string | null;
  lockedByName?: string | null;
  lockNote?: string | null;
  userId: number;
  userName: string;
  roleCode: string;
  positionCode?: string | null;
  positionNameKey?: string | null;
  quantitativeScore?: number | null;
  managerScore?: number | null;
  quantitativeSharePercent: number;
  totalScore?: number | null;
  availableWeight: number;
  lastCalculatedAt?: string | null;
  openableScheduleProjectIds?: number[];
  scores: KpiScoreResponse[];
  managerReview?: KpiManagerReviewResponse | null;
  criteria: KpiManagerCriterionResponse[];
  canReview: boolean;
  lockBlockers: string[];
  exclusions: KpiExclusionResponse[];
  complaints: KpiComplaintResponse[];
  exclusionReasons: KpiOptionResponse[];
  canRequestExclusion: boolean;
  canComplain: boolean;
  complaintDeadline: string;
  canResolveComplaints: boolean;
  workTasks: { onTime: number; overdue: number; open: number };
}

export type KpiAppealStatus = "Open" | "Approved" | "Rejected" | "Resolved";

export interface KpiExclusionResponse {
  id: number;
  indicatorCode: string;
  indicatorNameKey: string;
  recordType: string;
  recordId: number;
  recordCode: string;
  recordName: string;
  reasonCode: string;
  note: string;
  status: KpiAppealStatus;
  requestedByName: string;
  requestedAt: string;
  decidedByName?: string | null;
  decidedAt?: string | null;
  decisionNote?: string | null;
  canDecide: boolean;
}

/** One exclusion request with only what its decider needs, opened from its notification. */
export interface KpiExclusionDecisionResponse {
  exclusion: KpiExclusionResponse;
  userId: number;
  userName: string;
  year: number;
  month: number;
}

export interface KpiComplaintResponse {
  id: number;
  content: string;
  status: KpiAppealStatus;
  createdAt: string;
  resolvedByName?: string | null;
  resolvedAt?: string | null;
  resolution?: string | null;
}

export type KpiLockReadinessStatus = "Locked" | "Ready" | "Blocked";

export interface KpiLockReadinessRow {
  userId: number;
  userName: string;
  positionCode: string;
  positionNameKey: string;
  status: KpiLockReadinessStatus;
  blockers: string[];
  totalScore?: number | null;
}

export interface KpiLockReadinessResponse {
  year: number;
  month: number;
  lockDeadline: string;
  rows: KpiLockReadinessRow[];
}

export interface KpiCalculateAllResponse {
  calculatedCount: number;
  lockedCount: number;
  failed: { userId: number; userName: string; code: string }[];
}

export interface KpiLockAllResponse {
  lockedCount: number;
  alreadyLockedCount: number;
  blocked: KpiLockReadinessRow[];
}

export interface OperationalProjectListResponse {
  total: number;
  page: number;
  pageSize: number;
  items: OperationalProjectListItemResponse[];
}

export interface OperationalProjectListParams {
  projectId?: number;
  customerId?: number;
  projectManagerUserId?: number;
  status?: OperationalProjectStatus;
  search?: string;
  page?: number;
  pageSize?: number;
}

export type HseViolationStatus =
  "Draft" | "Reported" | "Confirmed" | "Remediated" | "Closed" | "Rejected" | "Cancelled";

export type HseViolationSeverity = "Low" | "Medium" | "High" | "Critical";

export type HseRecordType = "Violation" | "Incident";
export type HseIncidentKind =
  "Fatality" | "SeriousInjury" | "MachineryIncident" | "StructureIncident" | "FireExplosion";
export type HseIncidentDuty =
  | "LabourDeclaration"
  | "MachineryDeclaration"
  | "StructureDeclaration"
  | "StructureWrittenReport"
  | "InvestigationMinutes";

export interface HseIncidentDeclaration {
  duty: HseIncidentDuty;
  declaredBy?: string | null;
  receivingAgency?: string | null;
  declaredAt?: string | null;
  exemptionReason?: string | null;
  createdByName: string;
  createdAt: string;
}

export interface RecordHseDeclarationRequest {
  duty: HseIncidentDuty;
  declaredBy?: string | null;
  receivingAgency?: string | null;
  declaredAt?: string | null;
  exemptionReason?: string | null;
}

export interface HseViolationEventResponse {
  id: number;
  type: "Created" | "Transition" | "Correction" | "Declaration";
  fromStatus?: HseViolationStatus | null;
  toStatus: HseViolationStatus;
  reason?: string | null;
  createdByUserId: number;
  createdByName?: string | null;
  createdAt: string;
}

export interface HseViolationResponse {
  archivedAt?: string | null;
  archivedByUserId?: number | null;
  archiveReason?: string | null;
  restoreUntil?: string | null;
  id: number;
  operationalProjectId: number;
  operationalProjectCode: string;
  operationalProjectName: string;
  code: string;
  offlineClientId: string;
  occurredAt: string;
  location: string;
  category: string;
  severity: HseViolationSeverity;
  recordType: HseRecordType;
  incidentKinds: HseIncidentKind[];
  seriouslyInjuredCount?: number | null;
  incidentCause?: string | null;
  alertSentAt?: string | null;
  alertRecipientCount: number;
  alertFailedCount: number;
  requiredDuties: HseIncidentDuty[];
  pendingDuties: HseIncidentDuty[];
  declarations: HseIncidentDeclaration[];
  description: string;
  regulatoryReference?: string | null;
  evidenceDocuments: string[];
  responsibleSiteUserId: number;
  responsibleSiteUserName?: string | null;
  remediationOwnerUserId?: number | null;
  remediationOwnerUserName?: string | null;
  remediationDeadline?: string | null;
  remediationNote?: string | null;
  penaltyReference?: string | null;
  penaltyAmount?: number | null;
  status: HseViolationStatus;
  reportedAt?: string | null;
  reportedByUserId?: number | null;
  reportedByName?: string | null;
  confirmedAt?: string | null;
  confirmedByUserId?: number | null;
  confirmedByName?: string | null;
  closedAt?: string | null;
  closedByUserId?: number | null;
  closedByName?: string | null;
  decisionReason?: string | null;
  createdAt: string;
  updatedAt: string;
  rowVersion: string;
  events: HseViolationEventResponse[];
  remediationRound: number;
  closeExcludedUserIds: number[];
  evidence: HseViolationEvidence[];
}

export type HseFineAction =
  | "submit"
  | "approve"
  | "reject"
  | "cancel"
  | "notify"
  | "consent"
  | "dispute"
  | "resolve"
  | "collect"
  | "reverse";
export interface HseFineContract {
  id: number;
  contractNumber: string;
  vendorName: string;
  currency: string;
}
export interface HseFineProposal {
  contractId: number;
  penaltyClause: string;
  deductionClause: string;
  maximumAmount: number;
  amount: number;
  evidenceDocumentId: number;
}
export interface HseFineActionBody {
  bookedOn?: string;
  reference?: string;
  exchangeRateToVnd?: number;
  collectionId?: number;
  rowVersion: string;
  approverUserId?: number;
  approved?: boolean;
  reason?: string;
  notifiedOn?: string;
  replyDueOn?: string;
  documentId?: number;
  amount?: number;
}
export interface HseFine extends HseFineProposal {
  id: number;
  contractNumber: string;
  currency: string;
  proposedByUserId: number;
  status: string;
  approverUserId?: number | null;
  notifiedOn?: string | null;
  replyDueOn?: string | null;
  consentDocumentId?: number | null;
  resolvedAmount?: number | null;
  received: number;
  outstanding: number;
  available: number;
  eligible: boolean;
  hasLiveAllocation: boolean;
  rowVersion: string;
  events: {
    id: number;
    action: string;
    reversed: boolean;
    userId: number;
    userName: string;
    createdAt: string;
    reason?: string | null;
    documentId?: number | null;
    amount?: number | null;
    bookedOn?: string | null;
    reference?: string | null;
    exchangeRateToVnd?: number | null;
  }[];
}

export interface HseViolationEvidence {
  documentId: number;
  fileName: string;
  contentType: string;
  size: number;
  kind: "Violation" | "Remediation" | "FineDocument" | HseIncidentDuty;
  round: number;
  createdByName?: string | null;
  createdAt: string;
}

export interface HseViolationListResponse {
  total: number;
  page: number;
  pageSize: number;
  items: HseViolationResponse[];
  statusCounts: Partial<Record<HseViolationStatus, number>>;
}

export interface HseViolationListParams {
  archived?: boolean;
  status?: HseViolationStatus;
  severity?: HseViolationSeverity;
  search?: string;
  page?: number;
  pageSize?: number;
}

export interface HseViolationFieldsRequest {
  offlineClientId: string;
  occurredAt: string;
  location: string;
  category: string;
  severity: HseViolationSeverity;
  recordType: HseRecordType;
  incidentKinds: HseIncidentKind[];
  seriouslyInjuredCount?: number | null;
  incidentCause?: string | null;
  description: string;
  regulatoryReference?: string | null;
  evidenceDocuments: string[];
  /** 0 lets the server choose for a serious incident. */
  responsibleSiteUserId: number;
  remediationOwnerUserId?: number | null;
  remediationDeadline?: string | null;
  remediationNote?: string | null;
  penaltyReference?: string | null;
  penaltyAmount?: number | null;
}

export interface UpdateHseViolationRequest extends HseViolationFieldsRequest {
  rowVersion: string;
}

export interface TransitionHseViolationRequest {
  incidentCause?: string | null;
  reason?: string | null;
  remediationNote?: string | null;
  remediationOwnerUserId?: number | null;
  remediationDeadline?: string | null;
  noEvidenceReason?: string | null;
  rowVersion: string;
}

export interface CorrectHseViolationRequest extends UpdateHseViolationRequest {
  reason: string;
}

/** Xây mới / Cải tạo. */
export type ProjectConstructionKind = "NewBuild" | "Renovation";
export const PROJECT_CONSTRUCTION_KINDS: ProjectConstructionKind[] = ["NewBuild", "Renovation"];

export interface CreateOperationalProjectRequest {
  code?: string | null;
  name: string;
  customerId: number;
  projectManagerUserId?: number | null;
  startDate?: string | null;
  endDate?: string | null;
  note?: string | null;
  siteAddress?: string | null;
  constructionKind?: ProjectConstructionKind | null;
  businessSectorCode?: string | null;
  siteAreaM2?: number | null;
}

export interface UpdateOperationalProjectRequest {
  name: string;
  customerId: number;
  projectManagerUserId?: number | null;
  startDate?: string | null;
  endDate?: string | null;
  note?: string | null;
  siteAddress?: string | null;
  constructionKind?: ProjectConstructionKind | null;
  businessSectorCode?: string | null;
  siteAreaM2?: number | null;
  status: OperationalProjectStatus;
  rowVersion?: string;
  /** Required only when the edit cancels the project. */
  reason?: string | null;
}

export interface RenameOperationalProjectRequest {
  newCode: string;
  reason: string;
  rowVersion: string;
}

export interface OperationalProjectCodeSuggestionResponse {
  code: string;
}

export interface ReopenOperationalProjectRequest {
  rowVersion: string;
  reason: string;
}

export interface ProjectDocumentCategoryResponse {
  value: string;
  folderPath: string;
  translationKey: string;
  /** False when this person may not file into the folder of this project. */
  canUpload?: boolean;
}

export type ProjectDocumentSyncStatus =
  "Pending" | "Processing" | "Synced" | "Failed" | "Deleted" | "Conflict" | "Missing" | "Damaged";

export type ProjectDocumentSourceType =
  "ManualUpload" | "ExistingManagedFile" | "GoogleDriveImport";

export interface ProjectDocumentResponse {
  id: number;
  operationalProjectId: number;
  category: string;
  sourceModule: string;
  sourceType: ProjectDocumentSourceType;
  sourceEntityType?: string | null;
  sourceSlot?: string | null;
  sourceRecordId?: number | null;
  customerId?: number | null;
  customerName?: string | null;
  customerArchived?: boolean;
  contractId?: number | null;
  originalFileName: string;
  contentType: string;
  size: number;
  sha256: string;
  origin: string;
  generation: number;
  desiredOperation: string;
  syncStatus: ProjectDocumentSyncStatus;
  syncAttemptCount: number;
  maxSyncAttempts: number;
  syncError?: string | null;
  nextSyncAttemptAt?: string | null;
  driveWebViewLink?: string | null;
  driveModifiedAt?: string | null;
  driveCheckedAt?: string | null;
  hasServerCopy?: boolean;
  /** Path of a file that another record owns; that record's screen finds its Drive state by it. */
  managedPath?: string | null;
  isDownloadable: boolean;
  unsupportedReason?: string | null;
  conflictState: "None" | "PendingConfirmation";
  conflictWithDocumentId?: number | null;
  createdAt: string;
  updatedAt: string;
}

export interface ContractSourceLeadResponse {
  id: number;
  name: string;
  convertedAt: string;
  archived?: boolean;
}

export interface ContractProgressSource {
  id: number;
  code: string;
  name: string;
  status: string;
}

export interface ContractExecutionProgressResponse {
  calculatedAt: string;
  work: {
    packageCount: number;
    cancelledPackageCount: number;
    taskCount: number;
    completedTaskCount: number;
    verifiedTaskCount: number;
    cancelledTaskCount: number;
    sources: ContractProgressSource[];
  } | null;
  qs: {
    dossierCount: number;
    activeApprovedCount: number;
    pendingReviewCount: number;
    sources: ContractProgressSource[];
  } | null;
  payment: {
    milestoneCount: number;
    paidCount: number;
    requestedCount: number;
    scheduledAmount: number;
    paidScheduledAmount: number;
  };
}

export interface ContractResponse {
  createdDirectlyWithoutRfq?: boolean;
  phase?: ContractPhase | null;
  warrantyEndsOn?: string | null;
  gateSixNotApplicable?: boolean;
  hasOutstandingHseFines?: boolean;
  warrantyMonths?: number | null;
  sourceContractId?: number | null;
  continuationKind?: string | null;
  continuationReason?: string | null;

  id: number;
  contractNumber: string;
  customerId: number;
  customerName?: string;
  customerArchived?: boolean;
  direction: ContractDirection;
  type: ContractType;
  vendorId?: number | null;
  vendorCode?: string | null;
  vendorName?: string | null;
  opportunityId?: number | null;
  opportunityTitle?: string | null;
  opportunityStage?: OpportunityStage | null;
  sourceTenderId?: number | null;
  sourceTenderCode?: string | null;
  sourceTenderArchived?: boolean;
  sourceTenderName?: string | null;
  quoteId?: number | null;
  operationalProjectId?: number | null;
  operationalProjectCode?: string | null;
  operationalProjectName?: string | null;
  /**
   * The project's site details. Null when not provided (lists, or no right to view projects);
   * present with empty fields when the project still lacks them.
   */
  projectSite?: {
    siteAddress?: string | null;
    constructionKind?: ProjectConstructionKind | null;
    businessSectorCode?: string | null;
    businessSectorName?: string | null;
    siteAreaM2?: number | null;
  } | null;
  /** Derived from design_projects; present when a design project is attached. */
  designProjectId?: number | null;
  designProjectCode?: string | null;
  designProjectName?: string | null;
  designProjectCurrentStage?: string | null;
  quoteCode?: string | null;
  ownerUserId?: number | null;
  ownerName?: string | null;
  status: ContractStatus;
  /** Internal review chain; empty before the contract is sent for review. */
  reviewSteps: QuoteApprovalStep[];
  reviewStepIndex?: number | null;
  reviewSubmittedByUserId?: number | null;
  signedDate?: string | null;
  startDate?: string | null;
  endDate?: string | null;
  /** Quyết toán date and value (HD-04); set once the contract is Settled. */
  settledDate?: string | null;
  settlementValue?: number | null;
  /** Thanh lý date (HD-05); set once the contract is Liquidated. */
  liquidatedDate?: string | null;
  value: number;
  currency: string;
  /** Σ of Approved VO deltas. Server-computed. */
  approvedVoTotal: number;
  /** value + approvedVoTotal. Server-computed. */
  currentValue: number;
  nextPaymentDueDate?: string | null;
  nextPaymentAmount?: number | null;
  outstandingScheduledAmount: number | null;
  contractRemaining?: number | null;
  notScheduledAmount?: number | null;
  overduePaymentMilestoneCount: number;
  overdueUnrequestedCount: number;
  /** At least one attachment of kind SignedScan exists. */
  hasSignedScan: boolean;
  hasLegalSetup?: boolean;
  attachmentCount: number;
  appendixCount: number;
  scopeOfWork?: string | null;
  note?: string | null;
  createdAt: string;
  updatedAt: string;
  rowVersion: string;
  paymentMilestones: ContractPaymentMilestoneResponse[];
}

export type PaymentMilestoneStatus = "Pending" | "Requested" | "Paid";

export const PAYMENT_MILESTONE_STATUSES: PaymentMilestoneStatus[] = [
  "Pending",
  "Requested",
  "Paid",
];

export interface ContractPaymentMilestoneResponse {
  id: number;
  order: number;
  name: string;
  percentValue: number;
  amount: number;
  receivedAmount: number | null;
  remainingAmount: number | null;
  dueDate?: string | null;
  actualPaymentDate?: string | null;
  responsibleAccountantUserId?: number | null;
  responsibleAccountantName?: string | null;
  requestedAt?: string | null;
  status: PaymentMilestoneStatus;
  note?: string | null;
  /** Design stage whose signed BB-02 opens this customer milestone (M-05). */
  opensOnDesignStage?: DesignReviewStage | null;
  openedAt?: string | null;
  createdAt: string;
  updatedAt: string;
}

export interface ContractPaymentMilestoneRequest {
  id?: number | null;
  order: number;
  name: string;
  percentValue: number;
  dueDate?: string | null;
  actualPaymentDate?: string | null;
  responsibleAccountantUserId?: number | null;
  requestedAt?: string | null;
  status: PaymentMilestoneStatus;
  note?: string | null;
  opensOnDesignStage?: DesignReviewStage | null;
}

export interface UpdateContractPaymentScheduleRequest {
  rowVersion: string;
  paymentMilestones: ContractPaymentMilestoneRequest[];
}

export interface ContractListResponse {
  total: number;
  page: number;
  pageSize: number;
  items: ContractResponse[];
  totalCurrentValue: number;
  overdueContractCount: number;
  dueSoonContractCount: number;
  statusCounts?: Record<string, number>;
  phaseCounts?: Partial<Record<ContractPhase, number>>;
  allOverdueCount?: number;
}

export interface ContractFilterOptionsResponse {
  owners: (PersonIdentity & { id: number; name: string })[];
  customers: { id: number; name: string }[];
  projects: { id: number; code: string; name: string; customerId: number }[];
}

export interface ContractListParams {
  overdueOnly?: boolean;
  status?: ContractStatus;
  phase?: ContractPhase;
  direction?: ContractDirection;
  type?: ContractType;
  vendorId?: number;
  ownerUserId?: number;
  customerId?: number;
  operationalProjectId?: number;
  search?: string;
  signedFrom?: string;
  signedTo?: string;
  endFrom?: string;
  endTo?: string;
  valueMin?: number;
  valueMax?: number;
  page?: number;
  pageSize?: number;
  sortBy?: "signedDate" | "endDate" | "value" | "contractNumber" | "updatedAt";
  sortDirection?: "asc" | "desc";
}

export interface UpsertContractRequest {
  fromPurchasing?: boolean;
  warrantyMonths?: number | null;
  sourceContractId?: number | null;
  continuationKind?: string | null;
  continuationReason?: string | null;
  sourceContractRowVersion?: string;

  rowVersion?: string;
  contractNumber?: string | null;
  customerId: number;
  direction: ContractDirection;
  type: Exclude<ContractType, "Unclassified">;
  vendorId?: number | null;
  opportunityId?: number | null;
  quoteId?: number | null;
  operationalProjectId?: number | null;
  ownerUserId?: number | null;
  status: ContractStatus;
  signedDate?: string | null;
  startDate?: string | null;
  endDate?: string | null;
  value: number;
  scopeOfWork?: string | null;
  note?: string | null;
  /**
   * null = leave the existing schedule untouched (useful for status-only
   * patches); empty array = wipe; non-empty array = replace. Percentages
   * must sum to 100.
   */
  paymentMilestones?: ContractPaymentMilestoneRequest[] | null;
}

export type ContractDirection = "Upstream" | "Downstream";

export type ContractType =
  | "Unclassified"
  | "Consulting"
  | "Design"
  | "Permit"
  | "Construction"
  | "DesignAndPermit"
  | "DesignAndBuild"
  | "PermitAndConstruction"
  | "DesignPermitAndConstruction"
  | "Supply"
  | "Subcontract";

export interface ContractClassificationOptions {
  directions: ContractDirection[];
  types: Exclude<ContractType, "Unclassified">[];
  allowedTypes: Record<ContractDirection, Exclude<ContractType, "Unclassified">[]>;
  /** Upstream types whose signed contract starts through the Legal activation step. */
  legalActivationTypes: ContractType[];
  vendors: Pick<
    VendorResponse,
    "id" | "vendorCode" | "companyName" | "vendorType" | "isApproved"
  >[];
}

export interface ClosureMissingItem {
  code: string;
  reference?: string | null;
  linkUrl?: string | null;
}

export interface ClosureGateRequestResponse {
  id: number;
  gate: string;
  status: "Pending" | "Approved" | "Rejected";
  submittedByUserId: number;
  submittedByName: string;
  submittedAt: string;
  submitNote?: string | null;
  approverUserId: number;
  approverName: string;
  decidedByName?: string | null;
  decidedAt?: string | null;
  decisionNote?: string | null;
  warrantyEndsOn?: string | null;
  lessonsLearned?: string | null;
  rowVersion: string;
}

export type ProjectClosureGate = "HandoverSettlement" | "ProjectClose";

export interface ClosureApproverResponse {
  userId: number;
  name: string;
  roleLabelKey: string | null;
  roleName: string | null;
  departmentId: number | null;
  departmentLabelKey: string | null;
  email: string | null;
}

export interface ProjectClosureResponse {
  projectId: number;
  projectStatus: string;
  missing: ClosureMissingItem[];
  canSubmit: boolean;
  canDecide: boolean;
  pending?: ClosureGateRequestResponse | null;
  warrantyEndsOn?: string | null;
  history: ClosureGateRequestResponse[];
}
