import {
  dateTimeLocalToIso,
  normalizeCurrency,
  todayIsoDate,
  toDateTimeLocalValue,
} from "@/lib/displaySettings";
import { getActiveCurrency } from "@/lib/numberFormat";
import type {
  PaymentAttachmentRequest,
  PaymentRequestResponse,
  PaymentRequestUpsertRequest,
} from "@/services/admin/types/finance";

export const emptyAttachment = (): PaymentAttachmentRequest => ({ fileName: "", filePath: "" });
export const emptyPayment = () => ({
  contractId: 0,
  vendorId: 0,
  contractPaymentMilestoneId: 0,
  constructionQsBatchId: 0,
  supplierInvoiceNumber: "",
  invoiceDate: todayIsoDate(),
  invoiceAmount: 0,
  currency: getActiveCurrency(),
  receivedAt: toDateTimeLocalValue(new Date()),
  assignedAccountantUserId: 0,
  attachments: [emptyAttachment()],
});
export type PaymentDraft = ReturnType<typeof emptyPayment>;

export const editPaymentDraft = (row: PaymentRequestResponse): PaymentDraft => ({
  contractId: row.contractId,
  vendorId: row.vendorId,
  contractPaymentMilestoneId: row.contractPaymentMilestoneId ?? 0,
  constructionQsBatchId: row.constructionQsBatchId ?? 0,
  supplierInvoiceNumber: row.supplierInvoiceNumber,
  invoiceDate: row.invoiceDate.slice(0, 10),
  invoiceAmount: row.invoiceAmount,
  currency: normalizeCurrency(row.currency),
  receivedAt: toDateTimeLocalValue(row.receivedAt),
  assignedAccountantUserId: row.assignedAccountantUserId,
  attachments: row.attachments
    .filter((item) => !item.projectDocumentId)
    .map((item) => ({ fileName: item.fileName, filePath: item.filePath })),
});

const hostRelativePath = (value: string) =>
  value.startsWith("/") &&
  !value.startsWith("//") &&
  !value.includes("\\") &&
  !value.includes("..") &&
  !value.includes("://");

export function paymentDraftPayload(form: PaymentDraft): PaymentRequestUpsertRequest | null {
  const attachments = form.attachments.filter(
    (item) => item.fileName.trim() || item.filePath.trim(),
  );
  const receivedAt = dateTimeLocalToIso(form.receivedAt);
  if (
    !receivedAt ||
    !(form.contractId > 0) ||
    !(form.vendorId > 0) ||
    !form.supplierInvoiceNumber.trim() ||
    !form.invoiceDate ||
    !(form.invoiceAmount > 0) ||
    !/^[A-Z]{3}$/.test(form.currency) ||
    !(form.assignedAccountantUserId > 0) ||
    attachments.some((item) => !item.fileName.trim() || !hostRelativePath(item.filePath.trim()))
  ) {
    return null;
  }

  return {
    ...form,
    supplierInvoiceNumber: form.supplierInvoiceNumber.trim(),
    receivedAt,
    contractPaymentMilestoneId: form.contractPaymentMilestoneId || null,
    constructionQsBatchId: form.constructionQsBatchId || null,
    attachments: attachments.map((item) => ({
      fileName: item.fileName.trim(),
      filePath: item.filePath.trim(),
    })),
  };
}
