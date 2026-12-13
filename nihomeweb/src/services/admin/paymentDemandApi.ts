import api from "@/lib/api";

export type PaymentDemandKind = "Notice" | "Letter";

export interface PaymentDemand {
  id: number;
  milestoneId: number;
  kind: PaymentDemandKind;
  fileName: string;
  dueDate: string;
  createdAt: string;
  sentDate: string | null;
  sentByName: string | null;
}

export interface PaymentDemandSettings {
  noticeDays: number;
  letterDays: number;
  templates: { kind: PaymentDemandKind; fileName: string; updatedAt: string | null }[];
}

const settingsPath = "/site-settings/payment-demands";

export const paymentDemandApi = {
  list: (contractId: number) =>
    api.get<PaymentDemand[]>(`/contracts/${contractId}/payment-demands`),
  file: (contractId: number, id: number) =>
    api.get<Blob>(`/contracts/${contractId}/payment-demands/${id}/file`, { responseType: "blob" }),
  markSent: (contractId: number, id: number, sentDate: string) =>
    api.put<PaymentDemand>(`/contracts/${contractId}/payment-demands/${id}/sent`, { sentDate }),
  settings: () => api.get<PaymentDemandSettings>(settingsPath),
  saveDays: (noticeDays: number, letterDays: number) =>
    api.put<PaymentDemandSettings>(settingsPath, { noticeDays, letterDays }),
  templateFile: (kind: PaymentDemandKind) =>
    api.get<Blob>(`${settingsPath}/templates/${kind}`, { responseType: "blob" }),
  uploadTemplate: (kind: PaymentDemandKind, file: File) => {
    const form = new FormData();
    form.append("file", file);
    return api.put<PaymentDemandSettings>(`${settingsPath}/templates/${kind}`, form, {
      headers: { "Content-Type": "multipart/form-data" },
    });
  },
  resetTemplate: (kind: PaymentDemandKind) =>
    api.delete<PaymentDemandSettings>(`${settingsPath}/templates/${kind}`),
};
