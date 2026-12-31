import { useState } from "react";
import { Button } from "@/components/ui/button";
import {
  Dialog,
  DialogContent,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { Textarea } from "@/components/ui/textarea";
import { useUiError } from "@/hooks/useUiError";
import { dateTimeLocalToIso, formatDateTime, toDateTimeLocalValue } from "@/lib/displaySettings";
import { groupNumber } from "@/lib/numberFormat";
import { useI18n } from "@/lib/i18n";
import { randomId } from "@/lib/randomId";
import { adminApi, type HseIncidentDuty, type HseViolationResponse } from "@/services/adminApi";
import { HseUpload } from "./HseEvidence";

interface Entry {
  duty: HseIncidentDuty;
  exempt: boolean;
  declaredBy: string;
  agency: string;
  declaredAt: string;
  reason: string;
}

/** What a serious incident still owes: the internal alert and the declarations the law asks for. */
export function HseIncidentPanel({
  projectId,
  record,
  canManage,
  isProjectManager,
  onChanged,
}: {
  projectId: number;
  record: HseViolationResponse;
  canManage: boolean;
  isProjectManager: boolean;
  onChanged: (next: HseViolationResponse) => void;
}) {
  const { t, lang } = useI18n();
  const uiError = useUiError();
  const [entry, setEntry] = useState<Entry | null>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const open = !record.archivedAt && record.status !== "Rejected" && record.status !== "Cancelled";
  const canAct = canManage && open;
  const alertFailed = !record.alertSentAt || record.alertFailedCount > 0;

  async function run(action: () => Promise<{ data: HseViolationResponse }>) {
    setBusy(true);
    setError(null);
    try {
      onChanged((await action()).data);
      setEntry(null);
    } catch (cause) {
      setError(uiError(cause));
    } finally {
      setBusy(false);
    }
  }

  const start = (duty: HseIncidentDuty, exempt: boolean) => {
    setError(null);
    setEntry({
      duty,
      exempt,
      declaredBy: exempt ? "" : t(`hse.duty.${duty}.party`),
      agency: exempt ? "" : t(`hse.duty.${duty}.agency`),
      declaredAt: toDateTimeLocalValue(new Date()),
      reason: "",
    });
  };

  const complete =
    entry &&
    (entry.exempt
      ? entry.reason.trim().length >= 3
      : entry.declaredBy.trim() && entry.agency.trim() && dateTimeLocalToIso(entry.declaredAt));

  const save = () =>
    entry &&
    run(() =>
      adminApi.recordHseDeclaration(
        projectId,
        record.id,
        entry.exempt
          ? { duty: entry.duty, exemptionReason: entry.reason.trim() }
          : {
              duty: entry.duty,
              declaredBy: entry.declaredBy.trim(),
              receivingAgency: entry.agency.trim(),
              declaredAt: dateTimeLocalToIso(entry.declaredAt),
            },
        randomId(),
      ),
    );

  return (
    <section className="min-w-0 space-y-3 border-t border-border py-4">
      <h3 className="font-semibold">{t("hse.incident.title")}</h3>
      <p className="text-sm">
        {record.incidentKinds.map((kind) => t(`hse.incidentKind.${kind}`)).join(", ")}
        {record.seriouslyInjuredCount != null &&
          ` · ${t("hse.field.seriouslyInjuredCount")}: ${groupNumber(record.seriouslyInjuredCount)}`}
      </p>
      {record.incidentCause && (
        <p className="text-sm">
          <span className="font-semibold">{t("hse.field.incidentCause")}: </span>
          {record.incidentCause}
        </p>
      )}
      <p className="text-sm text-muted-foreground">{t("hse.incident.legalNotice")}</p>

      <div className="space-y-2">
        <p
          role={alertFailed ? "alert" : undefined}
          className={alertFailed ? "text-sm text-destructive" : "text-sm text-muted-foreground"}
        >
          {!record.alertSentAt
            ? t("hse.incident.alertNotSent")
            : record.alertRecipientCount === 0
              ? t("hse.incident.alertNoRecipient")
              : `${formatDateTime(record.alertSentAt, lang)} · ${t("hse.incident.alertRecipients")}: ${groupNumber(record.alertRecipientCount)}${
                  record.alertFailedCount
                    ? ` · ${t("hse.incident.alertFailed")}: ${groupNumber(record.alertFailedCount)}`
                    : ""
                }`}
        </p>
        {canAct && (
          <Button
            type="button"
            variant="outline"
            className="min-h-11 sm:min-h-9"
            disabled={busy}
            onClick={() =>
              void run(() => adminApi.resendHseAlert(projectId, record.id, randomId()))
            }
          >
            {t("hse.incident.resend")}
          </Button>
        )}
      </div>

      <ul className="divide-y">
        {record.requiredDuties.map((duty) => {
          const row = record.declarations.find((item) => item.duty === duty);
          const pending = record.pendingDuties.includes(duty);
          const minutes = duty === "InvestigationMinutes";
          return (
            <li key={duty} className="space-y-2 py-3">
              <p className="text-sm font-semibold">{t(`hse.duty.${duty}`)}</p>
              <p className="text-xs text-muted-foreground">{t(`hse.duty.${duty}.basis`)}</p>
              <p className={pending ? "text-sm text-destructive" : "text-sm"}>
                {row?.exemptionReason
                  ? `${t("hse.duty.exempted")}: ${row.exemptionReason} (${row.createdByName})`
                  : row
                    ? `${row.declaredBy} → ${row.receivingAgency} · ${formatDateTime(row.declaredAt!, lang)} (${row.createdByName})`
                    : pending
                      ? t("hse.duty.pending")
                      : t("hse.duty.filed")}
                {row && !row.exemptionReason && pending && ` · ${t("hse.duty.beforeIncident")}`}
              </p>
              {open && (
                <div className="flex flex-wrap gap-2">
                  {canAct && !minutes && (
                    <Button
                      type="button"
                      variant="outline"
                      className="min-h-11 sm:min-h-9"
                      onClick={() => start(duty, false)}
                    >
                      {t("hse.duty.record")}
                    </Button>
                  )}
                  {canAct && (
                    <HseUpload
                      projectId={projectId}
                      record={record}
                      kind={duty}
                      label={t("hse.duty.addFile")}
                      onChanged={onChanged}
                    />
                  )}
                  {canAct && isProjectManager && pending && (
                    <Button
                      type="button"
                      variant="ghost"
                      className="h-auto min-h-11 whitespace-normal sm:min-h-9"
                      onClick={() => start(duty, true)}
                    >
                      {t("hse.duty.exempt")}
                    </Button>
                  )}
                </div>
              )}
            </li>
          );
        })}
      </ul>
      {error && !entry && (
        <p role="alert" className="text-sm text-destructive">
          {error}
        </p>
      )}

      <Dialog open={Boolean(entry)} onOpenChange={(next) => !next && setEntry(null)}>
        <DialogContent>
          {entry && (
            <>
              <DialogHeader>
                <DialogTitle>{t(`hse.duty.${entry.duty}`)}</DialogTitle>
              </DialogHeader>
              {entry.exempt ? (
                <div className="space-y-1.5">
                  <Label htmlFor="hse-duty-reason">{t("hse.duty.exemptionReason")} *</Label>
                  <Textarea
                    id="hse-duty-reason"
                    value={entry.reason}
                    maxLength={2000}
                    onChange={(event) => setEntry({ ...entry, reason: event.target.value })}
                  />
                </div>
              ) : (
                <div className="space-y-4">
                  <div className="space-y-1.5">
                    <Label htmlFor="hse-duty-party">{t("hse.duty.declaredBy")} *</Label>
                    <Input
                      id="hse-duty-party"
                      value={entry.declaredBy}
                      maxLength={200}
                      onChange={(event) => setEntry({ ...entry, declaredBy: event.target.value })}
                    />
                  </div>
                  <div className="space-y-1.5">
                    <Label htmlFor="hse-duty-agency">{t("hse.duty.agency")} *</Label>
                    <Input
                      id="hse-duty-agency"
                      value={entry.agency}
                      maxLength={300}
                      onChange={(event) => setEntry({ ...entry, agency: event.target.value })}
                    />
                  </div>
                  <div className="space-y-1.5">
                    <Label htmlFor="hse-duty-at">{t("hse.duty.declaredAt")} *</Label>
                    <Input
                      type="datetime-local"
                      id="hse-duty-at"
                      value={entry.declaredAt}
                      onChange={(event) => setEntry({ ...entry, declaredAt: event.target.value })}
                    />
                  </div>
                </div>
              )}
              {error && (
                <p role="alert" className="text-sm text-destructive">
                  {error}
                </p>
              )}
              <DialogFooter>
                <Button variant="outline" onClick={() => setEntry(null)}>
                  {t("hse.cancel")}
                </Button>
                <Button disabled={busy || !complete} onClick={() => void save()}>
                  {t("hse.save")}
                </Button>
              </DialogFooter>
            </>
          )}
        </DialogContent>
      </Dialog>
    </section>
  );
}
