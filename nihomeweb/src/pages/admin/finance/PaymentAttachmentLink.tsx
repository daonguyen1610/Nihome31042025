import { useState } from "react";
import { useUiError } from "@/hooks/useUiError";
import { saveBlob } from "@/lib/boqWorkbook";
import { getPaymentAttachment } from "@/services/admin/financeApi";
import type { PaymentAttachmentResponse } from "@/services/admin/types/finance";

const linkClass = "break-words text-primary underline-offset-4 hover:underline";

export function PaymentAttachmentLink({
  paymentId,
  attachment,
  revisionNumber,
}: {
  paymentId: number;
  attachment: PaymentAttachmentResponse;
  revisionNumber?: number;
}) {
  const uiError = useUiError();
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);

  if (!attachment.projectDocumentId) {
    return (
      <a href={attachment.filePath} target="_blank" rel="noreferrer noopener" className={linkClass}>
        {attachment.fileName}
      </a>
    );
  }

  async function download() {
    setError("");
    setBusy(true);
    try {
      const { data } = await getPaymentAttachment(paymentId, attachment.id, revisionNumber);
      saveBlob(data, attachment.fileName);
    } catch (cause) {
      setError(uiError(cause));
    } finally {
      setBusy(false);
    }
  }

  return (
    <span>
      <button type="button" className={linkClass} disabled={busy} onClick={() => void download()}>
        {attachment.fileName}
      </button>
      {error && (
        <span role="alert" className="block text-sm text-destructive">
          {error}
        </span>
      )}
    </span>
  );
}
