export type HandoverStatus =
  "Draft" | "ReadyForHandover" | "HandedOver" | "Reopened" | "Cancelled" | "ReturnedByClient";

export interface HandoverChecklistItem {
  name: string;
  isCompleted: boolean;
  note?: string | null;
}

export interface HandoverReadiness {
  approvedRequiredAsBuiltCategories: number;
  requiredAsBuiltCategories: number;
  unresolvedPunchItems: number;
  approvedAcceptanceRecords: number;
  commissioningCompleted: boolean;
  checklistCompleted: boolean;
  isReady: boolean;
  hasRequiredTemplateList: boolean;
  missingRequiredTemplates: {
    code: string;
    nameVi: string;
    name: string;
    nameZh: string;
    nameJa: string;
  }[];
}

export interface HandoverStatusHistory {
  fromStatus?: HandoverStatus | null;
  toStatus: HandoverStatus;
  note?: string | null;
  changedByUserId: number;
  changedByName: string;
  changedAt: string;
}

export interface HandoverRecordResponse {
  archivedAt?: string | null;
  archivedByName?: string | null;
  archiveReason?: string | null;
  restoreUntil?: string | null;
  id: number;
  operationalProjectId: number;
  operationalProjectCode?: string | null;
  operationalProjectName?: string | null;
  projectManagerUserId?: number | null;
  /** Source design dossier; null when the record was made for the Project directly (Q-16). */
  designProjectId: number | null;
  designProjectName: string;
  handoverCode: string;
  title: string;
  description?: string | null;
  plannedHandoverDate: string;
  actualHandoverDate?: string | null;
  location?: string | null;
  responsibleUserId: number;
  responsibleUserName: string;
  commissioningCompleted: boolean;
  commissioningNotes?: string | null;
  checklistItems: HandoverChecklistItem[];
  documents: string[];
  signatories: string[];
  resolutionNote?: string | null;
  status: HandoverStatus;
  readiness: HandoverReadiness;
  statusHistory: HandoverStatusHistory[];
  submittedAt?: string | null;
  submittedByName?: string | null;
  handedOverAt?: string | null;
  handedOverByName?: string | null;
  reopenCount: number;
  createdAt: string;
  createdByUserId: number;
  updatedAt: string;
}

export interface HandoverRecordListResponse {
  items: HandoverRecordResponse[];
  total: number;
  page: number;
  pageSize: number;
  statusCounts: Partial<Record<HandoverStatus, number>>;
  readyCount: number;
}

export interface HandoverRecordListParams {
  archived?: boolean;
  operationalProjectId?: number;
  designProjectId?: number;
  responsibleUserId?: number;
  status?: HandoverStatus;
  plannedFrom?: string;
  plannedTo?: string;
  search?: string;
  readyOnly?: boolean;
  sortBy?: "date" | "code" | "title" | "project" | "status" | "updatedAt";
  sortDirection?: "asc" | "desc";
  page?: number;
  pageSize?: number;
}

export interface CreateHandoverRecordRequest {
  /** The Project; when null, the source dossier's Project. */
  operationalProjectId?: number | null;
  /** Optional source design dossier of the same Project. */
  designProjectId?: number | null;
  title: string;
  description?: string | null;
  plannedHandoverDate: string;
  location?: string | null;
  responsibleUserId: number;
  commissioningCompleted: boolean;
  commissioningNotes?: string | null;
  checklistItems: HandoverChecklistItem[];
  documents: string[];
  signatories: string[];
}

export type UpdateHandoverRecordRequest = Omit<
  CreateHandoverRecordRequest,
  "operationalProjectId" | "designProjectId"
>;

export interface TransitionHandoverStatusRequest {
  status: HandoverStatus;
  note?: string | null;
}
