import api from "@/lib/api";

export interface ApprovalEmailTemplate {
  code: string;
  nameKey: string;
  kind: string;
  enabled: boolean;
  subject: string;
  body: string;
  /** ADMIN-written texts by language (en, zh, ja); a language left out sends the Vietnamese text. */
  translations: Record<string, { subject: string; body: string }>;
  tokens: string[];
  subjectTokens: string[];
  updatedAt: string;
  rowVersion: string;
}

export interface ApprovalEmailQueueItem {
  id: number;
  templateCode: string;
  kind: string;
  status: "Pending" | "Sending" | "Sent" | "NeedsAction";
  recipientName: string | null;
  toEmail: string;
  attemptCount: number;
  nextAttemptAt: string;
  lastErrorCode: string | null;
  skippedCcJson: string;
  refEntityType: string;
  refEntityId: number;
  createdAt: string;
  sentAt: string | null;
}

export const approvalEmailsApi = {
  listEnabledApprovalEmails: () => api.get<string[]>("/approval-emails/enabled"),
  listApprovalEmailTemplates: () => api.get<ApprovalEmailTemplate[]>("/approval-emails/templates"),
  saveApprovalEmailTemplate: (
    code: string,
    data: {
      enabled: boolean;
      subject: string;
      body: string;
      rowVersion: string;
      translations: Record<string, { subject: string; body: string }>;
    },
  ) => api.put<ApprovalEmailTemplate>(`/approval-emails/templates/${code}`, data),
  previewApprovalEmailTemplate: (code: string, data: { subject: string; body: string }) =>
    api.post<{ subject: string; body: string }>(`/approval-emails/templates/${code}/preview`, data),
  listApprovalEmails: (params?: { status?: string; code?: string; skip?: number; take?: number }) =>
    api.get<{ total: number; items: ApprovalEmailQueueItem[] }>("/approval-emails", { params }),
  resendApprovalEmail: (id: number) => api.post<void>(`/approval-emails/${id}/resend`),
};
