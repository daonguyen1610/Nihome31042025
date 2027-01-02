import type { QuoteApprovalChainStep } from "./types/quotes";
import type { ProjectScheduleEmailPreviewResponse } from "./types/content";
import type { BoqExcessRow, ConfirmedBoqSplit } from "./types/procurement";
import type { TaskPriorityChangeResponse } from "@/services/admin/types/taskPriority";
import type { TaskPriority } from "@/lib/taskPriority";
import type { PersonIdentity } from "@/lib/people";
import type { BoqCeilingMode } from "./types/contracts";
import type { WorkPackageApprovalPreview, WorkPackageApprovalRecipients } from "./types/content";
import api from "@/lib/api";
import type { UploadOwner } from "@/lib/chunkedUpload";
import { recordArchiveApi } from "./recordArchiveApi";
import { withIdempotencyKey } from "@/lib/api";
import { withIfMatch } from "@/lib/api";
import type {
  ConfirmDeletionRequest,
  DeletionImpactResponse,
  OperationalProjectStatus,
} from "./types/operationalProjects";
import type {
  ConstructionTaskListParams,
  ConstructionTaskListResponse,
  ConstructionTaskDrawingsResponse,
  ConstructionTaskResponse,
  CreateConstructionTaskRequest,
  UpdateConstructionTaskRequest,
  UpdateConstructionTaskProgressRequest,
} from "./types/constructionTasks";
import type {
  SiteDiaryListParams,
  SiteDiaryListResponse,
  SiteDiaryPhoto,
  SiteDiaryReport,
  SiteDiaryResponse,
  CreateSiteDiaryRequest,
  UpdateSiteDiaryRequest,
  BulkArchiveSiteDiariesRequest,
  SiteDiaryBulkArchiveResponse,
} from "./types/siteDiaries";
import type {
  PunchItemListParams,
  PunchItemListResponse,
  PunchItemResponse,
  CreatePunchItemRequest,
  UpdatePunchItemRequest,
  TransitionPunchStatusRequest,
  PunchEvidenceResponse,
  PunchPinPosition,
} from "./types/punchList";
import type {
  CostPlanReport,
  ProcurementWorkspaceResponse,
  MaterialRequestListParams,
  MaterialRequestListResponse,
  ProjectBoqRevisionListParams,
  ProjectBoqRevisionListResponse,
  ProjectBoqRevisionResponse,
  ProjectBoqRevisionRequest,
  BoqForecastEntry,
  BoqForecastRequest,
  BoqLineForecast,
  BoqLibraryTemplate,
  BoqLibrarySheetOutline,
  BoqTemplateResponse,
  ProjectBoqWorkbookPreviewResponse,
  WorkPackageBoqWorkbook,
  BoqLines,
  MaterialRequestUpsertRequest,
  MaterialRequestResponse,
  MaterialRequestDetailResponse,
  MaterialAlertListParams,
  MaterialAlertListResponse,
  MaterialAlertResponse,
  ProcurementContractLineRequest,
  ProcurementContractLineResponse,
  WarehouseTransactionListParams,
  WarehouseTransactionListResponse,
  WarehouseReceiptDetailResponse,
  WarehouseReceiptUpsertRequest,
  WarehouseReceiptResponse,
  WarehouseIssueDetailResponse,
  WarehouseIssueUpsertRequest,
  WarehouseIssueResponse,
  VendorRatingUpsertRequest,
  VendorRatingResponse,
} from "./types/procurement";
import type {
  PaymentReferencesResponse,
  PaymentBatchApproverResponse,
  PaymentBatchBoardResponse,
  PaymentBatchResponse,
  PaymentRequestResponse,
  PaymentRequestUpsertRequest,
  AccountingPeriodResponse,
  AccountingCorrectionResponse,
  AccountingCorrectionUpsertRequest,
  AcceptanceRecordListParams,
  AcceptanceRecordListResponse,
  AcceptanceRecordResponse,
  CreateAcceptanceRecordRequest,
  UpdateAcceptanceRecordRequest,
  TransitionAcceptanceStatusRequest,
  CashFlowProject,
  AccountingLayout,
  CashFlowReport,
  ProfitProject,
  ProfitReport,
  ProjectCostReport,
  CashOpeningResponse,
  ContractReceiptResponse,
  RecordReceiptRequest,
} from "./types/finance";
import type {
  AsBuiltDocumentListParams,
  AsBuiltDocumentListResponse,
  AsBuiltDocumentResponse,
  CreateAsBuiltDocumentRequest,
  UpdateAsBuiltDocumentRequest,
  TransitionAsBuiltStatusRequest,
} from "./types/asBuilt";
import type {
  HandoverRecordListParams,
  HandoverRecordListResponse,
  HandoverRecordResponse,
  CreateHandoverRecordRequest,
  UpdateHandoverRecordRequest,
  TransitionHandoverStatusRequest,
} from "./types/handover";
import { postIdempotent, uploadBusinessDocument } from "./helpers";
import { randomId } from "@/lib/randomId";

export interface ConstructionBoqComparisonLine {
  itemCode: string;
  description: string;
  unit: string;
  original: number;
  current: number;
  uncountedVo: number;
  doneInMonth: number;
  doneToDate: number;
  waitingVo: number;
  percent: number | null;
  percentOfOriginal: number | null;
  overBoq: boolean;
  issue: "NotInBoq" | "NoQuantity" | "NoPrice" | null;
  batches: { id: number; code: string; periodTo: string; quantity: number; waitingVo: number }[];
  planInMonth: number | null;
  planToDate: number | null;
  planTotal: number | null;
  planPercent: number | null;
  variance: number | null;
}

export interface ConstructionBoqComparisonMonth {
  month: string;
  planPercent: number | null;
  donePercent: number | null;
  variance: number | null;
  allPercent: number | null;
  planValue: number | null;
  doneValue: number | null;
  backdated: boolean;
}

export interface QuantityPlanCell {
  itemCode: string;
  unit: string;
  month: string;
  quantity: number;
}

export interface QuantityPlanVersion {
  id: number;
  version: number;
  status: "Draft" | "PendingApproval" | "Published" | "Discarded";
  reason: string | null;
  decisionNote: string | null;
  submittedByName: string | null;
  approverName: string | null;
  submittedAt: string | null;
  publishedAt: string | null;
  rowVersion: string;
  canDecide: boolean;
  unmatchedCellCount: number;
  cells: QuantityPlanCell[];
}

export interface QuantityPlanResponse {
  contractId: number;
  canManage: boolean;
  isProjectManager: boolean;
  lockedBeforeMonth: string | null;
  approverName: string | null;
  published: QuantityPlanVersion | null;
  open: QuantityPlanVersion | null;
  history: QuantityPlanVersion[];
  projectClosed: boolean;
}

export type QuantityPlanEmailPreview = ProjectScheduleEmailPreviewResponse;

const quantityPlanUrl = (projectId: number, id?: number) =>
  `/operational-projects/${projectId}/construction/quantity-plan${id ? `/${id}` : ""}`;

export interface ConstructionBoqComparisonResponse {
  groups: { contractId: number; code: string | null }[];
  contractId: number;
  month: string;
  state: "NoApprovedBoq" | "NoData" | "Ready";
  baselineFrozen: boolean;
  planVersion: number | null;
  planPercent: number | null;
  planDonePercent: number | null;
  planVariance: number | null;
  unplannedLineCount: number;
  months: ConstructionBoqComparisonMonth[];
  originalValue: number | null;
  percent: number | null;
  excludedLineCount: number;
  pendingCmBatchCount: number;
  unassignedBatchCount: number;
  showMoney: boolean;
  currentValue: number | null;
  certifiedValue: number | null;
  lines: ConstructionBoqComparisonLine[];
}

export const acceptanceArchiveApi =
  recordArchiveApi<AcceptanceRecordResponse>("/acceptance-records");

export const asBuiltArchiveApi = recordArchiveApi<AsBuiltDocumentResponse>("/as-built-documents");
export const handoverArchiveApi = recordArchiveApi<HandoverRecordResponse>("/handover-records");

export const taskArchiveApi = recordArchiveApi("/construction-tasks");
export const punchArchiveApi = recordArchiveApi("/punch-items");
export const siteOperationsArchiveApi = (projectId: number, path: string) =>
  recordArchiveApi(`/operational-projects/${projectId}/construction/${path}`);
export const hseArchiveApi = (projectId: number) =>
  recordArchiveApi(`/operational-projects/${projectId}/hse-violations`);

export type SitePreparationDocumentKind = "site-organization" | "safety-plan";

export const constructionApi = {
  listSafetyProjects: (params: {
    projectId?: number;
    page: number;
    pageSize: number;
    search?: string;
    status?: string;
  }) =>
    api.get<{
      items: {
        id: number;
        code: string;
        name: string;
        status: OperationalProjectStatus;
        updatedAt: string;
      }[];
      total: number;
      page: number;
      pageSize: number;
    }>("/operational-projects/safety-directory", { params }),
  getSitePreparationDocument: (projectId: number, kind: SitePreparationDocumentKind) =>
    api.get<{ fileName: string | null; canOpen: boolean; approved: boolean | null }>(
      `/operational-projects/${projectId}/construction/${kind}`,
    ),
  openSitePreparationDocument: (projectId: number, kind: SitePreparationDocumentKind) =>
    api.get<Blob>(`/operational-projects/${projectId}/construction/${kind}/content`, {
      responseType: "blob",
    }),
  getQuantityPlan: (
    projectId: number,
    params: { contractId?: number; versionId?: number },
    signal?: AbortSignal,
  ) => api.get<QuantityPlanResponse>(quantityPlanUrl(projectId), { params, signal }),
  saveQuantityPlan: (
    projectId: number,
    body: {
      contractId: number;
      rowVersion?: string;
      entries: (Omit<QuantityPlanCell, "quantity"> & { quantity: number | null })[];
    },
  ) => api.put<QuantityPlanVersion>(quantityPlanUrl(projectId), body),
  previewQuantityPlanEmail: (projectId: number, id: number) =>
    api.get<QuantityPlanEmailPreview>(`${quantityPlanUrl(projectId, id)}/email-preview`),
  submitQuantityPlan: (
    projectId: number,
    id: number,
    body: { rowVersion: string; reason: string; previewToken: string },
  ) => api.post<QuantityPlanVersion>(`${quantityPlanUrl(projectId, id)}/submit`, body),
  withdrawQuantityPlan: (projectId: number, id: number, rowVersion: string) =>
    api.post<QuantityPlanVersion>(`${quantityPlanUrl(projectId, id)}/withdraw`, { rowVersion }),
  discardQuantityPlan: (projectId: number, id: number, rowVersion: string) =>
    api.post<QuantityPlanVersion>(`${quantityPlanUrl(projectId, id)}/discard`, { rowVersion }),
  decideQuantityPlan: (
    projectId: number,
    id: number,
    body: { rowVersion: string; approve: boolean; note?: string },
  ) => api.post<QuantityPlanVersion>(`${quantityPlanUrl(projectId, id)}/decision`, body),
  getConstructionBoqComparison: (
    projectId: number,
    params: { contractId?: number; month?: string },
    signal?: AbortSignal,
  ) =>
    api.get<ConstructionBoqComparisonResponse>(
      `/operational-projects/${projectId}/construction/boq-comparison`,
      { params, signal },
    ),
  getConstructionAssigneeIds: (
    module: "construction-tasks" | "punch-items" | "handover-records",
    operationalProjectId: number | null | undefined,
    designProjectId: number | null | undefined,
  ) =>
    api.get<number[]>(`/${module}/assignable-users`, {
      params: {
        operationalProjectId: operationalProjectId ?? undefined,
        designProjectId: designProjectId ?? undefined,
      },
    }),
  listConstructionTasks: (params: ConstructionTaskListParams = {}) => {
    const q = new URLSearchParams();
    if (params.archived) q.append("archived", "true");
    if (params.operationalProjectId != null)
      q.append("operationalProjectId", String(params.operationalProjectId));
    if (params.designProjectId != null) q.append("designProjectId", String(params.designProjectId));
    if (params.ownerUserId != null) q.append("ownerUserId", String(params.ownerUserId));
    if (params.status) q.append("status", params.status);
    if (params.priority) q.append("priority", params.priority);
    if (params.search) q.append("search", params.search);
    if (params.overdueOnly) q.append("overdueOnly", "true");
    if (params.page) q.append("page", String(params.page));
    if (params.pageSize) q.append("pageSize", String(params.pageSize));
    const qs = q.toString();
    return api.get<ConstructionTaskListResponse>(`/construction-tasks${qs ? `?${qs}` : ""}`);
  },
  getConstructionTaskDrawings: (id: number) =>
    api.get<ConstructionTaskDrawingsResponse>(`/construction-tasks/${id}/drawings`),
  setConstructionTaskDrawings: (
    id: number,
    body: { version: string; ifcReleaseItemIds: number[] },
  ) => api.put<ConstructionTaskDrawingsResponse>(`/construction-tasks/${id}/drawings`, body),
  getConstructionTaskDrawingContent: (id: number, itemId: number) =>
    api.get<Blob>(`/construction-tasks/${id}/drawings/${itemId}/content`, { responseType: "blob" }),
  getConstructionTask: (id: number) =>
    api.get<ConstructionTaskResponse>(`/construction-tasks/${id}`),
  createConstructionTask: (body: CreateConstructionTaskRequest) =>
    api.post<ConstructionTaskResponse>("/construction-tasks", body),
  updateConstructionTask: (id: number, body: UpdateConstructionTaskRequest) =>
    api.put<ConstructionTaskResponse>(`/construction-tasks/${id}`, body),
  updateConstructionTaskProgress: (id: number, body: UpdateConstructionTaskProgressRequest) =>
    api.patch<ConstructionTaskResponse>(`/construction-tasks/${id}/progress`, body),
  setConstructionTaskPriority: (id: number, priority: TaskPriority, reason: string) =>
    api.put<ConstructionTaskResponse>(`/construction-tasks/${id}/priority`, { priority, reason }),
  getConstructionTaskPriorityHistory: (id: number) =>
    api
      .get<TaskPriorityChangeResponse[]>(`/construction-tasks/${id}/priority-history`)
      .then((response) => response.data),
  listSiteDiaries: (params: SiteDiaryListParams = {}) => {
    const q = new URLSearchParams();
    if (params.archived != null) q.append("archived", String(params.archived));
    if (params.operationalProjectId != null)
      q.append("operationalProjectId", String(params.operationalProjectId));
    if (params.designProjectId != null) q.append("designProjectId", String(params.designProjectId));
    if (params.weatherCode) q.append("weatherCode", params.weatherCode);
    if (params.status) q.append("status", params.status);
    if (params.dateFrom) q.append("dateFrom", params.dateFrom);
    if (params.dateTo) q.append("dateTo", params.dateTo);
    if (params.search) q.append("search", params.search);
    if (params.page) q.append("page", String(params.page));
    if (params.pageSize) q.append("pageSize", String(params.pageSize));
    const qs = q.toString();
    return api.get<SiteDiaryListResponse>(`/site-diaries${qs ? `?${qs}` : ""}`);
  },
  getSiteDiaryReport: (operationalProjectId: number, period: "week" | "month", anchor: string) =>
    api.get<SiteDiaryReport>("/site-diaries/report", {
      params: { operationalProjectId, period, anchor },
    }),
  uploadSiteDiaryPhoto: (id: number, form: FormData) =>
    api.post<SiteDiaryPhoto>(`/site-diaries/${id}/photos`, form),
  removeSiteDiaryPhoto: (id: number, photoId: number) =>
    api.delete(`/site-diaries/${id}/photos/${photoId}`),
  getSiteDiaryPhoto: (id: number, photoId: number) =>
    api.get<Blob>(`/site-diaries/${id}/photos/${photoId}/content`, { responseType: "blob" }),
  getSiteDiary: (id: number) => api.get<SiteDiaryResponse>(`/site-diaries/${id}`),
  createSiteDiary: (body: CreateSiteDiaryRequest) =>
    api.post<SiteDiaryResponse>("/site-diaries", body),
  updateSiteDiary: (id: number, body: UpdateSiteDiaryRequest) =>
    api.put<SiteDiaryResponse>(`/site-diaries/${id}`, body),
  submitSiteDiary: (id: number) => api.post<SiteDiaryResponse>(`/site-diaries/${id}/submit`),
  confirmSiteDiary: (id: number) => api.post<SiteDiaryResponse>(`/site-diaries/${id}/confirm`),
  reopenSiteDiary: (id: number) => api.post<SiteDiaryResponse>(`/site-diaries/${id}/reopen`),
  archiveSiteDiary: (id: number, reason: string) =>
    api.post(`/site-diaries/${id}/archive`, { reason }),
  bulkArchiveSiteDiaries: (body: BulkArchiveSiteDiariesRequest) =>
    api.post<SiteDiaryBulkArchiveResponse>("/site-diaries/bulk-archive", body),
  restoreSiteDiary: (id: number) => api.post<SiteDiaryResponse>(`/site-diaries/${id}/restore`),
  getSiteDiaryDeletionImpact: (id: number) =>
    api.get<DeletionImpactResponse>(`/site-diaries/${id}/deletion-impact`),
  purgeSiteDiary: (id: number, { planToken, confirmation }: ConfirmDeletionRequest) =>
    api.delete(`/site-diaries/${id}`, { data: { planToken, confirmation } }),
  listPunchItems: (params: PunchItemListParams = {}, signal?: AbortSignal, timeout?: number) => {
    const q = new URLSearchParams();
    if (params.archived) q.append("archived", "true");
    if (params.operationalProjectId != null)
      q.append("operationalProjectId", String(params.operationalProjectId));
    if (params.designProjectId != null) q.append("designProjectId", String(params.designProjectId));
    if (params.assigneeUserId != null) q.append("assigneeUserId", String(params.assigneeUserId));
    if (params.status) q.append("status", params.status);
    if (params.severity) q.append("severity", params.severity);
    if (params.openOnly) q.append("openOnly", "true");
    if (params.overdueOnly) q.append("overdueOnly", "true");
    if (params.search) q.append("search", params.search);
    if (params.page) q.append("page", String(params.page));
    if (params.pageSize) q.append("pageSize", String(params.pageSize));
    const qs = q.toString();
    return api.get<PunchItemListResponse>(`/punch-items${qs ? `?${qs}` : ""}`, {
      signal,
      timeout,
    });
  },
  getPunchItem: (id: number, signal?: AbortSignal, timeout?: number) =>
    api.get<PunchItemResponse>(`/punch-items/${id}`, { signal, timeout }),
  getPunchEvidence: (id: number, signal: AbortSignal) =>
    api.get<PunchEvidenceResponse>(`/punch-items/${id}/evidence`, { signal }),
  addPunchEvidence: (
    id: number,
    file: File,
    reopenCycle: number,
    photoOwner?: UploadOwner,
    signal?: AbortSignal,
  ) => {
    const body = new FormData();
    body.append("file", file);
    body.append("reopenCycle", String(reopenCycle));
    return api.post<void>(`/punch-items/${id}/evidence`, body, { photoOwner, signal });
  },
  getPunchEvidenceContent: (id: number, evidenceId: number) =>
    api.get<Blob>(`/punch-items/${id}/evidence/${evidenceId}/content`, { responseType: "blob" }),
  setPunchPin: (id: number, position: PunchPinPosition & { lastPinId?: number }) =>
    api.post<void>(`/punch-items/${id}/pins`, position),
  getPunchPlan: (id: number, itemId: number, signal: AbortSignal) =>
    api.get<Blob>(`/punch-items/${id}/plans/${itemId}/content`, {
      responseType: "blob",
      signal,
    }),
  createPunchItem: (body: CreatePunchItemRequest) =>
    api.post<PunchItemResponse>("/punch-items", body),
  updatePunchItem: (id: number, body: UpdatePunchItemRequest) =>
    api.put<PunchItemResponse>(`/punch-items/${id}`, body),
  transitionPunchStatus: (id: number, body: TransitionPunchStatusRequest) =>
    api.post<PunchItemResponse>(`/punch-items/${id}/status`, body),
  verifyPunchItem: (id: number, body?: Partial<TransitionPunchStatusRequest>) =>
    api.post<PunchItemResponse>(`/punch-items/${id}/verify`, body ?? {}),
  cancelPunchItem: (id: number) => api.post<PunchItemResponse>(`/punch-items/${id}/cancel`, {}),
  getProcurementWorkspace: (projectId: number) =>
    api.get<ProcurementWorkspaceResponse>(`/operational-projects/${projectId}/procurement`),
  listMaterialRequests: (projectId: number, params: MaterialRequestListParams = {}) => {
    const query = new URLSearchParams();
    Object.entries(params).forEach(([key, value]) => {
      if (value !== undefined && value !== null && value !== "") query.append(key, String(value));
    });
    const suffix = query.toString();
    return api.get<MaterialRequestListResponse>(
      `/operational-projects/${projectId}/procurement/material-requests${suffix ? `?${suffix}` : ""}`,
    );
  },
  listProcurementBuyers: (projectId: number) =>
    api.get<Array<PersonIdentity & { userId: number; userName: string }>>(
      `/operational-projects/${projectId}/procurement/buyers`,
    ),
  getCostPlan: (projectId: number, signal?: AbortSignal) =>
    api.get<CostPlanReport>(`/operational-projects/${projectId}/procurement/cost-plan`, { signal }),
  exportCostPlan: (projectId: number, language: string) =>
    api.get<Blob>(`/operational-projects/${projectId}/procurement/cost-plan/export`, {
      params: { language },
      responseType: "blob",
    }),
  listProjectBoqRevisions: (projectId: number, params: ProjectBoqRevisionListParams = {}) =>
    api.get<ProjectBoqRevisionListResponse>(
      `/operational-projects/${projectId}/procurement/boq-revisions`,
      { params },
    ),
  exportProjectBoqRevisions: (projectId: number, params: ProjectBoqRevisionListParams = {}) =>
    api.get<Blob>(`/operational-projects/${projectId}/procurement/boq-revisions/export`, {
      params,
      responseType: "blob",
    }),
  getProjectBoqRevision: (projectId: number, id: number) =>
    api.get<ProjectBoqRevisionResponse>(
      `/operational-projects/${projectId}/procurement/boq-revisions/${id}`,
    ),
  listBoqForecasts: (projectId: number, itemCode: string) =>
    api.get<BoqForecastEntry[]>(`/operational-projects/${projectId}/procurement/boq-forecasts`, {
      params: { itemCode },
    }),
  recordBoqForecast: (projectId: number, body: BoqForecastRequest, idempotencyKey: string) =>
    api.post<BoqLineForecast>(
      `/operational-projects/${projectId}/procurement/boq-forecasts`,
      body,
      withIdempotencyKey(idempotencyKey),
    ),
  listBoqLibrary: () => api.get<BoqLibraryTemplate[]>("/boq-templates"),
  downloadBoqLibraryFile: (code: string) =>
    api.get<Blob>(`/boq-templates/${code}/file`, { responseType: "blob" }),
  getBoqLibrarySheet: (code: string, sheet: string) =>
    api.get<BoqLibrarySheetOutline>(`/boq-templates/${code}/sheets/${encodeURIComponent(sheet)}`),
  getBoqTemplates: (projectId: number) =>
    api.get<BoqTemplateResponse[]>(`/operational-projects/${projectId}/procurement/boq-templates`),
  downloadBoqTemplate: (projectId: number, code: string) =>
    api.get<Blob>(`/operational-projects/${projectId}/procurement/boq-templates/${code}/file`, {
      responseType: "blob",
    }),
  previewWorkPackageBoq: (packageId: number, templateCode: string, file: File) => {
    const form = new FormData();
    form.append("templateCode", templateCode);
    form.append("file", file);
    return api.post<ProjectBoqWorkbookPreviewResponse>(
      `/work-packages/${packageId}/boq-workbooks/preview`,
      form,
    );
  },
  importWorkPackageBoq: (
    packageId: number,
    body: {
      templateCode: string;
      file: File;
      sourceHash: string;
      acceptWarnings: boolean;
      manualTotal?: number;
    },
  ) => {
    const form = new FormData();
    form.append("templateCode", body.templateCode);
    form.append("file", body.file);
    form.append("sourceHash", body.sourceHash);
    form.append("acceptWarnings", String(body.acceptWarnings));
    if (body.manualTotal) form.append("manualTotal", String(body.manualTotal));
    return api.post<WorkPackageBoqWorkbook>(`/work-packages/${packageId}/boq-workbooks`, form);
  },
  getWorkPackageBoq: (packageId: number, id: number) =>
    api.get<BoqLines>(`/work-packages/${packageId}/boq-workbooks/${id}`),
  downloadWorkPackageBoq: (packageId: number, id: number) =>
    api.get<Blob>(`/work-packages/${packageId}/boq-workbooks/${id}/file`, { responseType: "blob" }),
  previewWorkPackageBoqApproval: (
    packageId: number,
    id: number,
    recipients?: WorkPackageApprovalRecipients,
  ) =>
    api.post<WorkPackageApprovalPreview>(
      `/work-packages/${packageId}/boq-workbooks/${id}/approval-email-preview`,
      recipients,
    ),
  submitWorkPackageBoq: (
    packageId: number,
    id: number,
    rowVersion: string,
    idempotencyKey: string,
    previewToken: string,
  ) =>
    api.post<WorkPackageBoqWorkbook>(
      `/work-packages/${packageId}/boq-workbooks/${id}/submit`,
      { rowVersion, previewToken },
      {
        headers: {
          ...withIdempotencyKey(idempotencyKey).headers,
          ...withIfMatch(rowVersion).headers,
        },
      },
    ),
  decideWorkPackageBoq: (
    packageId: number,
    id: number,
    approved: boolean,
    reason: string | null,
    rowVersion: string,
    idempotencyKey: string,
  ) =>
    api.post<WorkPackageBoqWorkbook>(
      `/work-packages/${packageId}/boq-workbooks/${id}/decision`,
      { approved, reason, rowVersion },
      {
        headers: {
          ...withIdempotencyKey(idempotencyKey).headers,
          ...withIfMatch(rowVersion).headers,
        },
      },
    ),
  previewProjectBoqWorkbook: (projectId: number, templateCode: string, file: File) => {
    const form = new FormData();
    form.append("templateCode", templateCode);
    form.append("file", file);
    return api.post<ProjectBoqWorkbookPreviewResponse>(
      `/operational-projects/${projectId}/procurement/boq-workbooks/preview`,
      form,
    );
  },
  importProjectBoqWorkbook: (
    projectId: number,
    body: {
      templateCode: string;
      file: File;
      sourceHash: string;
      acceptWarnings: boolean;
      upstreamContractId?: number;
      manualTotal?: number;
    },
  ) => {
    const form = new FormData();
    form.append("templateCode", body.templateCode);
    form.append("file", body.file);
    form.append("sourceHash", body.sourceHash);
    form.append("acceptWarnings", String(body.acceptWarnings));
    if (body.upstreamContractId) form.append("upstreamContractId", String(body.upstreamContractId));
    if (body.manualTotal) form.append("manualTotal", String(body.manualTotal));
    return api.post<ProjectBoqRevisionResponse>(
      `/operational-projects/${projectId}/procurement/boq-workbooks`,
      form,
    );
  },
  downloadBoqWorkbook: (projectId: number, id: number) =>
    api.get<Blob>(`/operational-projects/${projectId}/procurement/boq-revisions/${id}/workbook`, {
      responseType: "blob",
    }),
  createProjectBoqRevision: (projectId: number, body: ProjectBoqRevisionRequest) =>
    postIdempotent<ProjectBoqRevisionResponse>(
      `/operational-projects/${projectId}/procurement/boq-revisions`,
      body,
    ),
  updateProjectBoqRevision: (projectId: number, id: number, body: ProjectBoqRevisionRequest) =>
    api.put<ProjectBoqRevisionResponse>(
      `/operational-projects/${projectId}/procurement/boq-revisions/${id}`,
      body,
      {
        headers: {
          ...withIdempotencyKey(randomId()).headers,
          ...withIfMatch(body.rowVersion).headers,
        },
      },
    ),
  submitProjectBoqRevision: (
    projectId: number,
    id: number,
    rowVersion: string,
    acknowledgeUnpricedLines = false,
  ) =>
    postIdempotent<ProjectBoqRevisionResponse>(
      `/operational-projects/${projectId}/procurement/boq-revisions/${id}/submit`,
      { rowVersion, acknowledgeUnpricedLines },
    ),
  decideProjectBoqRevision: (
    projectId: number,
    id: number,
    approved: boolean,
    rowVersion: string,
    reason?: string,
  ) =>
    postIdempotent<ProjectBoqRevisionResponse>(
      `/operational-projects/${projectId}/procurement/boq-revisions/${id}/decision`,
      { approved, rowVersion, reason },
    ),
  convertProjectBoqToContract: (
    projectId: number,
    id: number,
    upstreamContractId: number,
    rowVersion: string,
  ) =>
    postIdempotent<ProjectBoqRevisionResponse>(
      `/operational-projects/${projectId}/procurement/boq-revisions/${id}/contract`,
      { upstreamContractId, rowVersion },
    ),
  contractBoqCeilingMode: () =>
    api.get<{ mode: BoqCeilingMode }>("/site-settings/contract-boq-ceiling"),
  setContractBoqCeilingMode: (mode: BoqCeilingMode) =>
    api.put<{ mode: BoqCeilingMode }>("/site-settings/contract-boq-ceiling", { mode }),
  /** Limit A of the NICON approval matrix: a material request above it is approved by BGĐ. */
  procurementLimit: () => api.get<{ limit: number | null }>("/site-settings/procurement-limit"),
  setProcurementLimit: (limit: number | null) =>
    api.put<{ limit: number | null }>("/site-settings/procurement-limit", { limit }),
  createMaterialRequest: (projectId: number, body: MaterialRequestUpsertRequest) =>
    postIdempotent<MaterialRequestResponse>(
      `/operational-projects/${projectId}/procurement/material-requests`,
      body,
    ),
  getMaterialRequest: (projectId: number, id: number) =>
    api.get<MaterialRequestDetailResponse>(
      `/operational-projects/${projectId}/procurement/material-requests/${id}`,
    ),
  updateMaterialRequest: (projectId: number, id: number, body: MaterialRequestUpsertRequest) =>
    api.put<MaterialRequestResponse>(
      `/operational-projects/${projectId}/procurement/material-requests/${id}`,
      body,
      {
        headers: {
          ...withIdempotencyKey(randomId()).headers,
          ...withIfMatch(body.rowVersion).headers,
        },
      },
    ),
  materialRequestApprovalCandidates: (projectId: number, id: number) =>
    api.get<QuoteApprovalChainStep[]>(
      `/operational-projects/${projectId}/procurement/material-requests/${id}/approval-candidates`,
    ),
  materialRequestBoqExcess: (projectId: number, id: number) =>
    api.get<BoqExcessRow[]>(
      `/operational-projects/${projectId}/procurement/material-requests/${id}/boq-excess`,
    ),
  submitMaterialRequest: (
    projectId: number,
    id: number,
    rowVersion: string,
    approverUserIds?: number[],
    confirmedBoqSplit?: ConfirmedBoqSplit,
    reason?: string,
  ) =>
    postIdempotent<MaterialRequestResponse>(
      `/operational-projects/${projectId}/procurement/material-requests/${id}/submit`,
      { rowVersion, approverUserIds, confirmedBoqSplit, reason },
    ),
  siteCheckMaterialRequest: (
    projectId: number,
    id: number,
    approved: boolean,
    rowVersion: string,
    reason?: string,
  ) =>
    postIdempotent<MaterialRequestResponse>(
      `/operational-projects/${projectId}/procurement/material-requests/${id}/site-check`,
      { approved, rowVersion, reason },
    ),
  decideMaterialRequest: (
    projectId: number,
    id: number,
    approved: boolean,
    rowVersion: string,
    reason?: string,
  ) =>
    postIdempotent<MaterialRequestResponse>(
      `/operational-projects/${projectId}/procurement/material-requests/${id}/decision`,
      { approved, rowVersion, reason },
    ),
  cancelMaterialRequest: (projectId: number, id: number, rowVersion: string, reason: string) =>
    postIdempotent<MaterialRequestResponse>(
      `/operational-projects/${projectId}/procurement/material-requests/${id}/cancel`,
      { rowVersion, reason },
    ),
  listMaterialAlerts: (projectId: number, params: MaterialAlertListParams = {}) =>
    api.get<MaterialAlertListResponse>(
      `/operational-projects/${projectId}/procurement/material-alerts`,
      { params },
    ),
  getMaterialAlert: (projectId: number, id: number) =>
    api.get<MaterialAlertResponse>(
      `/operational-projects/${projectId}/procurement/material-alerts/${id}`,
    ),
  evaluateMaterialAlerts: (projectId: number) =>
    postIdempotent<MaterialAlertResponse[]>(
      `/operational-projects/${projectId}/procurement/material-alerts/evaluate`,
      {},
    ),
  acknowledgeMaterialAlert: (projectId: number, id: number, note: string, rowVersion: string) =>
    postIdempotent<MaterialAlertResponse>(
      `/operational-projects/${projectId}/procurement/material-alerts/${id}/acknowledge`,
      { note, rowVersion },
    ),
  createProcurementContractLine: (projectId: number, body: ProcurementContractLineRequest) =>
    postIdempotent<ProcurementContractLineResponse>(
      `/operational-projects/${projectId}/procurement/contract-lines`,
      body,
    ),
  listWarehouseTransactions: (projectId: number, params: WarehouseTransactionListParams = {}) =>
    api.get<WarehouseTransactionListResponse>(
      `/operational-projects/${projectId}/procurement/warehouse-transactions`,
      { params },
    ),
  getWarehouseReceipt: (projectId: number, id: number) =>
    api.get<WarehouseReceiptDetailResponse>(
      `/operational-projects/${projectId}/procurement/receipts/${id}`,
    ),
  createWarehouseReceipt: (projectId: number, body: WarehouseReceiptUpsertRequest) =>
    postIdempotent<WarehouseReceiptResponse>(
      `/operational-projects/${projectId}/procurement/receipts`,
      body,
    ),
  updateWarehouseReceipt: (projectId: number, id: number, body: WarehouseReceiptUpsertRequest) =>
    api.put<WarehouseReceiptResponse>(
      `/operational-projects/${projectId}/procurement/receipts/${id}`,
      body,
      {
        headers: {
          ...withIdempotencyKey(randomId()).headers,
          ...withIfMatch(body.rowVersion).headers,
        },
      },
    ),
  postWarehouseReceipt: (projectId: number, id: number, rowVersion: string) =>
    postIdempotent<WarehouseReceiptResponse>(
      `/operational-projects/${projectId}/procurement/receipts/${id}/post`,
      { rowVersion },
    ),
  reverseWarehouseReceipt: (projectId: number, id: number, rowVersion: string, reason: string) =>
    postIdempotent<WarehouseReceiptResponse>(
      `/operational-projects/${projectId}/procurement/receipts/${id}/reverse`,
      { rowVersion, reason },
    ),
  getWarehouseIssue: (projectId: number, id: number) =>
    api.get<WarehouseIssueDetailResponse>(
      `/operational-projects/${projectId}/procurement/issues/${id}`,
    ),
  createWarehouseIssue: (projectId: number, body: WarehouseIssueUpsertRequest) =>
    postIdempotent<WarehouseIssueResponse>(
      `/operational-projects/${projectId}/procurement/issues`,
      body,
    ),
  updateWarehouseIssue: (projectId: number, id: number, body: WarehouseIssueUpsertRequest) =>
    api.put<WarehouseIssueResponse>(
      `/operational-projects/${projectId}/procurement/issues/${id}`,
      body,
      {
        headers: {
          ...withIdempotencyKey(randomId()).headers,
          ...withIfMatch(body.rowVersion).headers,
        },
      },
    ),
  postWarehouseIssue: (projectId: number, id: number, rowVersion: string) =>
    postIdempotent<WarehouseIssueResponse>(
      `/operational-projects/${projectId}/procurement/issues/${id}/post`,
      { rowVersion },
    ),
  reverseWarehouseIssue: (projectId: number, id: number, rowVersion: string, reason: string) =>
    postIdempotent<WarehouseIssueResponse>(
      `/operational-projects/${projectId}/procurement/issues/${id}/reverse`,
      { rowVersion, reason },
    ),
  createVendorRating: (projectId: number, body: VendorRatingUpsertRequest) =>
    postIdempotent<VendorRatingResponse>(
      `/operational-projects/${projectId}/procurement/vendor-ratings`,
      body,
    ),
  submitVendorRating: (projectId: number, id: number, rowVersion: string) =>
    postIdempotent<VendorRatingResponse>(
      `/operational-projects/${projectId}/procurement/vendor-ratings/${id}/submit`,
      { rowVersion },
    ),
  decideVendorRating: (
    projectId: number,
    id: number,
    approved: boolean,
    rowVersion: string,
    reason?: string,
  ) =>
    postIdempotent<VendorRatingResponse>(
      `/operational-projects/${projectId}/procurement/vendor-ratings/${id}/decision`,
      { approved, rowVersion, reason },
    ),
  getPaymentReferences: () => api.get<PaymentReferencesResponse>("/finance/payment-references"),
  listPaymentRequests: () => api.get<PaymentRequestResponse[]>("/finance/payment-requests"),
  createPaymentRequest: (body: PaymentRequestUpsertRequest) =>
    postIdempotent<PaymentRequestResponse>("/finance/payment-requests", body),
  updatePaymentRequest: (id: number, body: PaymentRequestUpsertRequest) =>
    api.put<PaymentRequestResponse>(`/finance/payment-requests/${id}`, body),
  revisePaymentRequest: (id: number, rowVersion: string, reason: string) =>
    postIdempotent<PaymentRequestResponse>(`/finance/payment-requests/${id}/revise`, {
      rowVersion,
      reason,
    }),
  submitPaymentRequest: (id: number, rowVersion: string, reason?: string) =>
    postIdempotent<PaymentRequestResponse>(`/finance/payment-requests/${id}/submit`, {
      rowVersion,
      reason,
    }),
  validatePaymentRequest: (
    id: number,
    rowVersion: string,
    reason?: string,
    fine?: { fineDeductionLimit: number; fineReductionReason: string },
  ) =>
    postIdempotent<PaymentRequestResponse>(`/finance/payment-requests/${id}/validate`, {
      rowVersion,
      reason,
      ...fine,
    }),
  decidePaymentRequest: (id: number, approved: boolean, rowVersion: string, reason?: string) =>
    postIdempotent<PaymentRequestResponse>(`/finance/payment-requests/${id}/decision`, {
      approved,
      rowVersion,
      reason,
    }),
  payPaymentRequest: (
    id: number,
    rowVersion: string,
    reason?: string,
    exchangeRateToVnd?: number | null,
  ) =>
    postIdempotent<PaymentRequestResponse>(`/finance/payment-requests/${id}/pay`, {
      rowVersion,
      reason,
      exchangeRateToVnd,
    }),
  reversePaymentRequest: (id: number, rowVersion: string, reason: string, reversedOn: string) =>
    postIdempotent<PaymentRequestResponse>(`/finance/payment-requests/${id}/reverse`, {
      rowVersion,
      reason,
      reversedOn,
    }),
  listContractReceipts: (contractId: number) =>
    api.get<ContractReceiptResponse[]>(`/contracts/${contractId}/receipts`),
  recordContractReceipt: (contractId: number, body: RecordReceiptRequest, key: string) =>
    postIdempotent<ContractReceiptResponse>(`/contracts/${contractId}/receipts`, body, key),
  verifyContractReceipt: (
    contractId: number,
    id: number,
    body: { reference: string; rowVersion: string },
  ) =>
    postIdempotent<ContractReceiptResponse>(`/contracts/${contractId}/receipts/${id}/verify`, body),
  reverseContractReceipt: (
    contractId: number,
    id: number,
    body: { reversedOn: string; reason: string; rowVersion: string },
  ) =>
    postIdempotent<ContractReceiptResponse>(
      `/contracts/${contractId}/receipts/${id}/reverse`,
      body,
    ),
  listProjectProfit: (year: number) =>
    api.get<ProfitProject[]>("/finance/project-profit", { params: { year } }),
  getProjectProfit: (projectId: number, year: number) =>
    api.get<ProfitReport>(`/finance/project-profit/${projectId}`, { params: { year } }),
  getProjectCost: (projectId: number) =>
    api.get<ProjectCostReport>(`/finance/project-profit/${projectId}/cost`),
  listCashFlow: (year: number) =>
    api.get<CashFlowProject[]>("/finance/cash-flow", { params: { year } }),
  getCashFlow: (projectId: number, year: number) =>
    api.get<CashFlowReport>(`/finance/cash-flow/${projectId}`, { params: { year } }),
  exportCashFlow: (projectId: number, year: number) =>
    api.get<Blob>(`/finance/cash-flow/${projectId}/export`, {
      params: { year },
      responseType: "blob",
    }),
  exportVouchers: (from: string, to: string) =>
    api.get<Blob>("/finance/cash-flow/vouchers/export", {
      params: { from, to },
      responseType: "blob",
    }),
  getAccountingLayout: () => api.get<AccountingLayout>("/finance/cash-flow/vouchers/layout"),
  saveAccountingLayout: (layout: AccountingLayout) =>
    api.put<AccountingLayout>("/finance/cash-flow/vouchers/layout", layout),
  saveCashOpening: (
    projectId: number,
    body: { balanceDate: string; amountVnd: number; note: string; rowVersion?: string | null },
  ) => api.put<CashOpeningResponse>(`/finance/cash-flow/${projectId}/opening`, body),
  cancelPaymentRequest: (id: number, rowVersion: string, reason?: string) =>
    postIdempotent<PaymentRequestResponse>(`/finance/payment-requests/${id}/cancel`, {
      rowVersion,
      reason,
    }),
  getPaymentBatchBoard: () => api.get<PaymentBatchBoardResponse>("/finance/payment-batches"),
  getPaymentBatch: (id: number) => api.get<PaymentBatchResponse>(`/finance/payment-batches/${id}`),
  listPaymentBatchApprovers: (batchId?: number | null) =>
    api.get<PaymentBatchApproverResponse[]>("/finance/payment-batches/approvers", {
      params: batchId ? { batchId } : undefined,
    }),
  submitPaymentBatch: (cutoffDate: string, approverUserId: number) =>
    postIdempotent<PaymentBatchResponse>("/finance/payment-batches", {
      cutoffDate,
      approverUserId,
    }),
  reassignPaymentBatch: (id: number, approverUserId: number, rowVersion: string) =>
    postIdempotent<PaymentBatchResponse>(`/finance/payment-batches/${id}/approver`, {
      approverUserId,
      rowVersion,
    }),
  decidePaymentBatchItem: (
    id: number,
    itemId: number,
    approved: boolean,
    rowVersion: string,
    reason?: string,
  ) =>
    postIdempotent<PaymentBatchResponse>(
      `/finance/payment-batches/${id}/items/${itemId}/decision`,
      {
        approved,
        rowVersion,
        reason,
      },
    ),
  exportPaymentBatch: (id: number) =>
    api.get<Blob>(`/finance/payment-batches/${id}/export`, { responseType: "blob" }),
  listAccountingPeriods: () => api.get<AccountingPeriodResponse[]>("/finance/periods"),
  createAccountingPeriod: (year: number, month: number) =>
    postIdempotent<AccountingPeriodResponse>("/finance/periods", { year, month }),
  startClosingAccountingPeriod: (id: number, rowVersion: string, reason?: string) =>
    postIdempotent<AccountingPeriodResponse>(`/finance/periods/${id}/start-closing`, {
      rowVersion,
      reason,
    }),
  closeAccountingPeriod: (id: number, rowVersion: string, reason?: string) =>
    postIdempotent<AccountingPeriodResponse>(`/finance/periods/${id}/close`, {
      rowVersion,
      reason,
    }),
  listAccountingCorrections: () => api.get<AccountingCorrectionResponse[]>("/finance/corrections"),
  createAccountingCorrection: (body: AccountingCorrectionUpsertRequest) =>
    postIdempotent<AccountingCorrectionResponse>("/finance/corrections", body),
  submitAccountingCorrection: (id: number, rowVersion: string, reason?: string) =>
    postIdempotent<AccountingCorrectionResponse>(`/finance/corrections/${id}/submit`, {
      rowVersion,
      reason,
    }),
  decideAccountingCorrection: (
    id: number,
    approved: boolean,
    rowVersion: string,
    reason?: string,
  ) =>
    postIdempotent<AccountingCorrectionResponse>(`/finance/corrections/${id}/decision`, {
      approved,
      rowVersion,
      reason,
    }),
  reverseAccountingCorrection: (id: number, rowVersion: string, reason: string) =>
    postIdempotent<AccountingCorrectionResponse>(`/finance/corrections/${id}/reverse`, {
      rowVersion,
      reason,
    }),
  listAcceptanceRecords: (params: AcceptanceRecordListParams = {}) => {
    const q = new URLSearchParams();
    if (params.archived) q.append("archived", "true");
    if (params.designProjectId != null) q.append("designProjectId", String(params.designProjectId));
    if (params.operationalProjectId != null)
      q.append("operationalProjectId", String(params.operationalProjectId));
    if (params.constructionTaskId != null)
      q.append("constructionTaskId", String(params.constructionTaskId));
    if (params.responsibleUserId != null)
      q.append("responsibleUserId", String(params.responsibleUserId));
    if (params.acceptanceFrom) q.append("acceptanceFrom", params.acceptanceFrom);
    if (params.acceptanceTo) q.append("acceptanceTo", params.acceptanceTo);
    if (params.status) q.append("status", params.status);
    if (params.search) q.append("search", params.search);
    if (params.openOnly) q.append("openOnly", "true");
    if (params.overdueOnly) q.append("overdueOnly", "true");
    if (params.sortBy) q.append("sortBy", params.sortBy);
    if (params.sortDirection) q.append("sortDirection", params.sortDirection);
    if (params.page) q.append("page", String(params.page));
    if (params.pageSize) q.append("pageSize", String(params.pageSize));
    const qs = q.toString();
    return api.get<AcceptanceRecordListResponse>(`/acceptance-records${qs ? `?${qs}` : ""}`);
  },
  getAcceptanceRecord: (id: number) =>
    api.get<AcceptanceRecordResponse>(`/acceptance-records/${id}`),
  createAcceptanceRecord: (body: CreateAcceptanceRecordRequest) =>
    api.post<AcceptanceRecordResponse>("/acceptance-records", body),
  updateAcceptanceRecord: (id: number, body: UpdateAcceptanceRecordRequest) =>
    api.put<AcceptanceRecordResponse>(`/acceptance-records/${id}`, body),
  transitionAcceptanceStatus: (id: number, body: TransitionAcceptanceStatusRequest) =>
    api.post<AcceptanceRecordResponse>(`/acceptance-records/${id}/status`, body),
  approveAcceptanceRecord: (id: number, body: TransitionAcceptanceStatusRequest) =>
    api.post<AcceptanceRecordResponse>(`/acceptance-records/${id}/approve`, body),
  // A reviewer with only the approve right sends a record back through this route.
  rejectAcceptanceRecord: (id: number, body: TransitionAcceptanceStatusRequest) =>
    api.post<AcceptanceRecordResponse>(`/acceptance-records/${id}/reject`, body),
  uploadAcceptanceDocument: (file: File) => uploadBusinessDocument("acceptance", file),
  listAsBuiltDocuments: (params: AsBuiltDocumentListParams = {}) => {
    const q = new URLSearchParams();
    if (params.archived) q.append("archived", "true");
    if (params.designProjectId != null) q.append("designProjectId", String(params.designProjectId));
    if (params.operationalProjectId != null)
      q.append("operationalProjectId", String(params.operationalProjectId));
    if (params.category) q.append("category", params.category);
    if (params.status) q.append("status", params.status);
    if (params.search) q.append("search", params.search);
    if (params.openOnly) q.append("openOnly", "true");
    if (params.sortBy) q.append("sortBy", params.sortBy);
    if (params.sortDirection) q.append("sortDirection", params.sortDirection);
    if (params.page) q.append("page", String(params.page));
    if (params.pageSize) q.append("pageSize", String(params.pageSize));
    const qs = q.toString();
    return api.get<AsBuiltDocumentListResponse>(`/as-built-documents${qs ? `?${qs}` : ""}`);
  },
  exportAsBuiltDocuments: (params: AsBuiltDocumentListParams = {}) => {
    const q = new URLSearchParams();
    if (params.archived) q.append("archived", "true");
    if (params.designProjectId != null) q.append("designProjectId", String(params.designProjectId));
    if (params.operationalProjectId != null)
      q.append("operationalProjectId", String(params.operationalProjectId));
    if (params.category) q.append("category", params.category);
    if (params.status) q.append("status", params.status);
    if (params.search) q.append("search", params.search);
    if (params.openOnly) q.append("openOnly", "true");
    if (params.sortBy) q.append("sortBy", params.sortBy);
    if (params.sortDirection) q.append("sortDirection", params.sortDirection);
    const qs = q.toString();
    return api.get<Blob>(`/as-built-documents/export${qs ? `?${qs}` : ""}`, {
      responseType: "blob",
    });
  },
  getAsBuiltDocument: (id: number) => api.get<AsBuiltDocumentResponse>(`/as-built-documents/${id}`),
  createAsBuiltDocument: (body: CreateAsBuiltDocumentRequest) =>
    api.post<AsBuiltDocumentResponse>("/as-built-documents", body),
  updateAsBuiltDocument: (id: number, body: UpdateAsBuiltDocumentRequest) =>
    api.put<AsBuiltDocumentResponse>(`/as-built-documents/${id}`, body),
  transitionAsBuiltStatus: (id: number, body: TransitionAsBuiltStatusRequest) =>
    api.post<AsBuiltDocumentResponse>(`/as-built-documents/${id}/status`, body),
  approveAsBuiltDocument: (id: number, body: TransitionAsBuiltStatusRequest) =>
    api.post<AsBuiltDocumentResponse>(`/as-built-documents/${id}/approve`, body),
  uploadAsBuiltDocumentFile: (file: File) => uploadBusinessDocument("as-built", file),
  listHandoverRecords: (params: HandoverRecordListParams = {}) => {
    const q = new URLSearchParams();
    if (params.archived) q.append("archived", "true");
    if (params.designProjectId != null) q.append("designProjectId", String(params.designProjectId));
    if (params.operationalProjectId != null)
      q.append("operationalProjectId", String(params.operationalProjectId));
    if (params.responsibleUserId != null)
      q.append("responsibleUserId", String(params.responsibleUserId));
    if (params.status) q.append("status", params.status);
    if (params.plannedFrom) q.append("plannedFrom", params.plannedFrom);
    if (params.plannedTo) q.append("plannedTo", params.plannedTo);
    if (params.search) q.append("search", params.search);
    if (params.readyOnly) q.append("readyOnly", "true");
    if (params.sortBy) q.append("sortBy", params.sortBy);
    if (params.sortDirection) q.append("sortDirection", params.sortDirection);
    if (params.page) q.append("page", String(params.page));
    if (params.pageSize) q.append("pageSize", String(params.pageSize));
    const qs = q.toString();
    return api.get<HandoverRecordListResponse>(`/handover-records${qs ? `?${qs}` : ""}`);
  },
  exportHandoverRecords: (params: HandoverRecordListParams = {}) => {
    const q = new URLSearchParams();
    if (params.archived) q.append("archived", "true");
    if (params.designProjectId != null) q.append("designProjectId", String(params.designProjectId));
    if (params.operationalProjectId != null)
      q.append("operationalProjectId", String(params.operationalProjectId));
    if (params.responsibleUserId != null)
      q.append("responsibleUserId", String(params.responsibleUserId));
    if (params.status) q.append("status", params.status);
    if (params.plannedFrom) q.append("plannedFrom", params.plannedFrom);
    if (params.plannedTo) q.append("plannedTo", params.plannedTo);
    if (params.search) q.append("search", params.search);
    if (params.readyOnly) q.append("readyOnly", "true");
    if (params.sortBy) q.append("sortBy", params.sortBy);
    if (params.sortDirection) q.append("sortDirection", params.sortDirection);
    const qs = q.toString();
    return api.get<Blob>(`/handover-records/export${qs ? `?${qs}` : ""}`, { responseType: "blob" });
  },
  getHandoverRecord: (id: number) => api.get<HandoverRecordResponse>(`/handover-records/${id}`),
  createHandoverRecord: (body: CreateHandoverRecordRequest) =>
    api.post<HandoverRecordResponse>("/handover-records", body),
  uploadHandoverDocument: (file: File) => uploadBusinessDocument("handover", file),
  updateHandoverRecord: (id: number, body: UpdateHandoverRecordRequest) =>
    api.put<HandoverRecordResponse>(`/handover-records/${id}`, body),
  transitionHandoverStatus: (id: number, body: TransitionHandoverStatusRequest) =>
    api.post<HandoverRecordResponse>(`/handover-records/${id}/status`, body),
  completeHandoverRecord: (id: number, body: TransitionHandoverStatusRequest) =>
    api.post<HandoverRecordResponse>(`/handover-records/${id}/complete`, body),
};
