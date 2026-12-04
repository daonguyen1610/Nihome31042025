import api, { withIdempotencyKey } from "@/lib/api";

export interface MeResponse {
  id: number;
  phoneNumber: string;
  fullName?: string;
  email?: string;
  /** Canonical RBAC role code; falls back to the legacy enum for legacy users. */
  role: string;
  /** RBAC role id. Null only for legacy users not yet backfilled. */
  roleId?: number | null;
  isActive: boolean;
  avatarUrl?: string;
}

export interface UserDocumentResponse {
  id: number;
  documentType: string;
  originalName: string;
  fileUrl: string;
  contentType: string;
  size: number;
  createdAt: string;
}

export const meApi = {
  // Bounded so a stalled session check ends in a retryable error, not an endless spinner.
  getMe: () => api.get<MeResponse>("/users/me", { timeout: 20_000 }),

  updateMe: (data: { fullName?: string; email?: string }, idempotencyKey?: string) =>
    api.put<MeResponse>("/users/me", data, withIdempotencyKey(idempotencyKey)),

  changePassword: (data: { currentPassword: string; newPassword: string }) =>
    api.post<{ message: string }>("/users/me/change-password", data),

  listDocuments: () => api.get<UserDocumentResponse[]>("/users/me/documents"),

  getDocumentContent: (id: number) =>
    api.get<Blob>(`/users/me/documents/${id}/content`, { responseType: "blob" }),

  uploadDocument: (file: File, documentType: string) => {
    const formData = new FormData();
    formData.append("file", file);
    formData.append("documentType", documentType);
    return api.post<UserDocumentResponse>("/users/me/documents", formData);
  },

  deleteDocument: (id: number) => api.delete<void>(`/users/me/documents/${id}`),
};
