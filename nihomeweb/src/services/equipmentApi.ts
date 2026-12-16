import api, { withIdempotencyKey } from "@/lib/api";
import { randomId } from "@/lib/randomId";
import { postIdempotent } from "@/services/admin/helpers";

export const EQUIPMENT_KINDS = ["Machinery", "Surveying", "Tool"] as const;
export type EquipmentKind = (typeof EQUIPMENT_KINDS)[number];
export const EQUIPMENT_STATUSES = ["Active", "InService", "Retired"] as const;
export type EquipmentStatus = (typeof EQUIPMENT_STATUSES)[number];
export type EquipmentTransferStatus = "Pending" | "Confirmed" | "Cancelled";
export type EquipmentRequestKind = "Repair" | "Calibration";
export type EquipmentRequestStatus = "Open" | "InProgress" | "Done" | "Cancelled";
export type EquipmentServiceKind = "Maintenance" | "Calibration";

/** A project (site), or the company warehouse when every field is null. */
export interface EquipmentPlace {
  projectId: number | null;
  projectCode: string | null;
  projectName: string | null;
}

export interface EquipmentListItem {
  id: number;
  code: string;
  name: string;
  kind: EquipmentKind;
  status: EquipmentStatus;
  serialNumber: string | null;
  place: EquipmentPlace;
  holderUserId: number;
  holderName: string;
  serviceKind: EquipmentServiceKind;
  nextServiceDueOn: string | null;
  serviceOverdue: boolean;
  hasPendingTransfer: boolean;
  openRequestKind: EquipmentRequestKind | null;
  rowVersion: string;
}

export interface EquipmentList {
  total: number;
  page: number;
  pageSize: number;
  items: EquipmentListItem[];
  overdueCount: number;
  overdueCalibrationCount: number;
}

export interface EquipmentTransfer {
  id: number;
  status: EquipmentTransferStatus;
  from: EquipmentPlace;
  to: EquipmentPlace;
  note: string | null;
  createdByUserId: number;
  createdByName: string;
  createdAt: string;
  confirmerUserId: number;
  confirmerName: string;
  conditionOnReceipt: string | null;
  confirmedAt: string | null;
  cancelledAt: string | null;
  canConfirm: boolean;
  canCancel: boolean;
  rowVersion: string;
}

export interface EquipmentRequest {
  id: number;
  kind: EquipmentRequestKind;
  status: EquipmentRequestStatus;
  description: string;
  requestedByUserId: number;
  requestedByName: string;
  requestedAt: string;
  handlerName: string | null;
  acceptedAt: string | null;
  conditionAfter: string | null;
  completedAt: string | null;
  cancelledAt: string | null;
  canAccept: boolean;
  canComplete: boolean;
  canCancel: boolean;
  rowVersion: string;
}

export interface EquipmentServiceLog {
  id: number;
  kind: EquipmentServiceKind;
  doneOn: string;
  note: string | null;
  recordedByName: string;
  recordedAt: string;
  requestId: number | null;
}

export interface EquipmentDocument {
  id: number;
  fileName: string;
  fileSize: number;
  addedByName: string;
  createdAt: string;
}
export interface EquipmentDetail {
  item: EquipmentListItem;
  purchasedOn: string | null;
  condition: string | null;
  serviceCycleMonths: number | null;
  transfers: EquipmentTransfer[];
  requests: EquipmentRequest[];
  serviceLogs: EquipmentServiceLog[];
  documents: EquipmentDocument[];
}

export interface EquipmentPerson {
  userId: number;
  name: string;
  roleLabelKey: string | null;
  roleName: string | null;
}

export interface EquipmentProjectOption {
  id: number;
  code: string;
  name: string;
}

export interface EquipmentFields {
  code: string;
  name: string;
  kind: EquipmentKind;
  serialNumber: string | null;
  purchasedOn: string | null;
  condition: string | null;
  holderUserId: number;
  serviceCycleMonths: number | null;
  nextServiceDueOn: string | null;
}

export interface EquipmentListQuery {
  search?: string;
  projectId?: number;
  atCompany?: boolean;
  kind?: EquipmentKind;
  status?: EquipmentStatus;
  overdue?: boolean;
  page: number;
  pageSize: number;
}

const base = "/equipment";

export const equipmentApi = {
  list: (query: EquipmentListQuery) => api.get<EquipmentList>(base, { params: query }),
  get: (id: number) => api.get<EquipmentDetail>(`${base}/${id}`),
  places: () => api.get<EquipmentProjectOption[]>(`${base}/places`),
  uploadDocument: (id: number, file: File) => {
    const form = new FormData();
    form.append("file", file);
    return api.post<EquipmentDetail>(
      `${base}/${id}/documents`,
      form,
      withIdempotencyKey(randomId()),
    );
  },
  document: (id: number, documentId: number) =>
    api.get<Blob>(`${base}/${id}/documents/${documentId}/content`, { responseType: "blob" }),
  deleteDocument: (id: number, documentId: number) =>
    api.delete<EquipmentDetail>(`${base}/${id}/documents/${documentId}`),
  holders: () => api.get<EquipmentPerson[]>(`${base}/holders`),
  confirmers: () => api.get<EquipmentPerson[]>(`${base}/confirmers`),
  create: (body: EquipmentFields & { projectId: number | null }) =>
    postIdempotent<EquipmentDetail>(base, body),
  update: (id: number, body: EquipmentFields & { rowVersion: string }) =>
    api.put<EquipmentDetail>(`${base}/${id}`, body),
  retire: (id: number, rowVersion: string) =>
    postIdempotent<EquipmentDetail>(`${base}/${id}/retire`, { rowVersion }),
  reactivate: (id: number, rowVersion: string) =>
    postIdempotent<EquipmentDetail>(`${base}/${id}/reactivate`, { rowVersion }),
  recordService: (id: number, body: { doneOn: string; note: string | null; rowVersion: string }) =>
    postIdempotent<EquipmentDetail>(`${base}/${id}/service-logs`, body),
  createTransfer: (
    id: number,
    body: { toProjectId: number | null; confirmerUserId: number; note: string | null },
  ) => postIdempotent<EquipmentDetail>(`${base}/${id}/transfers`, body),
  confirmTransfer: (transferId: number, body: { conditionOnReceipt: string; rowVersion: string }) =>
    postIdempotent<EquipmentDetail>(`${base}/transfers/${transferId}/confirm`, body),
  cancelTransfer: (transferId: number, rowVersion: string) =>
    postIdempotent<EquipmentDetail>(`${base}/transfers/${transferId}/cancel`, { rowVersion }),
  createRequest: (id: number, body: { kind: EquipmentRequestKind; description: string }) =>
    postIdempotent<EquipmentDetail>(`${base}/${id}/requests`, body),
  acceptRequest: (requestId: number, rowVersion: string) =>
    postIdempotent<EquipmentDetail>(`${base}/requests/${requestId}/accept`, { rowVersion }),
  completeRequest: (requestId: number, body: { conditionAfter: string; rowVersion: string }) =>
    postIdempotent<EquipmentDetail>(`${base}/requests/${requestId}/complete`, body),
  cancelRequest: (requestId: number, rowVersion: string) =>
    postIdempotent<EquipmentDetail>(`${base}/requests/${requestId}/cancel`, { rowVersion }),
};
