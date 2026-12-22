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
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import { useI18n } from "@/lib/i18n";
import type { QuoteApprovalChainStep } from "@/services/admin/types/quotes";

type Props = {
  approvalCandidates: QuoteApprovalChainStep[] | null;
  siteCheckNoApproverKey?: string;
  approverIds: Record<number, number>;
  setApproverIds: React.Dispatch<React.SetStateAction<Record<number, number>>>;
  onClose: () => void;
  submit: () => void;
  busy: boolean;
  formError?: string | null;
};

export function ResourceApprovalDialog({
  approvalCandidates,
  siteCheckNoApproverKey,
  approverIds,
  setApproverIds,
  onClose,
  submit,
  busy,
  formError,
}: Props) {
  const { t } = useI18n();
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
          <DialogDescription>{t("procurement.request.selectApproversHint")}</DialogDescription>
        </DialogHeader>
        {approvalCandidates?.map((step, index) => (
          <div className="space-y-2" key={step.order}>
            <Label htmlFor={`material-approver-${step.order}`}>{step.name}</Label>
            {step.candidates.length ? (
              <Select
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
                {t((index === 0 && siteCheckNoApproverKey) || "procurement.request.noApprover")}
              </p>
            )}
          </div>
        ))}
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
