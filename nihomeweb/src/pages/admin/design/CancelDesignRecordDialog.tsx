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
import { useI18n } from "@/lib/i18n";

/** Same limit as the server (`DesignRecordCancellation.MaxReasonLength`). */
const MAX_REASON_LENGTH = 1000;

interface CancelDesignRecordDialogProps {
  /** The record being cancelled, named by its code or title; null keeps the dialog closed. */
  subject: string | null;
  busy: boolean;
  error: string | null;
  onOpenChange: (open: boolean) => void;
  onConfirm: (reason: string) => void;
}

/** N-03: a design record is cancelled with a reason, never deleted. */
export const CancelDesignRecordDialog = ({
  subject,
  busy,
  error,
  onOpenChange,
  onConfirm,
}: CancelDesignRecordDialogProps) => {
  const { t } = useI18n();
  const [reason, setReason] = useState("");

  useEffect(() => {
    if (subject !== null) setReason("");
  }, [subject]);

  const trimmed = reason.trim();
  return (
    <Dialog open={subject !== null} onOpenChange={(open) => !busy && onOpenChange(open)}>
      <DialogContent className="max-w-lg" data-testid="design-cancel-dialog">
        <DialogHeader>
          <DialogTitle>{t("designCancel.title")}</DialogTitle>
          <DialogDescription>
            <span className="font-medium text-foreground">{subject}</span>
            {" · "}
            {t("designCancel.rule")}
          </DialogDescription>
        </DialogHeader>
        <div className="space-y-1.5">
          <Label htmlFor="design-cancel-reason">{t("designCancel.reasonLabel")} *</Label>
          <Textarea
            id="design-cancel-reason"
            value={reason}
            maxLength={MAX_REASON_LENGTH}
            rows={4}
            placeholder={t("designCancel.reasonPlaceholder")}
            onChange={(event) => setReason(event.target.value)}
            data-testid="design-cancel-reason"
          />
          {error ? (
            <p role="alert" className="text-sm text-destructive" data-testid="design-cancel-error">
              {error}
            </p>
          ) : null}
        </div>
        <DialogFooter>
          <Button variant="outline" disabled={busy} onClick={() => onOpenChange(false)}>
            {t("designCancel.keep")}
          </Button>
          <Button
            variant="destructive"
            disabled={busy || trimmed.length === 0}
            onClick={() => onConfirm(trimmed)}
            data-testid="design-cancel-confirm"
          >
            {busy ? <Loader2 className="mr-1 h-4 w-4 animate-spin" /> : null}
            {t("designCancel.confirm")}
          </Button>
        </DialogFooter>
      </DialogContent>
    </Dialog>
  );
};

/** Shows why a record was cancelled, under its row. */
export const CancelReasonNote = ({ reason }: { reason?: string | null }) => {
  const { t } = useI18n();
  if (!reason) return null;
  return (
    <p className="mt-1 text-xs text-muted-foreground" data-testid="design-cancel-reason-note">
      {t("designCancel.reasonShown")}: {reason}
    </p>
  );
};
