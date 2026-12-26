import { AdminFormFooter } from "@/components/admin/AdminFormFooter";
import { useEffect, useState } from "react";
import { Loader2 } from "lucide-react";
import { Button } from "@/components/ui/button";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import { Label } from "@/components/ui/label";
import { Textarea } from "@/components/ui/textarea";
import { useUiError } from "@/hooks/useUiError";
import { isConcurrencyConflict } from "@/lib/apiError";
import { useI18n } from "@/lib/i18n";
import { adminApi, type ContractResponse } from "@/services/adminApi";

/** Mirrors ContractService.MinCancelReasonLength / MaxCancelReasonLength; the server checks again. */
const MIN_REASON_LENGTH = 10;
const MAX_REASON_LENGTH = 1000;

interface Props {
  contract: ContractResponse;
  open: boolean;
  /** Holder of the cancel-signed permission cancelling a signed contract: the reason is required. */
  signed: boolean;
  onClose: () => void;
  onDone: () => Promise<void>;
}

/**
 * Cancels a contract. A signed contract is cancelled by whoever holds the cancel-signed permission,
 * with a required reason and the changes listed first; any other cancel takes an optional reason.
 */
export const ContractCancelDialog = ({ contract, open, signed, onClose, onDone }: Props) => {
  const { t } = useI18n();
  const uiError = useUiError();
  const [reason, setReason] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    if (!open) return;
    setReason("");
    setError(null);
  }, [open]);

  const length = reason.trim().length;
  const ready = signed ? length >= MIN_REASON_LENGTH : true;
  const hasBoq = contract.direction === "Upstream" && Boolean(contract.signedDate);

  const submit = async () => {
    if (busy || !ready) return;
    setBusy(true);
    setError(null);
    try {
      if (signed) {
        await adminApi.cancelSignedContract(contract.id, {
          reason: reason.trim(),
          rowVersion: contract.rowVersion,
        });
      } else {
        await adminApi.transitionContract(
          contract.id,
          "Cancelled",
          contract.rowVersion,
          reason.trim() || undefined,
        );
      }
      await onDone();
      onClose();
    } catch (err) {
      setError(uiError(err));
      if (isConcurrencyConflict(err)) await onDone();
    } finally {
      setBusy(false);
    }
  };

  return (
    <Dialog open={open} onOpenChange={(next) => (!next && !busy ? onClose() : null)}>
      <DialogContent
        className="flex max-w-md flex-col [overflow-wrap:anywhere]"
        data-testid="contract-cancel-dialog"
      >
        <DialogHeader>
          <DialogTitle>
            {t("contracts.cancel.title", { number: contract.contractNumber })}
          </DialogTitle>
          <DialogDescription>{t("contracts.cancel.description")}</DialogDescription>
        </DialogHeader>
        <div className="space-y-4 py-2">
          <ul className="list-disc space-y-1 rounded-lg border border-border bg-muted/30 py-3 pl-8 pr-3 text-sm">
            <li>{t("contracts.cancel.effectStatus")}</li>
            {signed && <li>{t("contracts.cancel.effectOpportunity")}</li>}
            {hasBoq && <li>{t("contracts.cancel.effectBoq")}</li>}
            {signed && <li>{t("contracts.cancel.effectKept")}</li>}
          </ul>
          <div className="space-y-1.5">
            <Label htmlFor="contract-cancel-reason">
              {signed ? `${t("contracts.cancel.reason")} *` : t("contracts.cancel.reasonOptional")}
            </Label>
            <Textarea
              id="contract-cancel-reason"
              value={reason}
              rows={3}
              maxLength={MAX_REASON_LENGTH}
              onChange={(event) => setReason(event.target.value)}
              aria-describedby="contract-cancel-reason-hint"
            />
            <p id="contract-cancel-reason-hint" className="text-xs text-muted-foreground">
              {signed
                ? t("contracts.cancel.reasonHint", { min: MIN_REASON_LENGTH })
                : t("contracts.cancel.reasonHintOptional")}
            </p>
          </div>
          {error && (
            <p role="alert" className="text-sm text-destructive">
              {error}
            </p>
          )}
        </div>
        <AdminFormFooter sticky>
          <Button type="button" variant="outline" onClick={onClose} disabled={busy}>
            {t("contracts.cancel.keep")}
          </Button>
          <Button
            type="button"
            variant="destructive"
            onClick={() => void submit()}
            disabled={!ready || busy}
          >
            {busy ? <Loader2 className="mr-1 h-4 w-4 animate-spin" /> : null}
            {t("contracts.cancel.submit")}
          </Button>
        </AdminFormFooter>
      </DialogContent>
    </Dialog>
  );
};
