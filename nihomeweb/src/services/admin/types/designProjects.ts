import type { ScheduleFrameResponse } from "./operationalProjects";
import type { TaskPriority } from "@/lib/taskPriority";
export type DesignProjectStage = "Concept" | "BasicDesign" | "ShopDrawing" | "Completed";

export type DesignProjectStatus = "Active" | "OnHold" | "Completed" | "Cancelled";

export const DESIGN_PROJECT_STAGES: DesignProjectStage[] = [
  "Concept",
  "BasicDesign",
  "ShopDrawing",
  "Completed",
];

export const DESIGN_PROJECT_STATUSES: DesignProjectStatus[] = [
  "Active",
  "OnHold",
  "Completed",
  "Cancelled",
];

export interface DesignProjectResponse {
  id: number;
  projectCode: string;
  name: string;
  customerId: number;
  customerName?: string | null;
  customerArchived?: boolean;
  operationalProjectId?: number | null;
  contractId?: number | null;
  contractNumber?: string | null;
  designManagerUserId?: number | null;
  designManagerName?: string | null;
  projectManagerUserId?: number | null;
  projectManagerName?: string | null;
  designLeadUserId?: number | null;
  designLeadName?: string | null;
  startDate?: string | null;
  deadline?: string | null;
  /** Days the deadline lies after the project's contract end; absent when it does not. */
  deadlineDaysPastContract?: number | null;
  currentStage: DesignProjectStage;
  status: DesignProjectStatus;
  closedReason?: string | null;
  closedAt?: string | null;
  note?: string | null;
  createdAt: string;
  updatedAt: string;
  effectivePermissions?: DesignProjectMemberPermissionsResponse | null;
  canSubmitReviews?: boolean | null;
  seesWholeDossier?: boolean | null;
}

export interface DesignProjectListItemResponse {
  id: number;
  projectCode: string;
  name: string;
  customerId: number;
  customerName?: string | null;
  customerArchived?: boolean;
  operationalProjectId?: number | null;
  contractId?: number | null;
  contractNumber?: string | null;
  designManagerUserId?: number | null;
  designManagerName?: string | null;
  projectManagerUserId?: number | null;
  projectManagerName?: string | null;
  designLeadUserId?: number | null;
  designLeadName?: string | null;
  startDate?: string | null;
  deadline?: string | null;
  currentStage: DesignProjectStage;
  status: DesignProjectStatus;
  updatedAt: string;
}

export interface DesignProjectListResponse {
  total: number;
  page: number;
  pageSize: number;
  items: DesignProjectListItemResponse[];
}

export interface DesignProjectListParams {
  operationalProjectId?: number;
  customerId?: number;
  contractId?: number;
  designManagerUserId?: number;
  projectManagerUserId?: number;
  designLeadUserId?: number;
  /** Comma-separated `DesignProjectStage` values. */
  stage?: string;
  /** Comma-separated `DesignProjectStatus` values. */
  status?: string;
  deadlineFrom?: string;
  deadlineTo?: string;
  search?: string;
  page?: number;
  pageSize?: number;
}

export type DesignExecutorRole =
  "Architect" | "StructuralEngineer" | "MepEngineer" | "InteriorDesigner";

export interface DesignDirectMember {
  userId: number;
  roleCode: DesignExecutorRole;
}

export interface CreateDesignProjectRequest {
  customerId: number;
  operationalProjectId?: number | null;
  contractId?: number | null;
  designManagerUserId?: number | null;
  projectManagerUserId?: number | null;
  designLeadUserId?: number | null;
  startDate?: string | null;
  deadline?: string | null;
  note?: string | null;
  directMembers?: DesignDirectMember[];
}

export interface UpdateDesignProjectRequest extends Omit<
  CreateDesignProjectRequest,
  "directMembers"
> {
  name: string;
  status?: DesignProjectStatus;
}

export interface OpportunityDesignPreview {
  state: "existing" | "hidden" | "create";
  operationalProjectId: number;
  customerId: number;
  designProject: { id: number; projectCode: string; name: string } | null;
  suggestedContract: { id: number; contractNumber: string } | null;
  canAssignTeam: boolean;
}

export interface DesignDecisionDetails {
  clientDecisionSpeaker?: string | null;
  clientDecisionChannel?: string | null;
  clientDecisionStatedOn?: string | null;
  clientDecisionEvidenceSource?: string | null;
}

export interface DesignStagePreview {
  stage: DesignReviewStage;
  currentStage: DesignProjectStage;
  selectedConceptOptionId: number | null;
  conceptRevisionId: number | null;
  conceptOptions: {
    id: number;
    name: string;
    latestRevisionId: number | null;
    latestRevisionNumber: number | null;
  }[];
  discardedOptions: { id: number; name: string }[];
  files: { id: number; sha256: string; name: string }[];
  missingItems: {
    kind: string;
    code: string;
    recordId: number | null;
    revisionId: number | null;
    label: string;
    documentId?: number | null;
  }[];
  skippedDrawings: {
    id: number;
    drawingCode: string;
    name: string;
    revisionNumber: number;
    reason: string;
  }[];
  openReview: { id: number; stage: DesignReviewStage; status: string } | null;
  reusableReview: { id: number; clientAcceptanceDocumentId: number } | null;
  canEdit: boolean;
  canFinalize: boolean;
  designLeadNames: string[];
  latestNonDraftReviewId: number | null;
}

export interface CompleteDesignStageRequest extends DesignDecisionDetails {
  stage: DesignReviewStage;
  conceptRevisionId: number | null;
  latestNonDraftReviewId: number | null;
  files: { id: number; sha256: string }[];
  decision: "ClientApproved" | "ClientChangesRequested" | "Rejected" | "AdvanceOnly";
  reason?: string;
  clientAcceptanceDocumentId?: number;
  clientAcceptanceSignedBy?: string;
  clientAcceptanceSignedOn?: string;
}

export interface CompleteDesignStageResult {
  review: { id: number; stage: DesignReviewStage; status: string; revisionNumber: number };
  currentStage: DesignProjectStage;
  reusedReview: boolean;
}

export type DesignSchedulePhaseCode = "Concept" | "BasicDesign" | "ShopDrawing";

export type DesignScheduleStatus =
  "NotStarted" | "InProgress" | "Completed" | "OnHold" | "WaitingForDepartment";

export const DESIGN_SCHEDULE_PHASE_CODES: DesignSchedulePhaseCode[] = [
  "Concept",
  "BasicDesign",
  "ShopDrawing",
];

export const DESIGN_SCHEDULE_STATUSES: DesignScheduleStatus[] = [
  "NotStarted",
  "InProgress",
  "Completed",
  "OnHold",
  "WaitingForDepartment",
];

export interface InitializeDesignSchedulePhaseRequest {
  code: DesignSchedulePhaseCode;
  weight: number;
}

export interface InitializeDesignScheduleRequest {
  designProjectId?: number;
  phases: InitializeDesignSchedulePhaseRequest[];
}

export interface UpsertDesignSchedulePhaseRequest {
  plannedStart: string;
  plannedEnd: string;
  actualStart?: string | null;
  actualEnd?: string | null;
  status: DesignScheduleStatus;
  progressPercent: number;
  weight: number;
  rowVersion?: string;
}

export interface UpsertDesignScheduleTaskRequest extends UpsertDesignSchedulePhaseRequest {
  code: string;
  name: string;
  description?: string | null;
  departmentCode: string;
  disciplineCode?: string | null;
  assigneeMemberId: number;
  approverMemberId: number;
  parentTaskId?: number | null;
  projectScheduleNodeId?: string | null;
  resourceSummary?: string | null;
  vendorId?: number | null;
  downstreamContractId?: number | null;
  isCritical: boolean;
  isMilestone: boolean;
  predecessorTaskIds: number[];
  ccMemberIds: number[];
  priority?: TaskPriority;
  priorityReason?: string;
  scheduleOverrunReason?: string;
}

export interface DesignScheduleQuery {
  assignedToMe?: boolean;
  designProjectId?: number;
  taskId?: number;
  phase?: DesignSchedulePhaseCode;
  assigneeMemberId?: number;
  departmentCode?: string;
  disciplineCode?: string;
  status?: DesignScheduleStatus;
  priority?: TaskPriority;
  plannedFrom?: string;
  plannedTo?: string;
  overdueOnly?: boolean;
  pendingApprovalOnly?: boolean;
  page?: number;
  pageSize?: number;
}

export interface DesignSchedulePhaseResponse {
  id: number;
  code: DesignSchedulePhaseCode;
  plannedStart: string;
  plannedEnd: string;
  actualStart?: string | null;
  actualEnd?: string | null;
  status: DesignScheduleStatus;
  progressPercent: number;
  weight: number;
  overdue: boolean;
  baselineReady: boolean;
  rolledUpProgressPercent?: number | null;
  rowVersion: string;
}

export interface DesignScheduleTaskResponse {
  id: number;
  phaseId: number;
  phaseCode: DesignSchedulePhaseCode;
  code: string;
  name: string;
  description?: string | null;
  departmentCode: string;
  disciplineCode?: string | null;
  assigneeMemberId: number;
  approverMemberId: number;
  parentTaskId?: number | null;
  projectScheduleNodeId?: string | null;
  resourceSummary?: string | null;
  vendorId?: number | null;
  vendorName?: string | null;
  downstreamContractId?: number | null;
  downstreamContractNumber?: string | null;
  isCritical: boolean;
  isMilestone: boolean;
  plannedStart: string;
  plannedEnd: string;
  actualStart?: string | null;
  actualEnd?: string | null;
  status: DesignScheduleStatus;
  progressPercent: number;
  weight: number;
  overdue: boolean;
  predecessorTaskIds: number[];
  successorTaskIds: number[];
  ccMemberIds: number[];
  approvalStatus: "NotSubmitted" | "Pending" | "Approved" | "Rejected";
  submittedAt?: string | null;
  submittedByUserId?: number | null;
  reviewedAt?: string | null;
  reviewedByUserId?: number | null;
  reviewComment?: string | null;
  rowVersion: string;
  priority: TaskPriority;
  scheduleFrame?: ScheduleFrameResponse | null;
}

export interface DesignScheduleOutsourceOptionResponse {
  vendorId: number;
  vendorCode: string;
  vendorName: string;
  contractId: number;
  contractNumber: string;
  contractType: "Design" | "Subcontract";
}

export type DesignReviewStage = "Concept" | "BasicDesign" | "ShopDrawing";

/** Counts for the "Chờ tôi duyệt" tabs and the dossiers that have work waiting on the user. */
export interface DesignApprovalInboxSummary {
  taskCount: number;
  reviewCount: number;
  dossiers: { id: number; projectCode: string; name: string }[];
}

export interface DesignApprovalInboxQuery {
  search?: string;
  designProjectId?: number;
  /** Reviews only. */
  stage?: DesignReviewStage;
  /** Reviews only: true = already commented, false = not yet. */
  commented?: boolean;
  newestFirst?: boolean;
  page?: number;
  pageSize?: number;
}

export interface DesignApprovalInboxPage<T> {
  page: number;
  pageSize: number;
  total: number;
  items: T[];
}

export interface DesignApprovalInboxTask {
  taskId: number;
  code: string;
  name: string;
  phaseCode: DesignSchedulePhaseCode;
  designProjectId: number;
  designProjectCode: string;
  designProjectName: string;
  assigneeName?: string | null;
  plannedEnd: string;
  submittedAt?: string | null;
}

export interface DesignApprovalInboxReview {
  reviewId: number;
  title: string;
  stage: DesignReviewStage;
  revisionNumber: number;
  designProjectId: number;
  designProjectCode: string;
  designProjectName: string;
  designManagerName?: string | null;
  submittedAt?: string | null;
  hasMyComment: boolean;
}

export type DesignReviewStatus =
  | "Draft"
  | "InternalReview"
  | "ReadyForClient"
  | "SubmittedToClient"
  | "ClientChangesRequested"
  | "ClientApproved"
  | "Rejected"
  | "ReturnedInternally";

export interface DesignReviewResponse extends DesignDecisionDetails {
  id: number;
  designProjectId: number;
  stage: DesignReviewStage;
  revisionNumber: number;
  conceptRevisionId?: number | null;
  conceptOptionId?: number | null;
  clientAcceptanceDocumentId?: number | null;
  clientAcceptanceSignedBy?: string | null;
  clientAcceptanceSignedAt?: string | null;
  title: string;
  status: DesignReviewStatus;
  designManagerUserId: number;
  designManagerName?: string | null;
  internalSummary?: string | null;
  internalSubmittedAt?: string | null;
  internalReturnReason?: string | null;
  internalReturnedAt?: string | null;
  clientSubmittedAt?: string | null;
  clientDecisionNote?: string | null;
  clientDecidedAt?: string | null;
  canManage: boolean;
  canComment: boolean;
  recipients: {
    userId: number;
    name: string;
    roleCode?: string;
    roleName?: string;
    roleLabelKey?: string | null;
    departmentId?: number | null;
    departmentLabelKey?: string | null;
  }[];
  comments: {
    id: number;
    projectDocumentId?: number | null;
    authorUserId: number;
    authorName: string;
    body: string;
    createdAt: string;
  }[];
  projectDocumentIds: number[];
  documents: {
    projectDocumentId: number;
    originalFileName: string;
    sourceEntityType: string;
    sourceRecordId: number;
    sha256: string;
  }[];
  rowVersion: string;
}

export interface DesignScheduleTaskRollupSourceResponse {
  taskId: number;
  weight: number;
  progressPercent: number;
  weightedValue: number;
}

export interface DesignSchedulePhaseRollupResponse {
  phaseId: number;
  weight: number;
  baselineReady: boolean;
  progressPercent?: number | null;
  weightedValue?: number | null;
  taskSources: DesignScheduleTaskRollupSourceResponse[];
}

export interface PagedDesignScheduleTasksResponse {
  page: number;
  pageSize: number;
  totalCount: number;
  items: DesignScheduleTaskResponse[];
}

export interface DesignScheduleDepartmentResponse {
  code: string;
  labelKey: string;
}

export interface DesignScheduleResponse {
  operationalProjectId: number;
  designProjectId: number;
  canManage: boolean;
  baselineReady: boolean;
  progressPercent?: number | null;
  rollupPolicyVersion: string;
  phases: DesignSchedulePhaseResponse[];
  departments: DesignScheduleDepartmentResponse[];
  rollupSources: DesignSchedulePhaseRollupResponse[];
  tasks: PagedDesignScheduleTasksResponse;
}

export type ProjectAssignmentStatus =
  "Planned" | "InProgress" | "Completed" | "Cancelled" | "Reassigned";

export interface ProjectRoleDefinitionResponse {
  code: string;
  raci: string;
  canManageTeam: boolean;
  canApproveDesign: boolean;
  allowedScopes: string[];
}

export interface ProjectMemberRoleResponse {
  roleCode: string;
  scope: string;
  scopeValue?: string | null;
  startedAt: string;
  endedAt?: string | null;
}

export interface OperationalProjectMemberResponse {
  roleCode: string;
  roleName: string;
  roleLabelKey?: string | null;
  departmentId?: number | null;
  departmentLabelKey?: string | null;
  designProjectId?: number | null;
  id: number;
  userId: number;
  userName: string;
  email: string;
  phoneNumber?: string | null;
  position: string;
  reportsToMemberId?: number | null;
  reportsToName?: string | null;
  startedAt: string;
  endedAt?: string | null;
  isActive: boolean;
  isUserActive?: boolean;
  source: string;
  sourceReference?: string | null;
  roles: ProjectMemberRoleResponse[];
  designPermissions?: DesignProjectMemberPermissionsResponse | null;
  rowVersion: string;
}

export interface DesignProjectMemberPermissionsResponse {
  canView: boolean;
  canCreate: boolean;
  canUpdate: boolean;
  canDelete: boolean;
}

export type UpdateDesignProjectMemberPermissionsRequest = DesignProjectMemberPermissionsResponse;

export interface OperationalProjectAssignmentResponse {
  id: number;
  previousAssignmentId?: number | null;
  parentAssignmentId?: number | null;
  workKey: string;
  kpiIdentity: string;
  title: string;
  module: string;
  discipline?: string | null;
  parallelGroup?: string | null;
  assigneeMemberId: number;
  assigneeName: string;
  managerMemberId?: number | null;
  managerName?: string | null;
  status: ProjectAssignmentStatus;
  plannedStart?: string | null;
  plannedEnd?: string | null;
  completedAt?: string | null;
  note?: string | null;
  rowVersion: string;
}

export interface OperationalProjectAssignmentAttachmentResponse {
  id: number;
  assignmentId: number;
  originalFileName: string;
  fileSize: number;
  createdAt: string;
}

export interface OperationalProjectAssignmentCommentResponse {
  id: number;
  assignmentId: number;
  body: string;
  createdByUserId: number;
  createdByName: string;
  createdAt: string;
}

export interface OperationalProjectTeamResponse {
  operationalProjectId: number;
  canManage: boolean;
  roleDefinitions: ProjectRoleDefinitionResponse[];
  moduleOptions: string[];
  disciplineOptions: string[];
  members: OperationalProjectMemberResponse[];
  assignments: OperationalProjectAssignmentResponse[];
}

export interface OperationalProjectTeamHistoryResponse {
  id: number;
  entityType: string;
  entityId: number;
  action: string;
  snapshotJson: string;
  changedAt: string;
  changedByUserId: number;
  changedByName: string;
  oldCode?: string | null;
  newCode?: string | null;
  reason?: string | null;
}

export interface ProjectMemberCandidateResponse {
  userId: number;
  name: string;
  email: string;
  roleCode: string;
  roleName: string;
  roleLabelKey?: string | null;
  departmentId?: number | null;
  departmentLabelKey?: string | null;
}

export interface ProjectMemberRoleRequest {
  roleCode: string;
  scope: string;
  scopeValue?: string | null;
}

export interface UpsertOperationalProjectMemberRequest {
  designProjectId?: number | null;
  userId: number;
  position: string;
  reportsToMemberId?: number | null;
  startedAt: string;
  endedAt?: string | null;
  roles: ProjectMemberRoleRequest[];
  rowVersion?: string;
}

export interface UpsertOperationalProjectAssignmentRequest {
  designProjectId?: number | null;
  parentAssignmentId?: number | null;
  workKey: string;
  title: string;
  module: string;
  discipline?: string | null;
  parallelGroup?: string | null;
  assigneeMemberId: number;
  managerMemberId?: number | null;
  status: ProjectAssignmentStatus;
  plannedStart?: string | null;
  plannedEnd?: string | null;
  note?: string | null;
  rowVersion?: string;
}
