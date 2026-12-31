import api, { withIfMatch } from "@/lib/api";
import type {
  ConfirmDeletionRequest,
  DeletionImpactResponse,
  HardDeleteOperationResult,
} from "./types/operationalProjects";

export interface RecordArchiveFields {
  archivedAt?: string | null;
  archiveReason?: string | null;
  restoreUntil?: string | null;
}

export interface BulkArchiveRecordsResponse {
  requested: number;
  archivedIds: number[];
  failures: {
    id: number;
    message: string;
    code?: string | null;
    params?: Record<string, string>;
  }[];
}

export function recordArchiveApi<T>(base: string) {
  return {
    archive: (id: number, reason: string) => api.post(`${base}/${id}/archive`, { reason }),
    bulkArchive: (ids: number[], reason: string) =>
      api.post<BulkArchiveRecordsResponse>(`${base}/bulk-archive`, { ids, reason }),
    restore: (id: number) => api.post<T>(`${base}/${id}/restore`),
    deletionImpact: (id: number) =>
      api.get<DeletionImpactResponse>(`${base}/${id}/deletion-impact`),
    purge: (id: number, request: ConfirmDeletionRequest) =>
      api.delete<HardDeleteOperationResult | null>(`${base}/${id}`, {
        ...withIfMatch(request.rowVersion),
        data: request,
      }),
  };
}

export type RecordArchiveApi<T> = ReturnType<typeof recordArchiveApi<T>>;

export const customerArchiveApi = recordArchiveApi<void>("/customers");
export const leadArchiveApi = recordArchiveApi<void>("/leads");
export const opportunityArchiveApi = recordArchiveApi<void>("/opportunities");
export const quoteArchiveApi = recordArchiveApi<void>("/quotes");

export const surveyArchiveApi = recordArchiveApi<void>("/surveys");
export const tenderArchiveApi = recordArchiveApi<void>("/tenders");
export const capabilityDocumentArchiveApi = recordArchiveApi<void>("/capability-documents");
