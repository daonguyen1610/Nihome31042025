import api, { newIdempotencyKey, withIdempotencyKey } from "@/lib/api";
import type {
  QuoteListParams,
  QuoteListResponse,
  QuoteResponse,
  QuoteVersionsResponse,
  CreateQuoteRequest,
  CreateFileQuoteRequest,
  QuoteCreationOptions,
  UpdateQuoteRequest,
  QuoteApprovalChainStep,
  QuoteApprovalPreview,
  QuoteWorkflowRequest,
  QuoteEmailPreviewResponse,
  SendQuoteEmailRequest,
  ExtendQuoteValidityRequest,
  QuoteDocumentResponse,
  QuoteProjectBoq,
  MaterialRateCatalogType,
  MaterialRateCatalogResponse,
  UpsertMaterialRateCatalogRequest,
  MaterialRateRevisionResponse,
  CreateMaterialRateRevisionRequest,
  UpsertInvestmentRateLineRequest,
  MaterialRateImportResponse,
} from "./types/quotes";

export const quotesApi = {
  listQuotes: (params: QuoteListParams = {}) => {
    const q = new URLSearchParams();
    if (params.archived != null) q.append("archived", String(params.archived));
    if (params.status) q.append("status", params.status);
    if (params.opportunityId != null) q.append("opportunityId", String(params.opportunityId));
    if (params.customerId != null) q.append("customerId", String(params.customerId));
    if (params.ownerUserId != null) q.append("ownerUserId", String(params.ownerUserId));
    if (params.createdFrom) q.append("createdFrom", params.createdFrom);
    if (params.createdTo) q.append("createdTo", params.createdTo);
    if (params.minValue != null) q.append("minValue", String(params.minValue));
    if (params.maxValue != null) q.append("maxValue", String(params.maxValue));
    if (params.search) q.append("search", params.search);
    if (params.page) q.append("page", String(params.page));
    if (params.pageSize) q.append("pageSize", String(params.pageSize));
    const qs = q.toString();
    return api.get<QuoteListResponse>(`/quotes${qs ? `?${qs}` : ""}`);
  },
  getQuote: (id: number) => api.get<QuoteResponse>(`/quotes/${id}`),
  getQuoteVersions: (id: number) => api.get<QuoteVersionsResponse>(`/quotes/${id}/versions`),
  getQuoteProjectBoq: (id: number) =>
    api.get<{ latest: QuoteProjectBoq | null }>(`/quotes/${id}/project-boq`),
  exportQuoteSpreadsheet: (id: number, lang: string) =>
    api.get<Blob>(`/quotes/${id}/export.xlsx`, { params: { lang }, responseType: "blob" }),
  /** Lowest expected margin (percent) a quote may have to be sent for approval; null means none. */
  quoteMarginThreshold: () =>
    api.get<{ percent: number | null }>("/site-settings/quote-margin-threshold"),
  setQuoteMarginThreshold: (percent: number | null) =>
    api.put<{ percent: number | null }>("/site-settings/quote-margin-threshold", { percent }),
  createQuote: (body: CreateQuoteRequest, key?: string) =>
    api.post<QuoteResponse>("/quotes", body, withIdempotencyKey(key)),
  createFileQuote: (body: CreateFileQuoteRequest, key: string) => {
    const form = new FormData();
    form.set("customerId", String(body.customerId));
    form.set("file", body.file);
    if (body.opportunityId) form.set("opportunityId", String(body.opportunityId));
    if (body.operationalProjectId)
      form.set("operationalProjectId", String(body.operationalProjectId));
    if (body.projectNameText) form.set("projectNameText", body.projectNameText);
    return api.post<QuoteResponse>("/quotes", form, withIdempotencyKey(key));
  },
  getQuoteCreationOptions: (params: {
    search?: string;
    method?: "File";
    customerId?: number;
    projectId?: number;
    opportunityId?: number;
  }) => api.get<QuoteCreationOptions>("/quotes/creation-options", { params }),
  linkQuoteProject: (id: number, operationalProjectId: number, rowVersion: string) =>
    api.post<QuoteResponse>(
      `/quotes/${id}/link-project`,
      { operationalProjectId, rowVersion },
      withIdempotencyKey(newIdempotencyKey()),
    ),
  updateQuote: (id: number, body: UpdateQuoteRequest) =>
    api.put<QuoteResponse>(`/quotes/${id}`, body),
  getQuoteApprovalChain: (id: number) =>
    api.get<QuoteApprovalChainStep[]>(`/quotes/${id}/approval-chain`),
  previewQuoteApprovalEmail: (
    id: number,
    body: { approverUserIds: number[]; rowVersion: string },
  ) => api.post<QuoteApprovalPreview>(`/quotes/${id}/approval-email-preview`, body),
  submitQuote: (
    id: number,
    body: QuoteWorkflowRequest & { approverUserIds: number[]; previewToken: string },
  ) => api.post<QuoteResponse>(`/quotes/${id}/submit`, body),
  approveQuote: (id: number, body: QuoteWorkflowRequest = {}) =>
    api.post<QuoteResponse>(`/quotes/${id}/approve`, body),
  withdrawQuoteApproval: (id: number, body: QuoteWorkflowRequest = {}) =>
    api.post<QuoteResponse>(`/quotes/${id}/withdraw-approval`, body),
  rejectQuoteInternal: (id: number, body: QuoteWorkflowRequest = {}) =>
    api.post<QuoteResponse>(`/quotes/${id}/reject-internal`, body),
  getQuoteEmailPreview: (id: number) =>
    api.get<QuoteEmailPreviewResponse>(`/quotes/${id}/email-preview`),
  sendQuoteToCustomer: (id: number, body: SendQuoteEmailRequest) =>
    api.post<QuoteResponse>(`/quotes/${id}/send`, body),
  markQuoteCustomerRejected: (id: number, body: QuoteWorkflowRequest = {}) =>
    api.post<QuoteResponse>(`/quotes/${id}/customer-reject`, body),
  cancelQuote: (id: number, body: QuoteWorkflowRequest = {}) =>
    api.post<QuoteResponse>(`/quotes/${id}/cancel`, body),
  extendQuoteValidity: (id: number, body: ExtendQuoteValidityRequest) =>
    api.post<QuoteResponse>(`/quotes/${id}/extend-validity`, body),
  listQuoteDocuments: (id: number) => api.get<QuoteDocumentResponse[]>(`/quotes/${id}/documents`),
  getQuoteDocumentContent: (id: number, documentId: number) =>
    api.get<Blob>(`/quotes/${id}/documents/${documentId}/content`, {
      responseType: "blob",
    }),
  uploadQuoteDocument: (
    id: number,
    file: File,
    label?: string,
    isMain = false,
    rowVersion?: string,
  ) => {
    const formData = new FormData();
    formData.append("file", file);
    if (label?.trim()) formData.append("label", label.trim());
    if (isMain) formData.append("isMain", "true");
    return api.post<QuoteDocumentResponse>(`/quotes/${id}/documents`, formData, {
      headers: rowVersion ? { "If-Match": `"${rowVersion}"` } : {},
    });
  },
  deleteQuoteDocument: (id: number, documentId: number, rowVersion?: string) =>
    api.delete(`/quotes/${id}/documents/${documentId}`, {
      headers: rowVersion ? { "If-Match": `"${rowVersion}"` } : {},
    }),
  listMaterialRateCatalogs: (
    search?: string,
    includeInactive = false,
    catalogType?: MaterialRateCatalogType,
  ) =>
    api.get<MaterialRateCatalogResponse[]>("/material-rate-catalogs", {
      params: { search: search?.trim() || undefined, includeInactive, catalogType },
    }),
  getMaterialRateCatalog: (id: number) =>
    api.get<MaterialRateCatalogResponse>(`/material-rate-catalogs/${id}`),
  createMaterialRateCatalog: (body: UpsertMaterialRateCatalogRequest) =>
    api.post<MaterialRateCatalogResponse>("/material-rate-catalogs", body),
  updateMaterialRateCatalog: (id: number, body: UpsertMaterialRateCatalogRequest) =>
    api.put<MaterialRateCatalogResponse>(`/material-rate-catalogs/${id}`, body),
  deleteMaterialRateCatalog: (id: number) => api.delete(`/material-rate-catalogs/${id}`),
  downloadMaterialRateTemplate: (catalogType: MaterialRateCatalogType = "InvestmentRate") =>
    api.get<Blob>("/material-rate-catalogs/csv-template", {
      params: { catalogType },
      responseType: "blob",
    }),
  downloadMaterialRateExcelTemplate: (
    language: "vi" | "en" | "zh" | "ja",
    catalogType: MaterialRateCatalogType = "InvestmentRate",
  ) =>
    api.get<Blob>("/material-rate-catalogs/excel-template", {
      params: { language, catalogType },
      responseType: "blob",
    }),
  downloadMaterialRateTemplatePackage: (
    language: "vi" | "en" | "zh" | "ja",
    catalogType: MaterialRateCatalogType = "InvestmentRate",
  ) =>
    api.get<Blob>("/material-rate-catalogs/template-package", {
      params: { language, catalogType },
      responseType: "blob",
    }),
  listMaterialRateRevisions: (catalogId: number) =>
    api.get<MaterialRateRevisionResponse[]>(`/material-rate-catalogs/${catalogId}/revisions`),
  getMaterialRateRevision: (catalogId: number, revisionId: number) =>
    api.get<MaterialRateRevisionResponse>(
      `/material-rate-catalogs/${catalogId}/revisions/${revisionId}`,
    ),
  getEffectiveMaterialRateRevision: (catalogId: number, onDate: string) =>
    api.get<MaterialRateRevisionResponse>(`/material-rate-catalogs/${catalogId}/effective`, {
      params: { onDate },
    }),
  createMaterialRateRevision: (catalogId: number, body: CreateMaterialRateRevisionRequest) =>
    api.post<MaterialRateRevisionResponse>(`/material-rate-catalogs/${catalogId}/revisions`, body),
  createInvestmentMaterialRateLine: (
    catalogId: number,
    revisionId: number,
    body: UpsertInvestmentRateLineRequest,
  ) =>
    api.post<MaterialRateRevisionResponse>(
      `/material-rate-catalogs/${catalogId}/revisions/${revisionId}/investment-lines`,
      body,
    ),
  updateInvestmentMaterialRateLine: (
    catalogId: number,
    revisionId: number,
    lineId: number,
    body: UpsertInvestmentRateLineRequest,
  ) =>
    api.put<MaterialRateRevisionResponse>(
      `/material-rate-catalogs/${catalogId}/revisions/${revisionId}/investment-lines/${lineId}`,
      body,
    ),
  deleteInvestmentMaterialRateLine: (catalogId: number, revisionId: number, lineId: number) =>
    api.delete<MaterialRateRevisionResponse>(
      `/material-rate-catalogs/${catalogId}/revisions/${revisionId}/investment-lines/${lineId}`,
    ),
  importMaterialRateRevision: (catalogId: number, revisionId: number, file: File) => {
    const formData = new FormData();
    formData.append("file", file);
    return api.post<MaterialRateImportResponse>(
      `/material-rate-catalogs/${catalogId}/revisions/${revisionId}/import`,
      formData,
    );
  },
  approveMaterialRateRevision: (catalogId: number, revisionId: number, note?: string) =>
    api.post<MaterialRateRevisionResponse>(
      `/material-rate-catalogs/${catalogId}/revisions/${revisionId}/approve`,
      { note: note?.trim() || null },
    ),
  rejectMaterialRateRevision: (catalogId: number, revisionId: number, note: string) =>
    api.post<MaterialRateRevisionResponse>(
      `/material-rate-catalogs/${catalogId}/revisions/${revisionId}/reject`,
      { note: note.trim() },
    ),
  retireMaterialRateRevision: (catalogId: number, revisionId: number, note?: string) =>
    api.post<MaterialRateRevisionResponse>(
      `/material-rate-catalogs/${catalogId}/revisions/${revisionId}/retire`,
      { note: note?.trim() || null },
    ),
};
