import { useEffect, useState } from "react";
import { Loader2 } from "lucide-react";
import { Button } from "@/components/ui/button";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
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
  onClose: () => void;
  onDone: () => Promise<void>;
}

/**
 * Cancels a signed contract with a reason, to undo a signing made by mistake or test data. The
 * dialog says what changes next to the contract, so the person knows before confirming.
 */
export const ContractCancelSignedDialog = ({ contract, open, onClose, onDone }: Props) => {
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
  const ready = length >= MIN_REASON_LENGTH && length <= MAX_REASON_LENGTH;

  const submit = async () => {
    setBusy(true);
    setError(null);
    try {
      await adminApi.cancelSignedContract(contract.id, {
        reason: reason.trim(),
        rowVersion: contract.rowVersion,
      });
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
      <DialogContent className="w-[95vw] max-w-md" data-testid="contract-cancel-signed-dialog">
        <DialogHeader>
          <DialogTitle>
            {t("contracts.cancelSigned.title", { number: contract.contractNumber })}
          </DialogTitle>
          <DialogDescription>{t("contracts.cancelSigned.description")}</DialogDescription>
        </DialogHeader>
        <div className="space-y-4 py-2">
          <ul className="list-disc space-y-1 rounded-lg border border-border bg-muted/30 py-3 pl-8 pr-3 text-sm">
            <li>{t("contracts.cancelSigned.effectStatus")}</li>
            <li>{t("contracts.cancelSigned.effectOpportunity")}</li>
            <li>{t("contracts.cancelSigned.effectKept")}</li>
          </ul>
          <div className="space-y-1.5">
            <Label htmlFor="contract-cancel-signed-reason">
              {t("contracts.cancelSigned.reason")} *
            </Label>
            <Textarea
              id="contract-cancel-signed-reason"
              value={reason}
              rows={3}
              maxLength={MAX_REASON_LENGTH}
              onChange={(event) => setReason(event.target.value)}
              aria-describedby="contract-cancel-signed-reason-hint"
            />
            <p id="contract-cancel-signed-reason-hint" className="text-xs text-muted-foreground">
              {t("contracts.cancelSigned.reasonHint", { min: MIN_REASON_LENGTH })}
            </p>
          </div>
          {error && (
            <p role="alert" className="text-sm text-destructive">
              {error}
            </p>
          )}
        </div>
        <DialogFooter className="flex-col-reverse gap-2 sm:flex-row">
          <Button type="button" variant="outline" onClick={onClose} disabled={busy}>
            {t("contracts.cancelSigned.keep")}
          </Button>
          <Button
            type="button"
            variant="destructive"
            onClick={() => void submit()}
            disabled={!ready || busy}
          >
            {busy ? <Loader2 className="mr-1 h-4 w-4 animate-spin" /> : null}
            {t("contracts.cancelSigned.submit")}
          </Button>
        </DialogFooter>
      </DialogContent>
    </Dialog>
  );
};
