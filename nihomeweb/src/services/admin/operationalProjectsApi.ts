import type { DaysSetting } from "@/services/admin/myWorkApi";
import type { ConstructionProjectPageParams } from "@/services/constructionProjectPage";
import type { QuoteApprovalChainStep } from "./types/quotes";
import type { BoqExcessRow, ConfirmedBoqSplit } from "./types/procurement";
import type { TaskPriorityChangeResponse } from "@/services/admin/types/taskPriority";
import type { TaskPriority } from "@/lib/taskPriority";
import api from "@/lib/api";
import { withIdempotencyKey } from "@/lib/api";
import { withIfMatch } from "@/lib/api";
import type { ProjectReportFilters } from "@/types/projectReports";
import type { ProjectReportResponse } from "@/types/projectReports";
import type { ProjectReportExportParams } from "@/types/projectReports";
import type {
  ClosureApproverResponse,
  ProjectClosureGate,
  ProjectClosureResponse,
  DepartmentWorkPackageQuery,
  DepartmentWorkPackageListResponse,
  DeletionImpactResponse,
  ConfirmDeletionRequest,
  DepartmentWorkPackageResponse,
  DepartmentWorkPackageOptionsResponse,
  CreateDepartmentWorkPackageRequest,
  UpdateDepartmentWorkPackageRequest,
  UpsertDepartmentWorkTaskRequest,
  DepartmentWorkTaskResponse,
  ScheduleOverrunResponse,
  DepartmentWorkTaskAttachmentResponse,
  WorkTaskStatus,
  UpsertInputPriceOfferRequest,
  InputPriceOfferResponse,
  UpsertFinanceReviewRequest,
  FinanceReviewResponse,
  OperationalProjectListParams,
  OperationalProjectListResponse,
  OperationalProjectCodeSuggestionResponse,
  OperationalProjectResponse,
  ProjectScheduleProgressResponse,
  ProjectScheduleLinkedWorkResponse,
  ProjectScheduleResponse,
  SaveProjectScheduleRevisionRequest,
  ProjectScheduleImportResponse,
  ConstructionPreparationResponse,
  UpdateConstructionPreparationRequest,
  ConstructionResourceRequestResponse,
  ConstructionProcurementResponse,
  ContractType,
  ContractResponse,
  ConstructionResourceReferenceDataResponse,
  CreateConstructionResourceRequest,
  UpdateConstructionResourceRequest,
  QaQcTemplateResponse,
  RequiredQaQcTemplateAction,
  RequiredQaQcTemplateResponse,
  CreateQaQcTemplateRequest,
  QaQcDossierResponse,
  QaQcOwnerResultRequest,
  CreateQaQcDossierRequest,
  UpdateQaQcDossierRequest,
  ConstructionQsBatchResponse,
  ConstructionQsReferenceDataResponse,
  CreateConstructionQsBatchRequest,
  UpdateConstructionQsBatchRequest,
  OperationalProjectTimelineItem,
  HseViolationListParams,
  HseViolationListResponse,
  HseViolationResponse,
  HseViolationEvidence,
  HseFine,
  HseFineAction,
  HseFineActionBody,
  HseFineContract,
  HseFineProposal,
  RecordHseDeclarationRequest,
  HseViolationFieldsRequest,
  UpdateHseViolationRequest,
  TransitionHseViolationRequest,
  CorrectHseViolationRequest,
  CreateOperationalProjectRequest,
  UpdateOperationalProjectRequest,
  RenameOperationalProjectRequest,
  ReopenOperationalProjectRequest,
  HardDeleteOperationResult,
  KpiCalculateAllResponse,
  KpiConfigurationResponse,
  KpiDashboardResponse,
  KpiExclusionDecisionResponse,
  KpiLockAllResponse,
  KpiLockReadinessResponse,
  KpiManagerCriterionResponse,
  KpiPositionResponse,
  KpiSettingsResponse,
  KpiUserOptionResponse,
  SaveKpiCatalogueItemRequest,
  UpdateKpiPositionRequest,
  UpdateKpiSettingsRequest,
  ProjectDocumentCategoryResponse,
  ProjectDocumentResponse,
} from "./types/operationalProjects";
import type { ProjectScheduleEmailPreviewResponse } from "./types/content";
import type {
  OperationalProjectTeamResponse,
  OperationalProjectTeamHistoryResponse,
  ProjectMemberCandidateResponse,
  UpsertOperationalProjectMemberRequest,
  OperationalProjectMemberResponse,
  UpdateDesignProjectMemberPermissionsRequest,
  UpsertOperationalProjectAssignmentRequest,
  OperationalProjectAssignmentResponse,
  OperationalProjectAssignmentAttachmentResponse,
  OperationalProjectAssignmentCommentResponse,
} from "./types/designProjects";
import { postIdempotent } from "./helpers";
import { randomId } from "@/lib/randomId";

export const operationalProjectsApi = {
  listWorkPackages: (params: DepartmentWorkPackageQuery = {}) =>
    api.get<DepartmentWorkPackageListResponse>("/work-packages", { params }),
  getWorkPackageDeletionImpact: (id: number) =>
    api.get<DeletionImpactResponse>(`/work-packages/${id}/deletion-impact`),
  deleteWorkPackage: (id: number, body: ConfirmDeletionRequest, idempotencyKey: string) =>
    api.delete<void>(`/work-packages/${id}`, {
      data: body,
      headers: { "Idempotency-Key": idempotencyKey },
    }),
  getWorkTaskDeletionImpact: (packageId: number, taskId: number) =>
    api.get<DeletionImpactResponse>(`/work-packages/${packageId}/tasks/${taskId}/deletion-impact`),
  deleteWorkTask: (
    packageId: number,
    taskId: number,
    body: ConfirmDeletionRequest,
    idempotencyKey: string,
  ) =>
    api.delete<void>(`/work-packages/${packageId}/tasks/${taskId}/permanent`, {
      data: body,
      headers: {
        "Idempotency-Key": idempotencyKey,
        ...withIfMatch(body.rowVersion ?? "").headers,
      },
    }),
  disableWorkTask: (
    packageId: number,
    taskId: number,
    rowVersion: string,
    idempotencyKey: string,
  ) =>
    api.delete<void>(`/work-packages/${packageId}/tasks/${taskId}`, {
      data: { rowVersion },
      headers: { "Idempotency-Key": idempotencyKey, ...withIfMatch(rowVersion).headers },
    }),
  restoreWorkTask: (
    packageId: number,
    taskId: number,
    rowVersion: string,
    idempotencyKey: string,
  ) =>
    api.post<void>(
      `/work-packages/${packageId}/tasks/${taskId}/restore`,
      { rowVersion },
      { headers: { "Idempotency-Key": idempotencyKey, ...withIfMatch(rowVersion).headers } },
    ),
  getWorkPackage: (id: number) => api.get<DepartmentWorkPackageResponse>(`/work-packages/${id}`),
  getWorkPackageDepartments: () =>
    api.get<DepartmentWorkPackageOptionsResponse["departments"]>("/work-packages/departments"),
  getWorkPackageOptions: () =>
    api.get<DepartmentWorkPackageOptionsResponse>("/work-packages/options"),
  createWorkPackage: (body: CreateDepartmentWorkPackageRequest, idempotencyKey: string) =>
    api.post<DepartmentWorkPackageResponse>(
      "/work-packages",
      body,
      withIdempotencyKey(idempotencyKey),
    ),
  updateWorkPackage: (
    id: number,
    body: UpdateDepartmentWorkPackageRequest,
    idempotencyKey: string,
  ) =>
    api.put<DepartmentWorkPackageResponse>(`/work-packages/${id}`, body, {
      headers: {
        ...withIdempotencyKey(idempotencyKey).headers,
        ...withIfMatch(body.rowVersion).headers,
      },
    }),
  addWorkTask: (packageId: number, body: UpsertDepartmentWorkTaskRequest, idempotencyKey: string) =>
    api.post<DepartmentWorkTaskResponse>(
      `/work-packages/${packageId}/tasks`,
      body,
      withIdempotencyKey(idempotencyKey),
    ),
  listWorkTaskAttachments: (packageId: number, taskId: number) =>
    api.get<DepartmentWorkTaskAttachmentResponse[]>(
      `/work-packages/${packageId}/tasks/${taskId}/attachments`,
    ),
  uploadWorkTaskAttachment: (packageId: number, taskId: number, file: File, key: string) => {
    const formData = new FormData();
    formData.append("file", file);
    return api.post<DepartmentWorkTaskAttachmentResponse>(
      `/work-packages/${packageId}/tasks/${taskId}/attachments`,
      formData,
      withIdempotencyKey(key),
    );
  },
  downloadWorkTaskAttachment: (packageId: number, taskId: number, attachmentId: number) =>
    api.get<Blob>(
      `/work-packages/${packageId}/tasks/${taskId}/attachments/${attachmentId}/content`,
      { responseType: "blob" },
    ),
  deleteWorkTaskAttachment: (packageId: number, taskId: number, attachmentId: number) =>
    api.delete(`/work-packages/${packageId}/tasks/${taskId}/attachments/${attachmentId}`),
  updateWorkTask: (
    packageId: number,
    taskId: number,
    body: UpsertDepartmentWorkTaskRequest,
    idempotencyKey: string,
  ) =>
    api.put<DepartmentWorkTaskResponse>(`/work-packages/${packageId}/tasks/${taskId}`, body, {
      headers: {
        ...withIdempotencyKey(idempotencyKey).headers,
        ...withIfMatch(body.rowVersion ?? "").headers,
      },
    }),
  updateWorkTaskProgress: (
    packageId: number,
    taskId: number,
    body: {
      progressPercent: number;
      status: WorkTaskStatus;
      confirmSubtasksCompletion?: boolean;
      rowVersion: string;
    },
    idempotencyKey: string,
  ) =>
    api.put<DepartmentWorkTaskResponse>(
      `/work-packages/${packageId}/tasks/${taskId}/progress`,
      body,
      {
        headers: {
          ...withIdempotencyKey(idempotencyKey).headers,
          ...withIfMatch(body.rowVersion).headers,
        },
      },
    ),
  setWorkTaskPriority: (
    packageId: number,
    taskId: number,
    priority: TaskPriority,
    reason: string,
    rowVersion: string,
    idempotencyKey: string,
  ) =>
    api.put<DepartmentWorkTaskResponse>(
      `/work-packages/${packageId}/tasks/${taskId}/priority`,
      { priority, reason, rowVersion },
      {
        headers: {
          ...withIdempotencyKey(idempotencyKey).headers,
          ...withIfMatch(rowVersion).headers,
        },
      },
    ),
  getWorkTaskPriorityHistory: (packageId: number, taskId: number) =>
    api
      .get<TaskPriorityChangeResponse[]>(
        `/work-packages/${packageId}/tasks/${taskId}/priority-history`,
      )
      .then((response) => response.data),
  getWorkTaskScheduleOverruns: (packageId: number, taskId: number) =>
    api
      .get<ScheduleOverrunResponse[]>(
        `/work-packages/${packageId}/tasks/${taskId}/schedule-overruns`,
      )
      .then((response) => response.data),
  verifyWorkTask: (packageId: number, taskId: number, rowVersion: string, idempotencyKey: string) =>
    api.post<DepartmentWorkTaskResponse>(
      `/work-packages/${packageId}/tasks/${taskId}/verify`,
      { confirm: true, rowVersion },
      {
        headers: {
          ...withIdempotencyKey(idempotencyKey).headers,
          ...withIfMatch(rowVersion).headers,
        },
      },
    ),
  rejectWorkTask: (
    packageId: number,
    taskId: number,
    rowVersion: string,
    reason: string,
    idempotencyKey: string,
  ) =>
    api.post<DepartmentWorkTaskResponse>(
      `/work-packages/${packageId}/tasks/${taskId}/verify`,
      { confirm: false, reason, rowVersion },
      {
        headers: {
          ...withIdempotencyKey(idempotencyKey).headers,
          ...withIfMatch(rowVersion).headers,
        },
      },
    ),
  addInputPriceOffer: (
    packageId: number,
    body: UpsertInputPriceOfferRequest,
    idempotencyKey: string,
  ) =>
    api.post<InputPriceOfferResponse>(
      `/work-packages/${packageId}/input-price-offers`,
      body,
      withIdempotencyKey(idempotencyKey),
    ),
  updateInputPriceOffer: (
    packageId: number,
    offerId: number,
    body: UpsertInputPriceOfferRequest,
    idempotencyKey: string,
  ) =>
    api.put<InputPriceOfferResponse>(
      `/work-packages/${packageId}/input-price-offers/${offerId}`,
      body,
      {
        headers: {
          ...withIdempotencyKey(idempotencyKey).headers,
          ...withIfMatch(body.rowVersion ?? "").headers,
        },
      },
    ),
  submitInputPriceOffer: (
    packageId: number,
    offerId: number,
    rowVersion: string,
    idempotencyKey: string,
    previewToken: string,
  ) =>
    api.post<InputPriceOfferResponse>(
      `/work-packages/${packageId}/input-price-offers/${offerId}/submit`,
      { rowVersion, previewToken },
      {
        headers: {
          ...withIdempotencyKey(idempotencyKey).headers,
          ...withIfMatch(rowVersion).headers,
        },
      },
    ),
  decideInputPriceOffer: (
    packageId: number,
    offerId: number,
    approved: boolean,
    reason: string | null,
    rowVersion: string,
    idempotencyKey: string,
  ) =>
    api.post<InputPriceOfferResponse>(
      `/work-packages/${packageId}/input-price-offers/${offerId}/decision`,
      { approved, reason, rowVersion },
      {
        headers: {
          ...withIdempotencyKey(idempotencyKey).headers,
          ...withIfMatch(rowVersion).headers,
        },
      },
    ),
  saveFinanceReview: (
    packageId: number,
    body: UpsertFinanceReviewRequest,
    idempotencyKey: string,
  ) =>
    api.put<FinanceReviewResponse>(`/work-packages/${packageId}/finance-review`, body, {
      headers: {
        ...withIdempotencyKey(idempotencyKey).headers,
        ...(body.rowVersion ? withIfMatch(body.rowVersion).headers : {}),
      },
    }),
  submitFinanceReview: (
    packageId: number,
    rowVersion: string,
    idempotencyKey: string,
    previewToken: string,
  ) =>
    api.post<FinanceReviewResponse>(
      `/work-packages/${packageId}/finance-review/submit`,
      { rowVersion, previewToken },
      {
        headers: {
          ...withIdempotencyKey(idempotencyKey).headers,
          ...withIfMatch(rowVersion).headers,
        },
      },
    ),
  decideFinanceReview: (
    packageId: number,
    approved: boolean,
    reason: string | null,
    rowVersion: string,
    idempotencyKey: string,
  ) =>
    api.post<FinanceReviewResponse>(
      `/work-packages/${packageId}/finance-review/decision`,
      { approved, reason, rowVersion },
      {
        headers: {
          ...withIdempotencyKey(idempotencyKey).headers,
          ...withIfMatch(rowVersion).headers,
        },
      },
    ),
  listOperationalProjects: (params: OperationalProjectListParams = {}) =>
    api.get<OperationalProjectListResponse>("/operational-projects", { params }),
  suggestOperationalProjectCode: () =>
    api.get<OperationalProjectCodeSuggestionResponse>("/operational-projects/code-suggestion"),
  getProjectReports: (params: ProjectReportFilters = {}) =>
    api.get<ProjectReportResponse>("/reports/projects", { params }),
  exportProjectReports: (params: ProjectReportExportParams) =>
    api.get<Blob>("/reports/projects/export", { params, responseType: "blob" }),
  getOperationalProject: (id: number) =>
    api.get<OperationalProjectResponse>(`/operational-projects/${id}`),
  getProjectSchedule: (projectId: number) =>
    api.get<ProjectScheduleResponse>(`/operational-projects/${projectId}/master-schedule`),
  getProjectScheduleProgress: (projectId: number, signal?: AbortSignal) =>
    api.get<ProjectScheduleProgressResponse>(
      `/operational-projects/${projectId}/master-schedule/progress`,
      { signal },
    ),
  getProjectScheduleLinkedWork: (
    projectId: number,
    version: number,
    nodeId: string,
    signal: AbortSignal,
  ) =>
    api.get<ProjectScheduleLinkedWorkResponse[]>(
      `/operational-projects/${projectId}/master-schedule/progress/${version}/items/${nodeId}/work`,
      { signal },
    ),
  previewProjectScheduleForAction: (
    projectId: number,
    revisionId: number,
    action: "Submit" | "Publish",
    recipientUserId?: number,
  ) =>
    api.get<ProjectScheduleEmailPreviewResponse>(
      `/operational-projects/${projectId}/master-schedule/revisions/${revisionId}/email-preview`,
      { params: { action, recipientUserId } },
    ),
  importProjectSchedule: (projectId: number, file: File) => {
    const formData = new FormData();
    formData.append("file", file);
    return api.post<ProjectScheduleImportResponse>(
      `/operational-projects/${projectId}/master-schedule/import`,
      formData,
    );
  },
  downloadProjectScheduleTemplate: (projectId: number, language: string) =>
    api.get<Blob>(`/operational-projects/${projectId}/master-schedule/import-template`, {
      params: { language },
      responseType: "blob",
    }),
  createProjectScheduleRevision: (projectId: number, body: SaveProjectScheduleRevisionRequest) =>
    api.post<ProjectScheduleResponse>(
      `/operational-projects/${projectId}/master-schedule/revisions`,
      body,
      withIdempotencyKey(randomId()),
    ),
  updateProjectScheduleRevision: (
    projectId: number,
    revisionId: number,
    body: SaveProjectScheduleRevisionRequest,
  ) =>
    api.put<ProjectScheduleResponse>(
      `/operational-projects/${projectId}/master-schedule/revisions/${revisionId}`,
      body,
      withIdempotencyKey(randomId()),
    ),
  submitProjectScheduleRevision: (
    projectId: number,
    revisionId: number,
    approverUserId: number,
    rowVersion: string,
    previewToken: string,
  ) =>
    api.post<ProjectScheduleResponse>(
      `/operational-projects/${projectId}/master-schedule/revisions/${revisionId}/submit`,
      { approverUserId, rowVersion, previewToken },
      withIdempotencyKey(randomId()),
    ),
  reviewProjectScheduleRevision: (
    projectId: number,
    revisionId: number,
    decision: "Approve" | "Reject",
    comment: string,
    rowVersion: string,
    previewToken?: string,
  ) =>
    api.post<ProjectScheduleResponse>(
      `/operational-projects/${projectId}/master-schedule/revisions/${revisionId}/review`,
      { decision, comment, rowVersion, previewToken },
      withIdempotencyKey(randomId()),
    ),
  getConstructionPreparation: (projectId: number) =>
    api.get<ConstructionPreparationResponse>(
      `/operational-projects/${projectId}/construction/preparation`,
    ),
  updateConstructionPreparation: (projectId: number, body: UpdateConstructionPreparationRequest) =>
    api.put<ConstructionPreparationResponse>(
      `/operational-projects/${projectId}/construction/preparation`,
      body,
      {
        headers: {
          ...withIdempotencyKey(randomId()).headers,
          ...(body.rowVersion ? withIfMatch(body.rowVersion).headers : {}),
        },
      },
    ),
  evaluateConstructionReadiness: (projectId: number, rowVersion: string) =>
    api.post<ConstructionPreparationResponse>(
      `/operational-projects/${projectId}/construction/readiness/evaluate`,
      { rowVersion },
      {
        headers: {
          ...withIdempotencyKey(randomId()).headers,
          ...withIfMatch(rowVersion).headers,
        },
      },
    ),
  startConstruction: (projectId: number, rowVersion: string) =>
    api.post<ConstructionPreparationResponse>(
      `/operational-projects/${projectId}/construction/readiness/start`,
      { rowVersion },
      {
        headers: {
          ...withIdempotencyKey(randomId()).headers,
          ...withIfMatch(rowVersion).headers,
        },
      },
    ),
  listConstructionResourceRequests: (projectId: number, params?: ConstructionProjectPageParams) =>
    api.get<ConstructionResourceRequestResponse[]>(
      `/operational-projects/${projectId}/construction/resource-requests`,
      { params },
    ),
  listConstructionProcurement: (projectId: number, params?: { type?: string; state?: string }) =>
    api.get<ConstructionProcurementResponse[]>(
      `/operational-projects/${projectId}/procurement/construction-resources`,
      { params },
    ),
  listConstructionProcurementContracts: (projectId: number) =>
    api.get<{ id: number; contractNumber: string; status: string }[]>(
      `/operational-projects/${projectId}/procurement/construction-resources/contracts`,
    ),
  listConstructionSupplyDocuments: (projectId: number) =>
    api.get<{ id: number; originalFileName: string }[]>(
      `/operational-projects/${projectId}/procurement/construction-resources/documents`,
    ),
  createConstructionProcurementContract: (
    projectId: number,
    body: { vendorId: number; type: ContractType; value: number; scopeOfWork: string | null },
    idempotencyKey: string,
  ) =>
    api.post<ContractResponse>(
      `/operational-projects/${projectId}/procurement/construction-resources/contracts`,
      body,
      withIdempotencyKey(idempotencyKey),
    ),
  linkConstructionProcurementContract: (
    projectId: number,
    id: number,
    contractId: number,
    rowVersion: string,
  ) =>
    postIdempotent<ConstructionProcurementResponse>(
      `/operational-projects/${projectId}/procurement/construction-resources/${id}/contract`,
      { contractId, rowVersion },
    ),
  confirmConstructionSupply: (
    projectId: number,
    id: number,
    documentId: number,
    rowVersion: string,
  ) =>
    postIdempotent<ConstructionProcurementResponse>(
      `/operational-projects/${projectId}/procurement/construction-resources/${id}/supply`,
      { documentId, rowVersion },
    ),
  getConstructionResourceReferenceData: (projectId: number) =>
    api.get<ConstructionResourceReferenceDataResponse>(
      `/operational-projects/${projectId}/construction/resource-references`,
    ),
  createConstructionResourceRequest: (projectId: number, body: CreateConstructionResourceRequest) =>
    postIdempotent<ConstructionResourceRequestResponse>(
      `/operational-projects/${projectId}/construction/resource-requests`,
      body,
    ),
  updateConstructionResourceRequest: (
    projectId: number,
    id: number,
    body: UpdateConstructionResourceRequest,
  ) =>
    api.put<ConstructionResourceRequestResponse>(
      `/operational-projects/${projectId}/construction/resource-requests/${id}`,
      body,
      withIfMatch(body.rowVersion),
    ),
  exportConstructionResourceSlip: (projectId: number, id: number) =>
    api.get<Blob>(
      `/operational-projects/${projectId}/construction/resource-requests/${id}/slip`,
      { responseType: "blob" },
    ),

  constructionResourceApprovalCandidates: (projectId: number, id: number) =>
    api.get<QuoteApprovalChainStep[]>(
      `/operational-projects/${projectId}/construction/resource-requests/${id}/approval-candidates`,
    ),
  constructionResourceBoqExcess: (projectId: number, id: number) =>
    api.get<BoqExcessRow[]>(
      `/operational-projects/${projectId}/construction/resource-requests/${id}/boq-excess`,
    ),
  submitConstructionResourceRequest: (
    projectId: number,
    id: number,
    rowVersion: string,
    approverUserIds?: number[],
    confirmedBoqSplit?: ConfirmedBoqSplit,
    reason?: string,
  ) =>
    postIdempotent<ConstructionResourceRequestResponse>(
      `/operational-projects/${projectId}/construction/resource-requests/${id}/submit`,
      { rowVersion, approverUserIds, confirmedBoqSplit, reason },
    ),
  reviewConstructionResourceApproval: (
    projectId: number,
    id: number,
    rowVersion: string,
    stage: "site-check" | "decision",
    approved: boolean,
    reason: string,
  ) =>
    postIdempotent<ConstructionResourceRequestResponse>(
      `/operational-projects/${projectId}/construction/resource-requests/${id}/${stage}`,
      { approved, reason: reason || undefined, rowVersion },
    ),
  decideConstructionResourceRequest: (
    projectId: number,
    id: number,
    approved: boolean,
    reason: string,
    rowVersion: string,
  ) =>
    postIdempotent<ConstructionResourceRequestResponse>(
      `/operational-projects/${projectId}/construction/resource-requests/${id}/cm-decision`,
      { approved, reason, rowVersion },
    ),
  listRequiredQaQcTemplates: (projectId: number) =>
    api.get<RequiredQaQcTemplateResponse[]>(
      `/operational-projects/${projectId}/construction/qa-qc/required-templates`,
    ),
  addRequiredQaQcTemplates: (projectId: number, templateIds: number[]) =>
    postIdempotent<RequiredQaQcTemplateResponse[]>(
      `/operational-projects/${projectId}/construction/qa-qc/required-templates`,
      { templateIds },
    ),
  changeRequiredQaQcTemplate: (
    projectId: number,
    id: number,
    action: RequiredQaQcTemplateAction,
    body: { rowVersion: string; reason?: string },
  ) =>
    postIdempotent<{ id: number }>(
      `/operational-projects/${projectId}/construction/qa-qc/required-templates/${id}/${action}`,
      body,
    ),
  listQaQcTemplates: (projectId: number) =>
    api.get<QaQcTemplateResponse[]>(
      `/operational-projects/${projectId}/construction/qa-qc/templates`,
    ),
  createQaQcTemplate: (projectId: number, body: CreateQaQcTemplateRequest) =>
    postIdempotent<QaQcTemplateResponse>(
      `/operational-projects/${projectId}/construction/qa-qc/templates`,
      body,
    ),
  publishQaQcTemplate: (projectId: number, id: number, rowVersion: string) =>
    postIdempotent<QaQcTemplateResponse>(
      `/operational-projects/${projectId}/construction/qa-qc/templates/${id}/publish`,
      { rowVersion },
    ),
  getQaQcTemplateDeletionImpact: (projectId: number, id: number) =>
    api.get<DeletionImpactResponse>(
      `/operational-projects/${projectId}/construction/qa-qc/templates/${id}/deletion-impact`,
    ),
  deleteQaQcTemplate: (projectId: number, id: number, body: ConfirmDeletionRequest) =>
    api.delete(`/operational-projects/${projectId}/construction/qa-qc/templates/${id}`, {
      headers: withIdempotencyKey(randomId()).headers,
      data: body,
    }),
  listQaQcDossiers: (projectId: number, params?: ConstructionProjectPageParams) =>
    api.get<QaQcDossierResponse[]>(
      `/operational-projects/${projectId}/construction/qa-qc/dossiers`,
      { params },
    ),
  createQaQcDossier: (projectId: number, body: CreateQaQcDossierRequest) =>
    postIdempotent<QaQcDossierResponse>(
      `/operational-projects/${projectId}/construction/qa-qc/dossiers`,
      body,
    ),
  updateQaQcDossier: (projectId: number, id: number, body: UpdateQaQcDossierRequest) =>
    api.put<QaQcDossierResponse>(
      `/operational-projects/${projectId}/construction/qa-qc/dossiers/${id}`,
      body,
      withIfMatch(body.rowVersion),
    ),
  submitQaQcDossier: (projectId: number, id: number, rowVersion: string) =>
    postIdempotent<QaQcDossierResponse>(
      `/operational-projects/${projectId}/construction/qa-qc/dossiers/${id}/submit`,
      { rowVersion },
    ),
  decideQaQcDossier: (
    projectId: number,
    id: number,
    approved: boolean,
    reason: string,
    rowVersion: string,
  ) =>
    postIdempotent<QaQcDossierResponse>(
      `/operational-projects/${projectId}/construction/qa-qc/dossiers/${id}/cm-decision`,
      { approved, reason, rowVersion },
    ),
  siteCheckQaQcDossier: (
    projectId: number,
    id: number,
    approved: boolean,
    reason: string,
    rowVersion: string,
  ) =>
    postIdempotent<QaQcDossierResponse>(
      `/operational-projects/${projectId}/construction/qa-qc/dossiers/${id}/site-check`,
      { approved, reason, rowVersion },
    ),
  inviteQaQcOwner: (projectId: number, id: number, invitedDate: string, rowVersion: string) =>
    postIdempotent<QaQcDossierResponse>(
      `/operational-projects/${projectId}/construction/qa-qc/dossiers/${id}/owner-invite`,
      { invitedDate, rowVersion },
    ),
  recordQaQcOwnerResult: (
    projectId: number,
    id: number,
    body: QaQcOwnerResultRequest,
    rowVersion: string,
  ) =>
    postIdempotent<QaQcDossierResponse>(
      `/operational-projects/${projectId}/construction/qa-qc/dossiers/${id}/owner-result`,
      { ...body, rowVersion },
    ),
  listConstructionQsBatches: (projectId: number, params?: ConstructionProjectPageParams) =>
    api.get<ConstructionQsBatchResponse[]>(
      `/operational-projects/${projectId}/construction/qs-batches`,
      { params },
    ),
  getConstructionQsReferenceData: (projectId: number) =>
    api.get<ConstructionQsReferenceDataResponse>(
      `/operational-projects/${projectId}/construction/qs-references`,
    ),
  createConstructionQsBatch: (projectId: number, body: CreateConstructionQsBatchRequest) =>
    postIdempotent<ConstructionQsBatchResponse>(
      `/operational-projects/${projectId}/construction/qs-batches`,
      body,
    ),
  updateConstructionQsBatch: (
    projectId: number,
    id: number,
    body: UpdateConstructionQsBatchRequest,
  ) =>
    api.put<ConstructionQsBatchResponse>(
      `/operational-projects/${projectId}/construction/qs-batches/${id}`,
      body,
      withIfMatch(body.rowVersion),
    ),
  getQsApprovalCandidates: (projectId: number, id: number) =>
    api.get<QuoteApprovalChainStep[]>(
      `/operational-projects/${projectId}/construction/qs-batches/${id}/approval-candidates`,
    ),
  submitConstructionQsBatch: (
    projectId: number,
    id: number,
    rowVersion: string,
    approverUserIds: number[],
  ) =>
    postIdempotent<ConstructionQsBatchResponse>(
      `/operational-projects/${projectId}/construction/qs-batches/${id}/submit`,
      { rowVersion, approverUserIds },
    ),
  decideConstructionQsBatch: (
    projectId: number,
    id: number,
    approved: boolean,
    reason: string,
    rowVersion: string,
    pm: boolean,
  ) =>
    postIdempotent<ConstructionQsBatchResponse>(
      `/operational-projects/${projectId}/construction/qs-batches/${id}/${pm ? "pm-decision" : "cm-decision"}`,
      { approved, reason, rowVersion },
    ),
  withdrawConstructionQsBatch: (
    projectId: number,
    id: number,
    rowVersion: string,
    reason: string,
  ) =>
    postIdempotent<ConstructionQsBatchResponse>(
      `/operational-projects/${projectId}/construction/qs-batches/${id}/withdraw`,
      { rowVersion, reason },
    ),
  takeOverConstructionQsBatch: (
    projectId: number,
    id: number,
    rowVersion: string,
    reason: string,
  ) =>
    postIdempotent<ConstructionQsBatchResponse>(
      `/operational-projects/${projectId}/construction/qs-batches/${id}/take-over`,
      { rowVersion, reason },
    ),
  recordQsOwnerDispatch: (projectId: number, id: number, rowVersion: string, note: string) =>
    postIdempotent<ConstructionQsBatchResponse>(
      `/operational-projects/${projectId}/construction/qs-batches/${id}/owner-dispatch`,
      { rowVersion, note },
    ),
  getOperationalProjectTimeline: (id: number) =>
    api.get<OperationalProjectTimelineItem[]>(`/operational-projects/${id}/timeline`),
  getOperationalProjectTeam: (projectId: number, designProjectId?: number) =>
    api.get<OperationalProjectTeamResponse>(`/operational-projects/${projectId}/team`, {
      params: { designProjectId },
    }),
  getOperationalProjectTeamHistory: (projectId: number, designProjectId?: number) =>
    api.get<OperationalProjectTeamHistoryResponse[]>(
      `/operational-projects/${projectId}/team/history`,
      { params: { designProjectId } },
    ),
  getOperationalProjectTeamCandidates: (projectId: number, designProjectId?: number) =>
    api.get<ProjectMemberCandidateResponse[]>(
      `/operational-projects/${projectId}/team/candidates`,
      { params: { designProjectId } },
    ),
  listHseViolations: (projectId: number, params: HseViolationListParams = {}) =>
    api.get<HseViolationListResponse>(`/operational-projects/${projectId}/hse-violations`, {
      params,
    }),
  getHseViolation: (projectId: number, id: number) =>
    api.get<HseViolationResponse>(`/operational-projects/${projectId}/hse-violations/${id}`),
  createHseViolation: (
    projectId: number,
    body: HseViolationFieldsRequest,
    idempotencyKey: string,
  ) =>
    api.post<HseViolationResponse>(
      `/operational-projects/${projectId}/hse-violations`,
      body,
      withIdempotencyKey(idempotencyKey),
    ),
  updateHseViolation: (
    projectId: number,
    id: number,
    body: UpdateHseViolationRequest,
    idempotencyKey: string,
  ) =>
    api.put<HseViolationResponse>(`/operational-projects/${projectId}/hse-violations/${id}`, body, {
      headers: {
        ...withIdempotencyKey(idempotencyKey).headers,
        ...withIfMatch(body.rowVersion).headers,
      },
    }),
  transitionHseViolation: (
    projectId: number,
    id: number,
    action: "report" | "confirm" | "reject" | "remediate" | "cancel" | "close" | "reopen",
    body: TransitionHseViolationRequest,
    idempotencyKey: string,
  ) =>
    api.post<HseViolationResponse>(
      `/operational-projects/${projectId}/hse-violations/${id}/${action}`,
      body,
      {
        headers: {
          ...withIdempotencyKey(idempotencyKey).headers,
          ...withIfMatch(body.rowVersion).headers,
        },
      },
    ),
  recordHseDeclaration: (
    projectId: number,
    id: number,
    body: RecordHseDeclarationRequest,
    idempotencyKey: string,
  ) =>
    api.post<HseViolationResponse>(
      `/operational-projects/${projectId}/hse-violations/${id}/declarations`,
      body,
      withIdempotencyKey(idempotencyKey),
    ),
  resendHseAlert: (projectId: number, id: number, idempotencyKey: string) =>
    api.post<HseViolationResponse>(
      `/operational-projects/${projectId}/hse-violations/${id}/alert`,
      null,
      withIdempotencyKey(idempotencyKey),
    ),
  getHseFines: (projectId: number, id: number) =>
    api.get<HseFine[]>(`/operational-projects/${projectId}/hse-violations/${id}/fines`),
  getHseFineContracts: (projectId: number, id: number) =>
    api.get<HseFineContract[]>(
      `/operational-projects/${projectId}/hse-violations/${id}/fines/contracts`,
    ),
  getHseFineCandidates: (projectId: number, id: number, fineId: number) =>
    api.get<QuoteApprovalChainStep>(
      `/operational-projects/${projectId}/hse-violations/${id}/fines/${fineId}/approval-candidates`,
    ),
  proposeHseFine: (projectId: number, id: number, body: HseFineProposal, key?: string) =>
    postIdempotent<HseFine>(
      `/operational-projects/${projectId}/hse-violations/${id}/fines`,
      body,
      key,
    ),
  actOnHseFine: (
    projectId: number,
    id: number,
    fineId: number,
    action: HseFineAction,
    body: HseFineActionBody,
  ) => {
    // Approving and rejecting share the decision route.
    const decision = action === "approve" || action === "reject";
    return postIdempotent<HseFine>(
      `/operational-projects/${projectId}/hse-violations/${id}/fines/${fineId}/${decision ? "decision" : action}`,
      decision ? { ...body, approved: action === "approve" } : body,
    );
  },
  addHseEvidence: (
    projectId: number,
    id: number,
    file: File,
    round: number,
    kind?: HseViolationEvidence["kind"],
  ) => {
    const body = new FormData();
    body.append("file", file);
    body.append("round", String(round));
    if (kind) body.append("kind", kind);
    return api.post<HseViolationResponse>(
      `/operational-projects/${projectId}/hse-violations/${id}/evidence`,
      body,
    );
  },
  getHseEvidenceContent: (projectId: number, id: number, documentId: number) =>
    api.get<Blob>(
      `/operational-projects/${projectId}/hse-violations/${id}/evidence/${documentId}/content`,
      { responseType: "blob" },
    ),
  correctHseViolation: (
    projectId: number,
    id: number,
    body: CorrectHseViolationRequest,
    idempotencyKey: string,
  ) =>
    api.post<HseViolationResponse>(
      `/operational-projects/${projectId}/hse-violations/${id}/corrections`,
      body,
      {
        headers: {
          ...withIdempotencyKey(idempotencyKey).headers,
          ...withIfMatch(body.rowVersion).headers,
        },
      },
    ),
  addOperationalProjectMember: (
    projectId: number,
    body: UpsertOperationalProjectMemberRequest,
    idempotencyKey: string,
  ) =>
    api.post<OperationalProjectMemberResponse>(
      `/operational-projects/${projectId}/team/members`,
      body,
      withIdempotencyKey(idempotencyKey),
    ),
  updateOperationalProjectMemberDesignPermissions: (
    projectId: number,
    memberId: number,
    body: UpdateDesignProjectMemberPermissionsRequest,
  ) =>
    api.put<OperationalProjectMemberResponse>(
      `/operational-projects/${projectId}/team/members/${memberId}/design-permissions`,
      body,
    ),
  updateOperationalProjectMember: (
    projectId: number,
    memberId: number,
    body: UpsertOperationalProjectMemberRequest,
    idempotencyKey: string,
  ) =>
    api.put<OperationalProjectMemberResponse>(
      `/operational-projects/${projectId}/team/members/${memberId}`,
      body,
      {
        headers: {
          ...withIdempotencyKey(idempotencyKey).headers,
          ...withIfMatch(body.rowVersion).headers,
        },
      },
    ),
  addOperationalProjectAssignment: (
    projectId: number,
    body: UpsertOperationalProjectAssignmentRequest,
    idempotencyKey: string,
  ) =>
    api.post<OperationalProjectAssignmentResponse>(
      `/operational-projects/${projectId}/team/assignments`,
      body,
      withIdempotencyKey(idempotencyKey),
    ),
  updateOperationalProjectAssignment: (
    projectId: number,
    assignmentId: number,
    body: UpsertOperationalProjectAssignmentRequest,
    idempotencyKey: string,
  ) =>
    api.put<OperationalProjectAssignmentResponse>(
      `/operational-projects/${projectId}/team/assignments/${assignmentId}`,
      body,
      {
        headers: {
          ...withIdempotencyKey(idempotencyKey).headers,
          ...withIfMatch(body.rowVersion).headers,
        },
      },
    ),
  listOperationalProjectAssignmentAttachments: (
    projectId: number,
    assignmentId: number,
    designProjectId?: number | null,
  ) =>
    api.get<OperationalProjectAssignmentAttachmentResponse[]>(
      `/operational-projects/${projectId}/team/assignments/${assignmentId}/attachments`,
      { params: designProjectId ? { designProjectId } : undefined },
    ),
  uploadOperationalProjectAssignmentAttachment: (
    projectId: number,
    assignmentId: number,
    file: File,
    key: string,
    designProjectId?: number | null,
  ) => {
    const formData = new FormData();
    formData.append("file", file);
    return api.post<OperationalProjectAssignmentAttachmentResponse>(
      `/operational-projects/${projectId}/team/assignments/${assignmentId}/attachments`,
      formData,
      {
        ...withIdempotencyKey(key),
        params: designProjectId ? { designProjectId } : undefined,
      },
    );
  },
  downloadOperationalProjectAssignmentAttachment: (
    projectId: number,
    assignmentId: number,
    attachmentId: number,
    designProjectId?: number | null,
  ) =>
    api.get<Blob>(
      `/operational-projects/${projectId}/team/assignments/${assignmentId}/attachments/${attachmentId}/content`,
      { responseType: "blob", params: designProjectId ? { designProjectId } : undefined },
    ),
  deleteOperationalProjectAssignmentAttachment: (
    projectId: number,
    assignmentId: number,
    attachmentId: number,
    designProjectId?: number | null,
  ) =>
    api.delete(
      `/operational-projects/${projectId}/team/assignments/${assignmentId}/attachments/${attachmentId}`,
      { params: designProjectId ? { designProjectId } : undefined },
    ),
  listOperationalProjectAssignmentComments: (
    projectId: number,
    assignmentId: number,
    designProjectId?: number | null,
  ) =>
    api.get<OperationalProjectAssignmentCommentResponse[]>(
      `/operational-projects/${projectId}/team/assignments/${assignmentId}/comments`,
      { params: designProjectId ? { designProjectId } : undefined },
    ),
  addOperationalProjectAssignmentComment: (
    projectId: number,
    assignmentId: number,
    body: string,
    designProjectId?: number | null,
  ) =>
    api.post<OperationalProjectAssignmentCommentResponse>(
      `/operational-projects/${projectId}/team/assignments/${assignmentId}/comments`,
      { body },
      { params: designProjectId ? { designProjectId } : undefined },
    ),
  deleteOperationalProjectAssignmentComment: (
    projectId: number,
    assignmentId: number,
    commentId: number,
    designProjectId?: number | null,
  ) =>
    api.delete(
      `/operational-projects/${projectId}/team/assignments/${assignmentId}/comments/${commentId}`,
      { params: designProjectId ? { designProjectId } : undefined },
    ),
  createOperationalProject: (body: CreateOperationalProjectRequest) =>
    api.post<OperationalProjectResponse>("/operational-projects", body),
  updateOperationalProject: (id: number, body: UpdateOperationalProjectRequest) =>
    api.put<OperationalProjectResponse>(`/operational-projects/${id}`, body),
  renameOperationalProject: (
    id: number,
    body: RenameOperationalProjectRequest,
    idempotencyKey: string,
  ) =>
    api.patch<OperationalProjectResponse>(`/operational-projects/${id}/code`, body, {
      headers: {
        ...withIfMatch(body.rowVersion).headers,
        ...withIdempotencyKey(idempotencyKey).headers,
      },
    }),
  retryOperationalProjectDriveRename: (id: number, idempotencyKey: string) =>
    api.post<OperationalProjectResponse>(
      `/operational-projects/${id}/code/drive-retry`,
      {},
      withIdempotencyKey(idempotencyKey),
    ),
  ensureOperationalProjectDriveFolders: (id: number) =>
    api.post<OperationalProjectResponse>(`/operational-projects/${id}/drive-folders`, {}),
  reopenOperationalProject: (
    id: number,
    body: ReopenOperationalProjectRequest,
    idempotencyKey: string,
  ) =>
    api.post<OperationalProjectResponse>(`/operational-projects/${id}/reopen`, body, {
      headers: {
        ...withIfMatch(body.rowVersion).headers,
        ...withIdempotencyKey(idempotencyKey).headers,
      },
    }),
  getOperationalProjectDeletionImpact: (id: number) =>
    api.get<DeletionImpactResponse>(`/operational-projects/${id}/deletion-impact`),
  deleteOperationalProject: (id: number, body: ConfirmDeletionRequest) =>
    api.delete<HardDeleteOperationResult | null>(`/operational-projects/${id}`, {
      ...withIfMatch(body.rowVersion),
      data: body,
    }),
  getKpiConfiguration: () => api.get<KpiConfigurationResponse>("/kpi/configuration"),
  listKpiEligibleUsers: (params?: { year: number; month: number }) =>
    api.get<KpiUserOptionResponse[]>("/kpi/eligible-users", { params }),
  calculateAllKpi: (year: number, month: number) =>
    api.post<KpiCalculateAllResponse>(`/kpi/periods/${year}/${month}/calculate-all`),
  updateKpiSettings: (body: UpdateKpiSettingsRequest) =>
    api.put<KpiSettingsResponse>("/kpi/settings", body, {
      headers: withIfMatch(body.rowVersion).headers,
    }),
  saveKpiCatalogueItem: (body: SaveKpiCatalogueItemRequest) =>
    api.put<KpiConfigurationResponse>("/kpi/catalogue", body),
  updateKpiPosition: (id: number, body: UpdateKpiPositionRequest) =>
    api.put<KpiPositionResponse>(`/kpi/positions/${id}`, body, {
      headers: withIfMatch(body.rowVersion).headers,
    }),
  updateKpiManagerCriteria: (body: {
    criteria: { id: number; weight: number; isActive: boolean; rowVersion: string }[];
  }) => api.put<KpiManagerCriterionResponse[]>("/kpi/manager-criteria", body),
  saveKpiReview: (
    year: number,
    month: number,
    body: {
      userId: number;
      scores: { code: string; score: number }[];
      comment?: string | null;
      rowVersion?: string | null;
    },
  ) => api.put<KpiDashboardResponse>(`/kpi/periods/${year}/${month}/review`, body),
  getKpiLockReadiness: (year: number, month: number) =>
    api.get<KpiLockReadinessResponse>(`/kpi/periods/${year}/${month}/lock-readiness`),
  lockAllKpiPeriods: (year: number, month: number, body: { note: string }) =>
    api.post<KpiLockAllResponse>(`/kpi/periods/${year}/${month}/lock-all`, body),
  calculateKpi: (body: { year: number; month: number; userId?: number }, idempotencyKey: string) =>
    api.post<KpiDashboardResponse>("/kpi/calculate", body, withIdempotencyKey(idempotencyKey)),
  getKpiDashboard: (params: { year: number; month: number; userId?: number }) =>
    api.get<KpiDashboardResponse>("/kpi/dashboard", { params }),
  lockKpiPeriod: (
    year: number,
    month: number,
    body: { userId?: number; note: string; rowVersion: string },
  ) =>
    api.post<KpiDashboardResponse>(`/kpi/periods/${year}/${month}/lock`, body, {
      headers: withIfMatch(body.rowVersion).headers,
    }),
  requestKpiExclusion: (
    year: number,
    month: number,
    body: {
      userId: number;
      indicatorCode: string;
      recordType: string;
      recordId: number;
      reasonCode: string;
      note: string;
    },
  ) => api.post<KpiDashboardResponse>(`/kpi/periods/${year}/${month}/exclusions`, body),
  getKpiExclusion: (id: number) => api.get<KpiExclusionDecisionResponse>(`/kpi/exclusions/${id}`),
  decideKpiExclusion: (id: number, body: { approve: boolean; note: string }) =>
    api.post<KpiDashboardResponse>(`/kpi/exclusions/${id}/decide`, body),
  fileKpiComplaint: (year: number, month: number, body: { content: string }) =>
    api.post<KpiDashboardResponse>(`/kpi/periods/${year}/${month}/complaints`, body),
  resolveKpiComplaint: (id: number, body: { resolution: string }) =>
    api.post<KpiDashboardResponse>(`/kpi/complaints/${id}/resolve`, body),
  exportKpi: (params: { year: number; month: number; userId?: number }) =>
    api.get<Blob>("/kpi/export", { params, responseType: "blob" }),
  listProjectDocumentCategories: (projectId: number) =>
    api.get<ProjectDocumentCategoryResponse[]>("/operational-projects/document-categories", {
      params: { projectId },
    }),
  listProjectDocuments: (projectId: number, designProjectId?: number) =>
    api.get<ProjectDocumentResponse[]>(`/operational-projects/${projectId}/documents`, {
      params: designProjectId ? { designProjectId } : undefined,
    }),
  uploadProjectDocument: (
    projectId: number,
    file: File,
    category: string,
    idempotencyKey: string,
    source?: { module: string; entityType: string; recordId: number },
  ) => {
    const formData = new FormData();
    formData.append("file", file);
    formData.append("category", category);
    if (source) {
      formData.append("sourceModule", source.module);
      formData.append("sourceEntityType", source.entityType);
      formData.append("sourceRecordId", String(source.recordId));
    }
    return api.post<ProjectDocumentResponse>(
      `/operational-projects/${projectId}/documents`,
      formData,
      withIdempotencyKey(idempotencyKey),
    );
  },
  downloadProjectDocument: (projectId: number, documentId: number) =>
    api.get<Blob>(`/operational-projects/${projectId}/documents/${documentId}/content`, {
      responseType: "blob",
    }),
  deleteProjectDocument: (projectId: number, documentId: number) =>
    api.delete(`/operational-projects/${projectId}/documents/${documentId}`),
  verifyProjectDocument: (projectId: number, documentId: number) =>
    api.post<ProjectDocumentResponse>(
      `/operational-projects/${projectId}/documents/${documentId}/verify`,
    ),
  retryProjectDocument: (projectId: number, documentId: number) =>
    api.post<ProjectDocumentResponse>(
      `/operational-projects/${projectId}/documents/${documentId}/retry`,
    ),
  classifyProjectDocument: (projectId: number, documentId: number, category: string) =>
    api.post<ProjectDocumentResponse>(
      `/operational-projects/${projectId}/documents/${documentId}/classify`,
      { category },
    ),
  getProjectClosure: (projectId: number, gate: ProjectClosureGate) =>
    api.get<ProjectClosureResponse>(`/operational-projects/${projectId}/closure`, {
      params: { gate },
    }),
  listProjectClosureApprovers: (projectId: number) =>
    api.get<ClosureApproverResponse[]>(`/operational-projects/${projectId}/closure/approvers`),
  submitProjectClosure: (
    projectId: number,
    body: {
      gate: ProjectClosureGate;
      approverUserId: number;
      note?: string;
      lessonsLearned?: string;
    },
  ) =>
    api.post<ProjectClosureResponse>(
      `/operational-projects/${projectId}/closure/submit`,
      body,
      withIdempotencyKey(randomId()),
    ),
  decideProjectClosure: (
    projectId: number,
    gateId: number,
    body: { approve: boolean; note?: string; rowVersion: string },
  ) =>
    api.post<ProjectClosureResponse>(
      `/operational-projects/${projectId}/closure/${gateId}/decision`,
      body,
      withIdempotencyKey(randomId()),
    ),
  warrantyReminderDays: () =>
    api.get<{ days: number; max: number }>("/site-settings/warranty-reminder"),
  setWarrantyReminderDays: (days: number) =>
    api.put<{ days: number; max: number }>("/site-settings/warranty-reminder", { days }),
  equipmentReminderDays: () =>
    api.get<{ days: number; max: number }>("/site-settings/equipment-reminder"),
  resourceRequestLeadDays: () => api.get<DaysSetting>("/site-settings/resource-request-lead"),
  setResourceRequestLeadDays: (days: number) =>
    api.put<DaysSetting>("/site-settings/resource-request-lead", { days }),
  setEquipmentReminderDays: (days: number) =>
    api.put<{ days: number; max: number }>("/site-settings/equipment-reminder", { days }),
  archiveRetentionDays: () =>
    api.get<{ days: number; max: number }>("/site-settings/archive-retention"),
  setArchiveRetentionDays: (days: number) =>
    api.put<{ days: number; max: number }>("/site-settings/archive-retention", { days }),
  resolveProjectDocumentKeepBoth: (projectId: number, documentId: number) =>
    api.post<ProjectDocumentResponse>(
      `/operational-projects/${projectId}/documents/${documentId}/resolve-conflict`,
      {
        confirmKeepBoth: true,
      },
    ),
};
