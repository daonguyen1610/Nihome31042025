import { useState, type ReactNode } from "react";
import { Check, X } from "lucide-react";
import { Button } from "@/components/ui/button";
import {
  Dialog,
  DialogContent,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import { Label } from "@/components/ui/label";
import { Textarea } from "@/components/ui/textarea";
import { useAppSelector } from "@/store";
import { useI18n } from "@/lib/i18n";

interface ConstructionReviewActionsProps {
  allowed: boolean;
  status: string;
  createdByUserId?: number | null;
  lastEditedByUserId?: number | null;
  /** The status this step acts on. Defaults to the Phòng CM review of the older records. */
  pendingStatus?: string;
  /** QA/QC dossier steps: the site check (reason optional) and the Phòng CM step; both return a dossier with a reason. */
  step?: "site" | "cm";
  allowApprove?: boolean;
  allowOwnReturn?: boolean;
  returnLabelKey?: string;
  approveLabelKey?: string;
  decisionError?: string | null;
  decisionNote?: ReactNode;
  /** In a list, where many rows offer the same step, no row may look like the page's main action. */
  quiet?: boolean;
  onDecide: (approved: boolean, reason: string) => Promise<boolean>;
}

export function ConstructionReviewActions({
  allowed,
  status,
  createdByUserId,
  lastEditedByUserId,
  pendingStatus = "PendingCmReview",
  step,
  allowApprove = true,
  allowOwnReturn = false,
  returnLabelKey,
  approveLabelKey,
  decisionError,
  decisionNote,
  quiet,
  onDecide,
}: ConstructionReviewActionsProps) {
  const { t } = useI18n();
  const currentUserId = useAppSelector((state) => state.auth.user?.userId);
  const [open, setOpen] = useState(false);
  const [approved, setApproved] = useState(true);
  const [reason, setReason] = useState("");
  const [busy, setBusy] = useState(false);

  if (!allowed || status !== pendingStatus) return null;
  const site = step === "site";
  const reasonRequired = !(site && approved);
  // Nobody reviews their own record: the buttons stay, greyed, with the reason.
  const ownRecord =
    (createdByUserId != null && createdByUserId === currentUserId) ||
    (lastEditedByUserId != null && lastEditedByUserId === currentUserId);

  const openDialog = (nextApproved: boolean) => {
    setApproved(nextApproved);
    setReason("");
    setOpen(true);
  };

  const confirm = async () => {
    if (reasonRequired && !reason.trim()) return;
    setBusy(true);
    try {
      const saved = await onDecide(approved, reason.trim());
      if (!saved) return;
      setOpen(false);
      setReason("");
    } finally {
      setBusy(false);
    }
  };

  return (
    <>
      <div className="flex flex-wrap gap-2">
        {allowApprove && (
          <Button
            size="sm"
            variant={quiet ? "outline" : "default"}
            disabled={ownRecord}
            onClick={() => openDialog(true)}
          >
            <Check className="mr-2 h-4 w-4" />
            {t(
              approveLabelKey ??
                (site ? "construction.qaQc.siteCheck.done" : "construction.common.approve"),
            )}
          </Button>
        )}
        <Button
          size="sm"
          variant="outline"
          className="text-destructive hover:text-destructive"
          disabled={ownRecord && !allowOwnReturn}
          onClick={() => openDialog(false)}
        >
          <X className="mr-2 h-4 w-4" />
          {t(
            returnLabelKey ??
              (step ? "construction.qaQc.returnAction" : "construction.common.reject"),
          )}
        </Button>
        {ownRecord && !allowOwnReturn && (
          <p role="status" className="w-full text-xs text-muted-foreground">
            {t("cmAreas.independentReviewer")}
          </p>
        )}
      </div>
      <Dialog open={open} onOpenChange={(nextOpen) => !busy && setOpen(nextOpen)}>
        <DialogContent>
          <DialogHeader>
            <DialogTitle>
              {t(
                approved
                  ? (approveLabelKey ??
                      (site ? "construction.qaQc.siteCheck.title" : "construction.cm.approveTitle"))
                  : (returnLabelKey ??
                      (step ? "construction.qaQc.returnTitle" : "construction.cm.rejectTitle")),
              )}
            </DialogTitle>
          </DialogHeader>
          {decisionNote}
          <div className="space-y-1.5">
            <Label htmlFor="review-reason">
              {t(
                site && approved
                  ? "construction.qaQc.siteCheck.noteOptional"
                  : step && !approved
                    ? "construction.qaQc.returnReason"
                    : "construction.cm.decisionReason",
              )}
            </Label>
            <Textarea
              id="review-reason"
              required={reasonRequired}
              maxLength={2000}
              value={reason}
              onChange={(event) => setReason(event.target.value)}
            />
          </div>
          {decisionError && (
            <p className="text-sm text-destructive" role="alert">
              {decisionError}
            </p>
          )}
          <DialogFooter>
            <Button variant="outline" disabled={busy} onClick={() => setOpen(false)}>
              {t("common.cancel")}
            </Button>
            <Button
              variant={approved ? "default" : "destructive"}
              disabled={busy || (reasonRequired && !reason.trim())}
              onClick={() => void confirm()}
            >
              {t("common.confirm")}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>
    </>
  );
}
