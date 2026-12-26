import { useCallback, useEffect, useState } from "react";
import { FieldScope } from "@/components/ui/field-scope";
import { StatusPill, type StatusTone } from "@/components/admin/StatusPill";
import {
  Accordion,
  AccordionContent,
  AccordionItem,
  AccordionTrigger,
} from "@/components/ui/accordion";
import { Button } from "@/components/ui/button";
import { Label } from "@/components/ui/label";
import { Textarea } from "@/components/ui/textarea";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import { useToast } from "@/hooks/use-toast";
import { useUiError } from "@/hooks/useUiError";
import { useI18n } from "@/lib/i18n";
import { formatDate, formatDateTime } from "@/lib/displaySettings";
import {
  adminApi,
  type KpiAppealStatus,
  type KpiDashboardResponse,
  type KpiExclusionDecisionResponse,
  type KpiExclusionResponse,
} from "@/services/adminApi";
import { InfoTip } from "@/components/ui/info-tip";

const appealTone: Record<KpiAppealStatus, StatusTone> = {
  Open: "warning",
  Approved: "success",
  Resolved: "success",
  Rejected: "danger",
};

const cardClass = "rounded-xl border border-border/80 bg-card p-4 erp-surface";

interface EvidenceRecord {
  Type: string;
  Id: number;
  Code: string;
  Name: string;
}

const recordsOf = (json: string): EvidenceRecord[] => {
  try {
    return (JSON.parse(json) as { Records?: EvidenceRecord[] })?.Records ?? [];
  } catch {
    return [];
  }
};

interface Props {
  dashboard: KpiDashboardResponse;
  busy: boolean;
  run: (action: () => Promise<{ data: KpiDashboardResponse }>, done: string) => Promise<boolean>;
}

/** What was asked, why, and who asked or decided. */
const ExclusionDetails = ({ item }: { item: KpiExclusionResponse }) => {
  const { t, lang } = useI18n();
  return (
    <>
      <div className="flex flex-wrap items-center gap-2">
        <StatusPill tone={appealTone[item.status]}>
          {t(`kpi.appealStatus.${item.status}`)}
        </StatusPill>
        <span className="min-w-0 break-words font-medium">
          {[item.recordCode, item.recordName].filter(Boolean).join(" · ")}
        </span>
        <span className="text-muted-foreground">· {t(item.indicatorNameKey)}</span>
      </div>
      <p className="break-words text-muted-foreground">
        {t(`masterData.kpi_exclusion_reason.${item.reasonCode}.label`)} · {item.note}
      </p>
      <p className="text-xs text-muted-foreground">
        {t("kpi.exclusion.requestedBy", {
          name: item.requestedByName,
          at: formatDateTime(item.requestedAt, lang),
        })}
        {item.decidedByName &&
          ` · ${t("kpi.exclusion.decidedBy", {
            name: item.decidedByName,
            at: formatDateTime(item.decidedAt ?? "", lang),
          })}: ${item.decisionNote ?? ""}`}
      </p>
    </>
  );
};

/** Note, approve and reject for someone allowed to decide the request. */
const DecisionControls = ({
  note,
  busy,
  onNote,
  onDecide,
}: {
  note: string;
  busy: boolean;
  onNote: (value: string) => void;
  onDecide: (approve: boolean) => void;
}) => {
  const { t } = useI18n();
  const short = note.trim().length < 3;
  return (
    <div className="flex flex-col gap-2 sm:flex-row sm:items-end xl:flex-col xl:items-stretch">
      <FieldScope className="min-w-0 flex-1">
        <Label>{t("kpi.exclusion.decisionNote")} *</Label>
        <Textarea
          required
          minLength={3}
          rows={1}
          maxLength={1000}
          value={note}
          onChange={(event) => onNote(event.target.value)}
        />
      </FieldScope>
      <Button variant="outline" disabled={busy || short} onClick={() => onDecide(true)}>
        {t("kpi.exclusion.approve")}
      </Button>
      <Button variant="destructiveOutline" disabled={busy || short} onClick={() => onDecide(false)}>
        {t("kpi.exclusion.reject")}
      </Button>
    </div>
  );
};

/**
 * One exclusion request opened from its notification. A project manager may decide it without
 * the right to see the person's whole KPI, so this shows only the request.
 */
export const KpiExclusionDecision = ({ id, onDecided }: { id: number; onDecided: () => void }) => {
  const { t } = useI18n();
  const { toast } = useToast();
  const uiError = useUiError();
  const [request, setRequest] = useState<KpiExclusionDecisionResponse | null>(null);
  const [note, setNote] = useState("");
  const [busy, setBusy] = useState(false);

  const fetchRequest = useCallback(
    () =>
      adminApi
        .getKpiExclusion(id)
        .then((response) => setRequest(response.data))
        .catch(() => setRequest(null)),
    [id],
  );

  useEffect(() => {
    void fetchRequest();
  }, [fetchRequest]);

  if (!request) return null;

  const decide = async (approve: boolean) => {
    setBusy(true);
    try {
      await adminApi.decideKpiExclusion(id, { approve, note: note.trim() });
      toast({ title: t(approve ? "kpi.exclusion.approved" : "kpi.exclusion.rejected") });
      await fetchRequest();
      onDecided();
    } catch (reason) {
      toast({ title: t("common.error"), description: uiError(reason), variant: "destructive" });
    } finally {
      setBusy(false);
    }
  };

  return (
    <section className={`space-y-2 text-sm ${cardClass}`}>
      <h2 className="text-base font-semibold">
        {t("kpi.exclusion.requestTitle", {
          name: request.userName,
          period: `${request.month}/${request.year}`,
        })}
      </h2>
      <ExclusionDetails item={request.exclusion} />
      {request.exclusion.canDecide && (
        <DecisionControls
          note={note}
          busy={busy}
          onNote={setNote}
          onDecide={(a) => void decide(a)}
        />
      )}
    </section>
  );
};

/** Department work the person had due in the month, shown to whoever scores them. */
export const KpiWorkTasks = ({ dashboard }: { dashboard: KpiDashboardResponse }) => {
  const { t } = useI18n();
  const { onTime, overdue, open } = dashboard.workTasks;
  return (
    <p className="text-sm text-muted-foreground">{t("kpi.workTasks", { onTime, overdue, open })}</p>
  );
};

/** Records left out of a score with approval, and the employee's complaints (QT-11). */
export const KpiAppeals = ({ dashboard, busy, run }: Props) => {
  const { t, lang } = useI18n();
  const [indicator, setIndicator] = useState("");
  const [record, setRecord] = useState("");
  const [reason, setReason] = useState("");
  const [note, setNote] = useState("");
  const [decisionNotes, setDecisionNotes] = useState<Record<number, string>>({});
  const [complaint, setComplaint] = useState("");
  const [resolutions, setResolutions] = useState<Record<number, string>>({});

  const indicators = dashboard.scores.filter((item) => recordsOf(item.evidenceJson).length > 0);
  const records = recordsOf(indicators.find((item) => item.code === indicator)?.evidenceJson ?? "");
  const chosen = records.find((item) => `${item.Type}-${item.Id}` === record);
  const canRequest = dashboard.canRequestExclusion && indicators.length > 0;
  const exclusionCount = dashboard.exclusions.length;
  const hasOpenExclusion = dashboard.exclusions.some((item) => item.status === "Open");

  const request = async () => {
    if (!chosen) return;
    const saved = await run(
      () =>
        adminApi.requestKpiExclusion(dashboard.year, dashboard.month, {
          userId: dashboard.userId,
          indicatorCode: indicator,
          recordType: chosen.Type,
          recordId: chosen.Id,
          reasonCode: reason,
          note: note.trim(),
        }),
      t("kpi.exclusion.requested"),
    );
    if (saved) {
      setRecord("");
      setNote("");
    }
  };

  const decide = (id: number, approve: boolean) =>
    run(
      () => adminApi.decideKpiExclusion(id, { approve, note: decisionNotes[id]?.trim() ?? "" }),
      t(approve ? "kpi.exclusion.approved" : "kpi.exclusion.rejected"),
    );

  const file = async () => {
    const saved = await run(
      () =>
        adminApi.fileKpiComplaint(dashboard.year, dashboard.month, { content: complaint.trim() }),
      t("kpi.complaint.filed"),
    );
    if (saved) setComplaint("");
  };

  const resolve = (id: number) =>
    run(
      () => adminApi.resolveKpiComplaint(id, { resolution: resolutions[id]?.trim() ?? "" }),
      t("kpi.complaint.resolved"),
    );

  return (
    <>
      {(exclusionCount > 0 || canRequest) && (
        <section className={cardClass}>
          {/* Keyed so the default open state is re-read for another person or month. */}
          <Accordion
            key={`${dashboard.userId}-${dashboard.year}-${dashboard.month}`}
            type="single"
            collapsible
            defaultValue={hasOpenExclusion ? "exclusions" : undefined}
          >
            {/* -mx-1 with px-1 leaves room for focus rings inside the clipped content. */}
            <AccordionItem value="exclusions" className="-mx-1 border-b-0">
              <AccordionTrigger className="gap-2 px-1 py-0 text-left text-base font-semibold">
                <span>
                  {t("kpi.exclusion.title")}
                  {exclusionCount > 0 && ` (${exclusionCount})`}
                </span>
              </AccordionTrigger>
              <AccordionContent className="space-y-3 px-1 pb-1 pt-3">
                <div>
                  <InfoTip>{t("kpi.exclusion.help")}</InfoTip>
                </div>
                {exclusionCount > 0 && (
                  <ul className="space-y-3 text-sm">
                    {dashboard.exclusions.map((item) => (
                      <li key={item.id} className="space-y-1 border-b pb-3 last:border-b-0">
                        <ExclusionDetails item={item} />
                        {item.canDecide && (
                          <DecisionControls
                            note={decisionNotes[item.id] ?? ""}
                            busy={busy}
                            onNote={(value) =>
                              setDecisionNotes((current) => ({ ...current, [item.id]: value }))
                            }
                            onDecide={(approve) => void decide(item.id, approve)}
                          />
                        )}
                      </li>
                    ))}
                  </ul>
                )}
                {canRequest && (
                  <div className="grid grid-cols-1 gap-3 sm:grid-cols-2 xl:grid-cols-1">
                    <FieldScope>
                      <Label>{t("kpi.metric")} *</Label>
                      <Select
                        value={indicator}
                        onValueChange={(value) => {
                          setIndicator(value);
                          setRecord("");
                        }}
                      >
                        <SelectTrigger aria-required="true">
                          <SelectValue placeholder={t("kpi.exclusion.pickIndicator")} />
                        </SelectTrigger>
                        <SelectContent>
                          {indicators.map((item) => (
                            <SelectItem key={item.code} value={item.code}>
                              {t(item.nameKey)}
                            </SelectItem>
                          ))}
                        </SelectContent>
                      </Select>
                    </FieldScope>
                    <FieldScope>
                      <Label>{t("kpi.exclusion.record")} *</Label>
                      <Select value={record} onValueChange={setRecord} disabled={!indicator}>
                        <SelectTrigger aria-required="true">
                          <SelectValue placeholder={t("kpi.exclusion.pickRecord")} />
                        </SelectTrigger>
                        <SelectContent>
                          {records.map((item) => (
                            <SelectItem
                              key={`${item.Type}-${item.Id}`}
                              value={`${item.Type}-${item.Id}`}
                            >
                              {[item.Code, item.Name].filter(Boolean).join(" · ")}
                            </SelectItem>
                          ))}
                        </SelectContent>
                      </Select>
                    </FieldScope>
                    <FieldScope>
                      <Label>{t("kpi.exclusion.reason")} *</Label>
                      <Select value={reason} onValueChange={setReason}>
                        <SelectTrigger aria-required="true">
                          <SelectValue placeholder={t("kpi.exclusion.pickReason")} />
                        </SelectTrigger>
                        <SelectContent>
                          {dashboard.exclusionReasons.map((item) => (
                            <SelectItem key={item.code} value={item.code}>
                              {item.labelKey ? t(item.labelKey) : item.name}
                            </SelectItem>
                          ))}
                        </SelectContent>
                      </Select>
                    </FieldScope>
                    <FieldScope>
                      <Label>{t("kpi.exclusion.note")} *</Label>
                      <Textarea
                        required
                        minLength={3}
                        rows={1}
                        maxLength={1000}
                        placeholder={t("kpi.exclusion.notePlaceholder")}
                        value={note}
                        onChange={(event) => setNote(event.target.value)}
                      />
                    </FieldScope>
                    <div className="sm:col-span-2 xl:col-span-1">
                      <Button
                        variant="outline"
                        disabled={busy || !chosen || !reason || note.trim().length < 3}
                        onClick={() => void request()}
                      >
                        {t("kpi.exclusion.request")}
                      </Button>
                    </div>
                  </div>
                )}
              </AccordionContent>
            </AccordionItem>
          </Accordion>
        </section>
      )}

      <section className={`space-y-3 ${cardClass}`}>
        <div>
          <h2 className="text-base font-semibold">{t("kpi.complaint.title")}</h2>
          <p className="text-sm text-muted-foreground">
            {t("kpi.complaint.help", { date: formatDate(dashboard.complaintDeadline, lang) })}
          </p>
        </div>
        {dashboard.complaints.length > 0 && (
          <ul className="space-y-3 text-sm">
            {dashboard.complaints.map((item) => (
              <li key={item.id} className="space-y-1 border-b pb-3 last:border-b-0">
                <div className="flex flex-wrap items-center gap-2">
                  <StatusPill tone={appealTone[item.status]}>
                    {t(`kpi.appealStatus.${item.status}`)}
                  </StatusPill>
                  <span className="text-xs text-muted-foreground">
                    {formatDateTime(item.createdAt, lang)}
                  </span>
                </div>
                <p className="whitespace-pre-wrap break-words">{item.content}</p>
                {item.resolution && (
                  <p className="text-muted-foreground">
                    {t("kpi.complaint.resolvedBy", {
                      name: item.resolvedByName ?? "—",
                      at: formatDateTime(item.resolvedAt ?? "", lang),
                    })}
                    : {item.resolution}
                  </p>
                )}
                {dashboard.canResolveComplaints && item.status === "Open" && (
                  <div className="flex flex-col gap-2 sm:flex-row sm:items-end xl:flex-col xl:items-stretch">
                    <FieldScope className="min-w-0 flex-1">
                      <Label>{t("kpi.complaint.resolution")} *</Label>
                      <Textarea
                        required
                        minLength={3}
                        rows={1}
                        maxLength={2000}
                        value={resolutions[item.id] ?? ""}
                        onChange={(event) =>
                          setResolutions((current) => ({
                            ...current,
                            [item.id]: event.target.value,
                          }))
                        }
                      />
                    </FieldScope>
                    <Button
                      variant="outline"
                      disabled={busy || (resolutions[item.id]?.trim().length ?? 0) < 3}
                      onClick={() => void resolve(item.id)}
                    >
                      {t("kpi.complaint.resolve")}
                    </Button>
                  </div>
                )}
              </li>
            ))}
          </ul>
        )}
        {dashboard.canComplain && (
          <div className="flex flex-col gap-2 sm:flex-row sm:items-end xl:flex-col xl:items-stretch">
            <FieldScope className="min-w-0 flex-1">
              <Label>{t("kpi.complaint.content")} *</Label>
              <Textarea
                required
                minLength={3}
                maxLength={2000}
                placeholder={t("kpi.complaint.placeholder")}
                value={complaint}
                onChange={(event) => setComplaint(event.target.value)}
              />
            </FieldScope>
            <Button
              variant="outline"
              disabled={busy || complaint.trim().length < 3}
              onClick={() => void file()}
            >
              {t("kpi.complaint.file")}
            </Button>
          </div>
        )}
      </section>
    </>
  );
};
