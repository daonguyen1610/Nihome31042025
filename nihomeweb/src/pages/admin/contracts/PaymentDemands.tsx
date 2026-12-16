import { useState } from "react";
import { Download, Send } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { useI18n } from "@/lib/i18n";
import { useToast } from "@/hooks/use-toast";
import { useUiError } from "@/hooks/useUiError";
import { usePermissions } from "@/hooks/usePermissions";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { saveBlob } from "@/lib/boqWorkbook";
import { paymentDemandApi, type PaymentDemand } from "@/services/admin/paymentDemandApi";
import { formatDate } from "./contractDetailShared";

/** Today as yyyy-mm-dd in the browser's calendar; the server checks the allowed range. */
const todayInput = () => new Date().toLocaleDateString("en-CA");

/** The notice and letter of one milestone: the accountant downloads, sends, then records the date. */
export default function MilestonePaymentDemands({
  contractId,
  demands,
  onChanged,
}: {
  contractId: number;
  demands: PaymentDemand[];
  onChanged: () => Promise<void>;
}) {
  const { t } = useI18n();
  const { toast } = useToast();
  const uiError = useUiError();
  const { has } = usePermissions();
  const canRecord = has(ADMIN_PERMS.financePaymentsManage);
  const [editing, setEditing] = useState<number | null>(null);
  const [sentDate, setSentDate] = useState(todayInput);
  const [busy, setBusy] = useState(false);
  if (demands.length === 0) return null;

  async function run(action: () => Promise<void>) {
    setBusy(true);
    try {
      await action();
    } catch (cause) {
      toast({ variant: "destructive", title: uiError(cause) });
    } finally {
      setBusy(false);
    }
  }
  const download = (demand: PaymentDemand) =>
    run(async () =>
      saveBlob((await paymentDemandApi.file(contractId, demand.id)).data, demand.fileName),
    );
  const record = (demand: PaymentDemand) =>
    run(async () => {
      await paymentDemandApi.markSent(contractId, demand.id, sentDate);
      setEditing(null);
      toast({ title: t("contracts.demand.saved") });
      await onChanged();
    });

  return (
    <ul className="mt-3 space-y-1.5 border-t border-border/70 pt-3 text-sm">
      {demands.map((demand) => {
        const name = t(`contracts.demand.${demand.kind.toLowerCase()}`);
        return (
          <li
            key={demand.id}
            className="flex flex-wrap items-center justify-between gap-2 rounded-lg border border-border/60 bg-workspace/40 px-3 py-2"
          >
            <div className="min-w-0">
              <span className="font-semibold text-foreground">{name}</span>
              <span className="ml-2 font-mono text-xs tabular-nums text-muted-foreground">
                {formatDate(demand.createdAt)} •{" "}
                {demand.sentDate
                  ? t("contracts.demand.sentOn").replace("{date}", formatDate(demand.sentDate))
                  : t("contracts.demand.notSent")}
              </span>
            </div>
            {editing === demand.id ? (
              <div className="flex flex-wrap items-end gap-2">
                <div className="space-y-1">
                  <Label htmlFor={`demand-sent-${demand.id}`}>
                    {t("contracts.demand.sentDate")}
                  </Label>
                  <Input
                    id={`demand-sent-${demand.id}`}
                    type="date"
                    value={sentDate}
                    // UTC day is never later than the server's Vietnam day, so nothing valid is cut.
                    min={demand.createdAt.slice(0, 10)}
                    max={todayInput()}
                    onChange={(event) => setSentDate(event.target.value)}
                  />
                </div>
                <Button size="sm" disabled={busy || !sentDate} onClick={() => void record(demand)}>
                  {t("common.save")}
                </Button>
                <Button size="sm" variant="ghost" onClick={() => setEditing(null)}>
                  {t("common.cancel")}
                </Button>
              </div>
            ) : (
              <div className="flex flex-wrap gap-2">
                <Button
                  size="sm"
                  variant="outline"
                  disabled={busy}
                  aria-label={`${t("contracts.demand.download")}: ${name}`}
                  onClick={() => void download(demand)}
                >
                  <Download className="mr-1 h-3 w-3" />
                  {t("contracts.demand.download")}
                </Button>
                {canRecord ? (
                  <Button
                    size="sm"
                    variant="ghost"
                    onClick={() => {
                      setSentDate(demand.sentDate?.slice(0, 10) ?? todayInput());
                      setEditing(demand.id);
                    }}
                  >
                    <Send className="mr-1 h-3 w-3" />
                    {t(demand.sentDate ? "contracts.demand.editSent" : "contracts.demand.markSent")}
                  </Button>
                ) : null}
              </div>
            )}
          </li>
        );
      })}
    </ul>
  );
}
