import { Button } from "@/components/ui/button";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import { FieldScope } from "@/components/ui/field-scope";
import { Label } from "@/components/ui/label";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import { Textarea } from "@/components/ui/textarea";
import { useI18n } from "@/lib/i18n";
import type { QuoteApprovalChainStep } from "@/services/admin/types/quotes";

type Props = {
  approvalCandidates: QuoteApprovalChainStep[] | null;
  siteCheckNoApproverKey?: string;
  stepLabels?: string[];
  noApproverLabels?: string[];
  description?: string;
  approverIds: Record<number, number>;
  setApproverIds: React.Dispatch<React.SetStateAction<Record<number, number>>>;
  onClose: () => void;
  lateNotice: string | null;
  lateReason: string | null;
  setLateReason: (reason: string) => void;
  submit: () => void;
  busy: boolean;
  formError?: string | null;
  finalNoApproverKey?: string;
  distinctApproversKey?: string;
};

export function ResourceApprovalDialog({
  approvalCandidates,
  siteCheckNoApproverKey,
  stepLabels,
  noApproverLabels,
  description,
  approverIds,
  setApproverIds,
  lateNotice,
  lateReason,
  setLateReason,
  onClose,
  submit,
  busy,
  formError,
  finalNoApproverKey,
  distinctApproversKey,
}: Props) {
  const { t } = useI18n();
  const selected = Object.values(approverIds);
  const repeated = new Set(selected).size < selected.length;
  return (
    <Dialog
      open={approvalCandidates !== null}
      onOpenChange={(open) => {
        if (!open && !busy) onClose();
      }}
    >
      <DialogContent>
        <DialogHeader>
          <DialogTitle>{t("procurement.request.selectApprovers")}</DialogTitle>
          <DialogDescription>
            {description ?? t("procurement.request.selectApproversHint")}
          </DialogDescription>
        </DialogHeader>
        {approvalCandidates?.map((step, index) => (
          <div className="space-y-2" key={step.order}>
            <Label htmlFor={`material-approver-${step.order}`}>
              {stepLabels?.[index] ?? step.name}
            </Label>
            {step.candidates.length ? (
              <Select
                disabled={busy}
                value={String(approverIds[step.order] ?? "")}
                onValueChange={(id) =>
                  setApproverIds((picks) => ({ ...picks, [step.order]: Number(id) }))
                }
              >
                <SelectTrigger id={`material-approver-${step.order}`}>
                  <SelectValue placeholder={t("procurement.request.selectApprover")} />
                </SelectTrigger>
                <SelectContent>
                  {step.candidates.map((candidate) => (
                    <SelectItem key={candidate.id} value={String(candidate.id)}>
                      {candidate.name}
                    </SelectItem>
                  ))}
                </SelectContent>
              </Select>
            ) : (
              <p className="text-sm text-destructive">
                {noApproverLabels?.[index] ??
                  t(
                    (index === 0 ? siteCheckNoApproverKey : finalNoApproverKey) ||
                      "procurement.request.noApprover",
                    { stepName: step.name },
                  )}
              </p>
            )}
          </div>
        ))}
        {repeated && distinctApproversKey && (
          <p className="text-sm text-destructive" role="status">
            {t(distinctApproversKey)}
          </p>
        )}
        {lateReason !== null && (
          <FieldScope className="space-y-2">
            <Label>{t("procurement.request.lateNotice.reason")}</Label>
            <p id="late-notice" role="status" className="text-sm text-warning-strong">
              {lateNotice}
            </p>
            <Textarea
              autoFocus
              required
              readOnly={busy}
              value={lateReason}
              maxLength={2000}
              aria-invalid={lateReason.trim().length < 3}
              aria-describedby="late-notice late-reason-hint"
              onChange={(event) => setLateReason(event.target.value)}
            />
            <p id="late-reason-hint" className="text-sm text-muted-foreground">
              {t("procurement.request.lateNotice.reasonHint")}
            </p>
          </FieldScope>
        )}
        {formError && (
          <p className="text-sm text-destructive" role="alert">
            {formError}
          </p>
        )}
        <DialogFooter>
          <Button variant="outline" onClick={() => onClose()} disabled={busy}>
            {t("common.cancel")}
          </Button>
          <Button
            onClick={submit}
            disabled={
              busy ||
              (lateReason !== null && lateReason.trim().length < 3) ||
              !approvalCandidates?.every((step) => approverIds[step.order]) ||
              new Set(Object.values(approverIds)).size !== approvalCandidates?.length
            }
          >
            {t("procurement.action.submit")}
          </Button>
        </DialogFooter>
      </DialogContent>
    </Dialog>
  );
}
