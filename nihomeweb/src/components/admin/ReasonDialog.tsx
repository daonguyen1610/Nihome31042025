import { useState, type ReactNode } from "react";
import { Button } from "@/components/ui/button";
import {
  Dialog,
  DialogContent,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import { Textarea } from "@/components/ui/textarea";
import { useI18n } from "@/lib/i18n";

/** Asks for the reason of a rejection. The reason is required, as the browser prompt it replaces was. */
export function ReasonDialog({
  open,
  title,
  confirmLabel,
  placeholder,
  description,
  label,
  maxLength,
  minLength = 1,
  onCancel,
  onConfirm,
}: {
  open: boolean;
  title: string;
  confirmLabel: string;
  /** An example of a good reason. */
  placeholder?: string;
  /** What happened and what the reason is for, above the field. */
  description?: ReactNode;
  /** The question the field answers; the title names the field when there is none. */
  label?: string;
  maxLength?: number;
  minLength?: number;
  onCancel: () => void;
  /** Resolve to false to keep the typed reason for a retry. */
  onConfirm: (reason: string) => void | Promise<boolean | void>;
}) {
  const { t } = useI18n();
  const [reason, setReason] = useState("");
  const [busy, setBusy] = useState(false);
  const tooShort = reason.trim().length < minLength;
  const close = () => {
    setReason("");
    onCancel();
  };
  return (
    <Dialog open={open} onOpenChange={(next) => !next && close()}>
      <DialogContent className="sm:max-w-md" aria-describedby={undefined}>
        <form
          className="space-y-4"
          onSubmit={async (event) => {
            event.preventDefault();
            // The dialog is portalled but React still bubbles submit to a form that opened it.
            event.stopPropagation();
            if (tooShort || busy) return;
            setBusy(true);
            const saved = await onConfirm(reason);
            setBusy(false);
            if (saved !== false) setReason("");
          }}
        >
          <DialogHeader>
            <DialogTitle>{title}</DialogTitle>
          </DialogHeader>
          {description}
          {label && <p className="text-sm font-medium text-foreground">{label}</p>}
          <Textarea
            aria-label={label ?? title}
            maxLength={maxLength}
            value={reason}
            placeholder={placeholder}
            onChange={(event) => setReason(event.target.value)}
            rows={4}
            autoFocus
          />
          <DialogFooter>
            <Button type="button" variant="outline" onClick={close}>
              {t("common.cancel")}
            </Button>
            <Button type="submit" disabled={tooShort || busy}>
              {confirmLabel}
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  );
}
