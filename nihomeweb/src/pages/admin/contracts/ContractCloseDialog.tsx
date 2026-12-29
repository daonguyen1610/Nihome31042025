import { AdminFormFooter } from "@/components/admin/AdminFormFooter";
import { useEffect, useState } from "react";
import { AlertTriangle, CheckCircle2, Loader2 } from "lucide-react";
import { Button } from "@/components/ui/button";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { MoneyInput } from "@/components/ui/money-input";
import { useUiError } from "@/hooks/useUiError";
import { isConcurrencyConflict } from "@/lib/apiError";
import { todayIsoDate } from "@/lib/displaySettings";
import { useI18n } from "@/lib/i18n";
import {
  adminApi,
  type ContractAttachmentResponse,
  type ContractResponse,
} from "@/services/adminApi";

/** Quyết toán (InProgress → Settled) or Thanh lý (Settled → Liquidated). */
export type ContractCloseMode = "Settled" | "Liquidated";

interface Props {
  contract: ContractResponse;
  mode: ContractCloseMode | null;
  attachments: ContractAttachmentResponse[];
  onClose: () => void;
  onDone: () => Promise<void>;
  /** Opens the tab where the missing prerequisite is fixed. */
  onOpenTab: (tab: "documents" | "schedule") => void;
}

/**
 * Records the approved final account (HD-04) or the liquidation minutes (HD-05) of a
 * contract. The prerequisites are listed first so the user sees what is missing before
 * saving; the server checks the same rules.
 */
export const ContractCloseDialog = ({
  contract,
  mode,
  attachments,
  onClose,
  onDone,
  onOpenTab,
}: Props) => {
  const { t } = useI18n();
  const uiError = useUiError();
  const [date, setDate] = useState("");
  const [value, setValue] = useState(0);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    if (!mode) return;
    setDate(todayIsoDate());
    setValue(contract.currentValue);
    setError(null);
  }, [mode, contract.currentValue]);

  if (!mode) return null;

  const settling = mode === "Settled";
  const minutesKind = settling ? "SettlementMinutes" : "LiquidationMinutes";
  const hasMinutes = attachments.some((item) => item.kind === minutesKind);
  const unpaid = settling
    ? 0
    : contract.paymentMilestones.filter((item) => item.status !== "Paid").length;
  const ready = hasMinutes && unpaid === 0 && date !== "" && (!settling || value > 0);

  const submit = async () => {
    if (busy || !ready) return;
    setBusy(true);
    setError(null);
    try {
      if (settling) {
        await adminApi.settleContract(contract.id, {
          settledDate: date,
          settlementValue: value,
          rowVersion: contract.rowVersion,
        });
      } else {
        await adminApi.liquidateContract(contract.id, {
          liquidatedDate: date,
          rowVersion: contract.rowVersion,
        });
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

  const prerequisite = (met: boolean, text: string, tab: "documents" | "schedule") => (
    <li className="flex items-start gap-2 text-sm">
      {met ? (
        <CheckCircle2 className="mt-0.5 h-4 w-4 shrink-0 text-success-strong" aria-hidden />
      ) : (
        <AlertTriangle className="mt-0.5 h-4 w-4 shrink-0 text-warning-strong" aria-hidden />
      )}
      <span className="flex-1">
        <span className="sr-only">
          {t(met ? "contracts.close.prerequisiteMet" : "contracts.close.prerequisiteMissing")}:{" "}
        </span>
        {text}
        {!met && (
          <Button
            type="button"
            variant="link"
            size="sm"
            className="ml-1 h-auto p-0 align-baseline"
            onClick={() => onOpenTab(tab)}
          >
            {t(
              tab === "documents"
                ? "contracts.close.openDocuments"
                : "contracts.close.openSchedule",
            )}
          </Button>
        )}
      </span>
    </li>
  );

  return (
    <Dialog open onOpenChange={(open) => (!open && !busy ? onClose() : null)}>
      <DialogContent
        className="flex max-w-md flex-col [overflow-wrap:anywhere]"
        data-testid="contract-close-dialog"
      >
        <DialogHeader>
          <DialogTitle>{t(`contracts.close.${mode}.title`)}</DialogTitle>
          <DialogDescription>{t(`contracts.close.${mode}.description`)}</DialogDescription>
        </DialogHeader>
        <div className="space-y-4 py-2">
          <ul className="space-y-2 rounded-lg border border-border bg-muted/30 p-3">
            {prerequisite(
              hasMinutes,
              t(`contracts.close.${mode}.${hasMinutes ? "minutes" : "minutesMissing"}`),
              "documents",
            )}
            {!settling &&
              prerequisite(
                unpaid === 0,
                unpaid === 0
                  ? t("contracts.close.allPaid")
                  : t("contracts.close.unpaid", { count: unpaid }),
                "schedule",
              )}
          </ul>
          {contract.hasOutstandingHseFines && (
            <p className="flex items-start gap-2 text-sm">
              <AlertTriangle className="mt-0.5 h-4 w-4 shrink-0 text-warning-strong" aria-hidden />
              {t("contracts.close.outstandingFines")}
            </p>
          )}
          <div className="space-y-1.5">
            <Label htmlFor="contract-close-date">{t(`contracts.close.${mode}.date`)} *</Label>
            <Input
              id="contract-close-date"
              type="date"
              value={date}
              max={todayIsoDate()}
              onChange={(event) => setDate(event.target.value)}
            />
          </div>
          {settling && (
            <div className="space-y-1.5">
              <Label htmlFor="contract-settlement-value">
                {t("contracts.close.Settled.value")} *
              </Label>
              <MoneyInput
                id="contract-settlement-value"
                value={value}
                onChange={setValue}
                aria-describedby="contract-settlement-value-hint"
              />
              <p id="contract-settlement-value-hint" className="text-xs text-muted-foreground">
                {t("contracts.close.Settled.valueHint")}
              </p>
            </div>
          )}
          {error && (
            <p role="alert" className="text-sm text-destructive">
              {error}
            </p>
          )}
        </div>
        <AdminFormFooter sticky>
          <Button type="button" variant="outline" onClick={onClose} disabled={busy}>
            {t("common.cancel")}
          </Button>
          <Button type="button" onClick={() => void submit()} disabled={!ready || busy}>
            {busy ? <Loader2 className="mr-1 h-4 w-4 animate-spin" /> : null}
            {t(`contracts.close.${mode}.submit`)}
          </Button>
        </AdminFormFooter>
      </DialogContent>
    </Dialog>
  );
};
