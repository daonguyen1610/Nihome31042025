import { ResourceApprovalDialog } from "@/components/admin/ResourceApprovalDialog";
import { Button } from "@/components/ui/button";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import type { useResourceSubmission } from "@/hooks/useResourceSubmission";
import { numberFormatter } from "@/lib/displaySettings";
import { useI18n } from "@/lib/i18n";

export function ResourceSubmissionDialogs({
  confirmation,
  ...approval
}: ReturnType<typeof useResourceSubmission>["dialog"]) {
  const { t } = useI18n();
  const rows = confirmation?.rows ?? [];
  const number = numberFormatter({ maximumFractionDigits: 20 });

  return (
    <>
      <Dialog
        open={confirmation !== null}
        onOpenChange={(open) => {
          if (!open && !approval.busy) approval.onClose();
        }}
      >
        <DialogContent className="max-h-[90vh] overflow-y-auto">
          <DialogHeader>
            <DialogTitle>{t("procurement.boqExcess.title")}</DialogTitle>
            <DialogDescription aria-live="polite">
              {t(
                rows.length === 0
                  ? "procurement.boqExcess.noneNow"
                  : confirmation?.changed
                    ? "procurement.boqExcess.changed"
                    : "procurement.boqExcess.hint",
              )}
            </DialogDescription>
          </DialogHeader>
          {rows.length > 0 && (
            <ul className="divide-y rounded-md border">
              {rows.map((row) => (
                <li key={row.boqLineId} className="space-y-2 p-3">
                  <p className="break-words font-mono text-sm font-medium">{row.itemCode}</p>
                  <dl className="grid grid-cols-2 gap-3 text-sm">
                    <div>
                      <dt className="text-muted-foreground">
                        {t("procurement.boqExcess.sendNow")}
                      </dt>
                      <dd className="break-words font-medium">
                        {number.format(row.sent)} {row.unit}
                      </dd>
                    </div>
                    <div>
                      <dt className="text-warning-strong">
                        {t("procurement.boqExcess.waitsForVo")}
                      </dt>
                      <dd className="break-words font-medium">
                        {number.format(row.waiting)} {row.unit}
                      </dd>
                    </div>
                  </dl>
                </li>
              ))}
            </ul>
          )}
          {approval.formError && (
            <p className="text-sm text-destructive" role="alert">
              {approval.formError}
            </p>
          )}
          <DialogFooter>
            <Button variant="outline" onClick={approval.onClose} disabled={approval.busy}>
              {t("common.cancel")}
            </Button>
            <Button onClick={approval.submit} disabled={approval.busy}>
              {t("common.confirm")}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>
      <ResourceApprovalDialog {...approval} />
    </>
  );
}
