import type { ConstructionDrawingResponse } from "./constructionTasks";
import type { ProjectDocumentSyncStatus } from "./operationalProjects";

export type PunchStatus = "Open" | "InProgress" | "Fixed" | "Verified" | "Cancelled";

export interface PunchEvidenceResponse {
  locked: boolean;
  files: PunchEvidenceFile[];
  pins: PunchPin[];
  drawings: ConstructionDrawingResponse[];
}

export interface PunchEvidenceFile {
  id: number;
  fileName: string;
  contentType: string;
  reopenCycle: number;
  createdAt: string;
  createdByName: string | null;
  syncStatus: ProjectDocumentSyncStatus;
}

export interface PunchPinPosition {
  reopenCycle: number;
  ifcReleaseItemId: number;
  page: number;
  x: number;
  y: number;
}

export interface PunchPin extends PunchPinPosition {
  id: number;
  reopenCycle: number;
  createdAt: string;
  drawing: ConstructionDrawingResponse | null;
}

export type PunchSeverity = "Low" | "Medium" | "High" | "Critical";

export type PunchRootCause =
  "Unclassified" | "Design" | "Construction" | "Material" | "ClientChange" | "Other";

export interface PunchItemResponse {
  id: number;
  operationalProjectId: number;
  operationalProjectCode?: string | null;
  operationalProjectName?: string | null;
  /** The source design dossier, when the record came from one; it always belongs to the same Project. */
  designProjectId: number | null;
  designProjectCode?: string | null;
  designProjectName?: string | null;
  punchCode: string;
  title: string;
  description?: string | null;
  location?: string | null;
  severity: PunchSeverity;
  status: PunchStatus;
  rootCause: PunchRootCause;
  responsibleDesignUserId?: number | null;
  responsibleDesignUserName?: string | null;
  rootCauseNote?: string | null;
  rootCauseConfirmedAt?: string | null;
  rootCauseConfirmedByUserId?: number | null;
  rootCauseConfirmedByName?: string | null;
  assigneeUserId?: number | null;
  assigneeName?: string | null;
  deadline?: string | null;
  resolutionNote?: string | null;
  reopenCount: number;
  verifiedAt?: string | null;
  verifiedByUserId?: number | null;
  verifiedByName?: string | null;
  note?: string | null;
  isOverdue: boolean;
  overdueDays?: number;
  createdAt: string;
  updatedAt: string;
}

export interface PunchItemListResponse {
  total: number;
  page: number;
  pageSize: number;
  items: PunchItemResponse[];
  statusCounts: Partial<Record<PunchStatus, number>>;
  overdueCount: number;
}

export interface PunchItemListParams {
  operationalProjectId?: number;
  designProjectId?: number;
  assigneeUserId?: number;
  status?: string;
  severity?: string;
  openOnly?: boolean;
  overdueOnly?: boolean;
  dueFrom?: string;
  dueTo?: string;
  search?: string;
  page?: number;
  pageSize?: number;
}

export interface CreatePunchItemRequest {
  operationalProjectId?: number | null;
  designProjectId?: number | null;
  punchCode?: string | null;
  title: string;
  description?: string | null;
  location?: string | null;
  severity: PunchSeverity;
  assigneeUserId?: number | null;
  deadline?: string | null;
  note?: string | null;
}

export interface UpdatePunchItemRequest {
  title: string;
  description?: string | null;
  location?: string | null;
  severity: PunchSeverity;
  assigneeUserId?: number | null;
  deadline?: string | null;
  resolutionNote?: string | null;
  note?: string | null;
}

export interface TransitionPunchStatusRequest {
  status: PunchStatus;
  resolutionNote?: string | null;
  rootCause?: PunchRootCause | null;
  responsibleDesignUserId?: number | null;
  rootCauseNote?: string | null;
  /** Verify only: the source dossier, set once when the item has none. */
  designProjectId?: number | null;
}

export interface BulkDeletePunchItemsRequest {
  ids: number[];
}

export interface PunchItemBulkDeleteFailure {
  id: number;
  punchCode: string;
  code?: string | null;
  message: string;
}

export interface PunchItemBulkDeleteResponse {
  requested: number;
  deleted: number;
  failures: PunchItemBulkDeleteFailure[];
}
