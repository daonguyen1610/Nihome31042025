import { useUiError } from "@/hooks/useUiError";
import { FieldScope } from "@/components/ui/field-scope";
import { personOption } from "@/lib/people";
import { SearchableSelect } from "@/components/ui/searchable-select";
import { useCallback, useEffect, useMemo, useState } from "react";
import {
  AlertTriangle,
  BookOpen,
  Calculator,
  CheckCircle2,
  Download,
  LockKeyhole,
  ShieldAlert,
  UserRoundCheck,
  UserRoundSearch,
} from "lucide-react";
import { useSearchParams } from "react-router-dom";
import AdminLayout from "@/components/layout/AdminLayout";
import { PageError, PageLoading } from "@/components/PageState";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { Textarea } from "@/components/ui/textarea";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import {
  Accordion,
  AccordionContent,
  AccordionItem,
  AccordionTrigger,
} from "@/components/ui/accordion";
import { usePermissions } from "@/hooks/usePermissions";
import { useToast } from "@/hooks/use-toast";
import { newIdempotencyKey } from "@/lib/api";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { useI18n } from "@/lib/i18n";
import { useAppSelector } from "@/store";
import {
  adminApi,
  type KpiDashboardResponse,
  type KpiLockReadinessResponse,
  type KpiScoreResponse,
  type KpiScoreStatus,
  type KpiUserOptionResponse,
} from "@/services/adminApi";
import { todayIsoDate } from "@/lib/displaySettings";
import { kpiCodeKey } from "@/lib/apiError";
import { useKpiValueFormat } from "@/lib/kpi";
import { KpiAppeals, KpiExclusionDecision, KpiWorkTasks } from "./KpiAppeals";

const statusStyle: Record<KpiScoreStatus, string> = {
  Available: "border-success/30 bg-success-soft text-success-strong",
  MissingData: "border-warning/40 bg-warning-soft text-warning-strong",
  MissingConfiguration: "border-warning/40 bg-warning-soft text-warning-strong",
  DataError: "border-warning/40 bg-warning-soft text-warning-strong",
  SourceUnavailable: "border-input bg-muted text-muted-foreground",
};

const SCORE_STATUSES: KpiScoreStatus[] = [
  "Available",
  "MissingData",
  "MissingConfiguration",
  "DataError",
  "SourceUnavailable",
];

interface KpiEvidenceRecord {
  Type: string;
  Id: number;
  Code: string;
  Name: string;
  Value: number;
  Basis: number;
}

/** The records behind a value, by code and name, with what each one contributed. */
const KpiEvidence = ({ item }: { item: KpiScoreResponse }) => {
  const { t } = useI18n();
  const formatValue = useKpiValueFormat();
  let evidence: { Records?: KpiEvidenceRecord[]; RecordIds?: unknown[] } = {};
  try {
    evidence = JSON.parse(item.evidenceJson) ?? {};
  } catch {
    return <p className="mt-1">—</p>;
  }
  const records = evidence.Records ?? [];
  return (
    <>
      <p className="mt-1">
        {t("kpi.evidenceRecords", { count: evidence.RecordIds?.length ?? records.length })}
      </p>
      <ul className="mt-1 max-h-48 max-w-md space-y-1 overflow-y-auto">
        {records.map((record) => (
          <li key={`${record.Type}-${record.Id}`} className="flex justify-between gap-3">
            <span className="min-w-0 break-words">
              {[record.Code, record.Name].filter(Boolean).join(" · ")}
            </span>
            <span className="shrink-0">
              {item.aggregation === "Rate"
                ? formatValue((record.Value / record.Basis) * 100, item.unit)
                : formatValue(record.Value, item.unit)}
            </span>
          </li>
        ))}
      </ul>
    </>
  );
};

const reasonOf = (json: string) => {
  try {
    return (JSON.parse(json) as { ReasonCode?: string | null })?.ReasonCode ?? null;
  } catch {
    return null;
  }
};

const KpiDashboard = () => {
  const uiError = useUiError();
  const { t, lang } = useI18n();
  const { has } = usePermissions();
  const { toast } = useToast();
  const formatValue = useKpiValueFormat();
  const currentUser = useAppSelector((state) => state.auth.user);
  const [searchParams] = useSearchParams();
  const canLock = has(ADMIN_PERMS.kpiLock);
  const canExport = has(ADMIN_PERMS.kpiExport);
  const [todayYear, todayMonth] = todayIsoDate().split("-").map(Number);
  // Whoever closes the month works on the one that has just ended.
  const firstMonth = canLock ? (todayMonth === 1 ? 12 : todayMonth - 1) : todayMonth;
  const firstYear = canLock && todayMonth === 1 ? todayYear - 1 : todayYear;
  const queryYear = Number(searchParams.get("year"));
  const queryMonth = Number(searchParams.get("month"));
  const [year, setYear] = useState(
    Number.isInteger(queryYear) && queryYear >= 2020 && queryYear <= 2100 ? queryYear : firstYear,
  );
  const [month, setMonth] = useState(
    Number.isInteger(queryMonth) && queryMonth >= 1 && queryMonth <= 12 ? queryMonth : firstMonth,
  );
  // A notification link opens the person it is about; the server still checks the right to see them.
  const queryUserId = Number(searchParams.get("userId"));
  const [userId, setUserId] = useState(
    Number.isInteger(queryUserId) && queryUserId > 0 ? queryUserId : (currentUser?.userId ?? 0),
  );
  const ownUserId = currentUser?.userId ?? 0;
  // Set when a link named someone the reader may not see; their own KPI opens instead.
  const [forbidden, setForbidden] = useState(false);
  const exclusionId = Number(searchParams.get("exclusionId")) || 0;
  const [users, setUsers] = useState<KpiUserOptionResponse[]>([]);
  const [dashboard, setDashboard] = useState<KpiDashboardResponse | null>(null);
  const [loading, setLoading] = useState(true);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [lockNote, setLockNote] = useState("");
  const [reviewScores, setReviewScores] = useState<Record<string, string>>({});
  const [reviewComment, setReviewComment] = useState("");

  const number = useMemo(() => new Intl.NumberFormat(lang, { maximumFractionDigits: 2 }), [lang]);

  const showDashboard = useCallback((next: KpiDashboardResponse | null) => {
    setDashboard(next);
    const previous = new Map(next?.managerReview?.criteria.map((item) => [item.code, item.score]));
    setReviewScores(
      Object.fromEntries(
        (next?.criteria ?? []).map((item) => [item.code, String(previous.get(item.code) ?? "")]),
      ),
    );
    setReviewComment(next?.managerReview?.comment ?? "");
  }, []);

  const load = useCallback(async () => {
    if (!userId) return;
    setLoading(true);
    setError(null);
    try {
      const refusal = { hit: false };
      const [dashboardResponse, usersResponse] = await Promise.all([
        // 404 means no result for this period yet; anything else is a real failure.
        adminApi.getKpiDashboard({ year, month, userId }).catch((reason) => {
          if (reason?.response?.status === 404) return { data: null };
          if (reason?.response?.status === 403 && userId !== ownUserId && ownUserId) {
            refusal.hit = true;
            return { data: null };
          }
          throw reason;
        }),
        adminApi.listKpiEligibleUsers({ year, month }),
      ]);
      if (refusal.hit) {
        setForbidden(true);
        setUserId(ownUserId);
        return;
      }
      showDashboard(dashboardResponse.data);
      setUsers(usersResponse.data ?? []);
      if (!usersResponse.data.some((user) => user.userId === userId) && usersResponse.data[0]) {
        setUserId(usersResponse.data[0].userId);
      }
    } catch (reason) {
      setError(uiError(reason));
    } finally {
      setLoading(false);
    }
  }, [month, ownUserId, showDashboard, uiError, userId, year]);

  useEffect(() => {
    void load();
  }, [load]);

  const fail = (reason: unknown) =>
    toast({ title: t("common.error"), description: uiError(reason), variant: "destructive" });

  const calculate = async () => {
    setBusy(true);
    try {
      const response = await adminApi.calculateKpi({ year, month, userId }, newIdempotencyKey());
      showDashboard(response.data);
      toast({ title: t("kpi.calculate.success") });
    } catch (reason) {
      fail(reason);
    } finally {
      setBusy(false);
    }
  };

  const saveReview = async () => {
    if (!dashboard) return;
    const scores = dashboard.criteria.map((item) => ({
      code: item.code,
      score: Number(reviewScores[item.code]),
    }));
    if (
      scores.some(
        (item, index) =>
          reviewScores[dashboard.criteria[index].code] === "" ||
          !Number.isFinite(item.score) ||
          item.score < 0 ||
          item.score > 100,
      )
    ) {
      toast({ title: t("kpi.error.reviewScoreInvalid"), variant: "destructive" });
      return;
    }
    setBusy(true);
    try {
      const response = await adminApi.saveKpiReview(year, month, {
        userId,
        scores,
        comment: reviewComment.trim() || null,
        rowVersion: dashboard.managerReview?.rowVersion ?? null,
      });
      showDashboard(response.data);
      toast({ title: t("kpi.review.saved") });
    } catch (reason) {
      fail(reason);
    } finally {
      setBusy(false);
    }
  };

  const lock = async () => {
    if (!dashboard || lockNote.trim().length < 3) {
      toast({ title: t("kpi.error.lockNoteRequired"), variant: "destructive" });
      return;
    }
    setBusy(true);
    try {
      const response = await adminApi.lockKpiPeriod(year, month, {
        userId,
        note: lockNote.trim(),
        rowVersion: dashboard.periodRowVersion,
      });
      showDashboard(response.data);
      setLockNote("");
      toast({ title: t("kpi.lock.success") });
    } catch (reason) {
      fail(reason);
    } finally {
      setBusy(false);
    }
  };

  /** Runs an action that answers with the refreshed dashboard. */
  const run = async (action: () => Promise<{ data: KpiDashboardResponse }>, done: string) => {
    setBusy(true);
    try {
      showDashboard((await action()).data);
      toast({ title: done });
    } catch (reason) {
      fail(reason);
    } finally {
      setBusy(false);
    }
  };

  const exportCsv = async () => {
    const response = await adminApi.exportKpi({ year, month, userId });
    const url = URL.createObjectURL(response.data);
    const link = document.createElement("a");
    link.href = url;
    link.download = `kpi-${year}-${String(month).padStart(2, "0")}.csv`;
    link.click();
    URL.revokeObjectURL(url);
  };

  if (loading)
    return (
      <AdminLayout>
        <PageLoading />
      </AdminLayout>
    );
  if (error)
    return (
      <AdminLayout>
        <PageError message={error} onRetry={() => void load()} />
      </AdminLayout>
    );

  const isOpen = dashboard?.periodStatus === "Open";
  const blockers = dashboard?.lockBlockers ?? [];
  const score = (value: number | null | undefined) =>
    value == null ? t("kpi.incomplete") : number.format(value);

  return (
    <AdminLayout>
      <div className="space-y-5">
        <header className="flex flex-wrap items-start justify-between gap-3">
          <div>
            <h1 className="text-2xl font-semibold">{t("kpi.title")}</h1>
            <p className="mt-1 text-sm text-muted-foreground">{t("kpi.subtitle")}</p>
          </div>
          <div className="flex flex-wrap gap-2">
            {canExport && dashboard && (
              <Button variant="outline" onClick={() => void exportCsv()}>
                <Download className="mr-2 h-4 w-4" />
                {t("kpi.export")}
              </Button>
            )}
            {dashboard?.periodStatus !== "Locked" && (
              <Button onClick={() => void calculate()} disabled={busy}>
                <Calculator className="mr-2 h-4 w-4" />
                {t("kpi.calculate.action")}
              </Button>
            )}
          </div>
        </header>

        <KpiUsageGuide />

        <section className="grid gap-3 border-y py-4 sm:grid-cols-2 lg:grid-cols-4">
          <FieldScope>
            <Label>{t("kpi.period.year")}</Label>
            <Input
              type="number"
              min={2020}
              max={2100}
              value={year}
              onChange={(event) => setYear(Number(event.target.value))}
            />
          </FieldScope>
          <FieldScope>
            <Label>{t("kpi.period.month")}</Label>
            <Select value={String(month)} onValueChange={(value) => setMonth(Number(value))}>
              <SelectTrigger>
                <SelectValue />
              </SelectTrigger>
              <SelectContent>
                {Array.from({ length: 12 }, (_, index) => index + 1).map((value) => (
                  <SelectItem key={value} value={String(value)}>
                    {value}
                  </SelectItem>
                ))}
              </SelectContent>
            </Select>
          </FieldScope>
          {users.length > 1 && (
            <FieldScope className="sm:col-span-2">
              <Label>{t("kpi.user")}</Label>
              <SearchableSelect
                value={String(userId)}
                onChange={(value) => {
                  setForbidden(false);
                  setUserId(Number(value));
                }}
                ariaLabel={t("people.select")}
                options={users.map((user) => personOption(user, t))}
              />
            </FieldScope>
          )}
        </section>

        {forbidden && (
          <p
            role="status"
            className="rounded-2xl border border-warning/40 bg-warning-soft p-4 text-sm"
          >
            {t("kpi.viewForbidden")}
          </p>
        )}
        {exclusionId > 0 && <KpiExclusionDecision id={exclusionId} onDecided={() => void load()} />}

        {!dashboard ? (
          <section className="border border-dashed p-8 text-center">
            <ShieldAlert className="mx-auto h-7 w-7 text-muted-foreground" />
            <p className="mt-3 text-sm text-muted-foreground">{t("kpi.empty")}</p>
            <Button
              variant="outline"
              className="mt-4"
              onClick={() => void calculate()}
              disabled={busy}
            >
              {t("kpi.calculate.action")}
            </Button>
          </section>
        ) : (
          <>
            <p className="text-sm text-muted-foreground">
              {dashboard.userName}
              {dashboard.positionNameKey ? ` · ${t(dashboard.positionNameKey)}` : ""}
            </p>
            <section className="grid gap-3 sm:grid-cols-2 lg:grid-cols-4">
              <Metric label={t("kpi.totalScore")} value={score(dashboard.totalScore)} />
              <Metric
                label={t("kpi.quantitativeScore", { share: dashboard.quantitativeSharePercent })}
                value={score(dashboard.quantitativeScore)}
              />
              <Metric
                label={t("kpi.managerScore", { share: 100 - dashboard.quantitativeSharePercent })}
                value={score(dashboard.managerScore)}
              />
              <Metric
                label={t("kpi.period.status")}
                value={t(`kpi.periodStatus.${dashboard.periodStatus}`)}
              />
            </section>

            {isOpen && blockers.length > 0 && (
              <section
                role="status"
                className="flex items-start gap-3 rounded-2xl border border-warning/40 bg-warning-soft p-4 text-sm"
              >
                <AlertTriangle className="mt-0.5 h-4 w-4 shrink-0 text-warning-strong" />
                <div>
                  <p className="font-medium">{t("kpi.lock.blockedTitle")}</p>
                  <ul className="mt-1 list-disc space-y-0.5 pl-5 text-muted-foreground">
                    {blockers.map((code) => (
                      <li key={code}>{t(kpiCodeKey(code))}</li>
                    ))}
                  </ul>
                </div>
              </section>
            )}

            {dashboard.periodStatus === "Locked" && (
              <section className="flex items-start gap-3 rounded-2xl border bg-muted p-4 text-sm">
                <LockKeyhole className="mt-0.5 h-4 w-4 shrink-0 text-muted-foreground" />
                <div>
                  <p className="font-medium">
                    {t("kpi.lock.lockedBy", { name: dashboard.lockedByName ?? "—" })}
                  </p>
                  <p className="text-muted-foreground">{dashboard.lockNote ?? "—"}</p>
                </div>
              </section>
            )}

            <section className="overflow-x-auto rounded-2xl border">
              <table className="w-full min-w-[720px] text-sm">
                <thead>
                  <tr className="border-b text-left text-xs font-medium text-muted-foreground">
                    <th className="px-3 py-3">{t("kpi.metric")}</th>
                    <th className="px-3 py-3">{t("kpi.target")}</th>
                    <th className="px-3 py-3">{t("kpi.raw")}</th>
                    <th className="px-3 py-3">{t("kpi.score")}</th>
                    <th className="px-3 py-3">{t("kpi.status")}</th>
                  </tr>
                </thead>
                <tbody>
                  {dashboard.scores.map((item) => {
                    const reason = reasonOf(item.evidenceJson);
                    return (
                      <tr key={item.id} className="border-b last:border-b-0">
                        <td className="px-3 py-3 font-medium">
                          {item.names?.[lang] ?? t(item.nameKey)}
                          <div className="mt-0.5 text-xs font-normal text-muted-foreground">
                            {item.sourceModule} · {t("kpi.weight")}{" "}
                            {number.format(item.weight * 100)}%
                            {item.effectiveWeight != null &&
                            Math.abs(item.effectiveWeight - item.weight) > 0.0001
                              ? ` (${t("kpi.effectiveWeight", { value: number.format(item.effectiveWeight * 100) })})`
                              : ""}{" "}
                            · {t("kpi.version")} v{item.definitionVersion}
                          </div>
                          <details className="mt-1 text-xs font-normal text-muted-foreground">
                            <summary className="cursor-pointer">{t("kpi.evidence")}</summary>
                            <KpiEvidence item={item} />
                          </details>
                        </td>
                        <td className="px-3 py-3">
                          {formatValue(item.targetValue, item.unit)}
                          <div className="text-xs text-muted-foreground">
                            {t(`kpi.direction.${item.targetDirection}`)}
                          </div>
                        </td>
                        <td className="px-3 py-3">{formatValue(item.rawValue, item.unit)}</td>
                        <td className="px-3 py-3">
                          {item.score == null ? "—" : number.format(item.score)}
                        </td>
                        <td className="px-3 py-3">
                          <Badge
                            variant="outline"
                            className={`whitespace-nowrap ${statusStyle[item.status]}`}
                          >
                            {t(`kpi.scoreStatus.${item.status}`)}
                          </Badge>
                          {reason && (
                            <p className="mt-1 max-w-56 text-xs text-muted-foreground">
                              {t(`kpi.reason.${reason}`)}
                            </p>
                          )}
                        </td>
                      </tr>
                    );
                  })}
                </tbody>
              </table>
            </section>

            <section className="space-y-3 rounded-2xl border p-4">
              <div className="flex items-start gap-3">
                <UserRoundCheck className="mt-0.5 h-5 w-5 shrink-0 text-muted-foreground" />
                <div>
                  <h2 className="text-base font-semibold">{t("kpi.review.title")}</h2>
                  <p className="text-sm text-muted-foreground">
                    {dashboard.managerReview
                      ? t("kpi.review.by", {
                          name: dashboard.managerReview.reviewerName,
                          score: number.format(dashboard.managerReview.score),
                        })
                      : t("kpi.review.none")}
                  </p>
                  {(dashboard.canReview || dashboard.canResolveComplaints) && (
                    <KpiWorkTasks dashboard={dashboard} />
                  )}
                </div>
              </div>
              {dashboard.managerReview && !dashboard.canReview && (
                <ul className="grid gap-2 text-sm sm:grid-cols-2 lg:grid-cols-3">
                  {dashboard.managerReview.criteria.map((item) => (
                    <li key={item.code} className="flex justify-between gap-3 border-b py-1">
                      <span>{t(item.nameKey)}</span>
                      <span className="font-medium">{number.format(item.score)}</span>
                    </li>
                  ))}
                  {dashboard.managerReview.comment && (
                    <li className="text-muted-foreground sm:col-span-2 lg:col-span-3">
                      {dashboard.managerReview.comment}
                    </li>
                  )}
                </ul>
              )}
              {dashboard.canReview && (
                <div className="space-y-3">
                  <div className="grid gap-3 sm:grid-cols-2 lg:grid-cols-5">
                    {dashboard.criteria.map((item) => (
                      <FieldScope key={item.code}>
                        <Label>
                          {t(item.nameKey)} ({number.format(item.weight * 100)}%)
                        </Label>
                        <Input
                          type="number"
                          inputMode="decimal"
                          min={0}
                          max={100}
                          placeholder="0–100"
                          value={reviewScores[item.code] ?? ""}
                          onChange={(event) =>
                            setReviewScores((current) => ({
                              ...current,
                              [item.code]: event.target.value,
                            }))
                          }
                        />
                      </FieldScope>
                    ))}
                  </div>
                  <FieldScope>
                    <Label>{t("kpi.review.comment")}</Label>
                    <Textarea
                      maxLength={2000}
                      value={reviewComment}
                      onChange={(event) => setReviewComment(event.target.value)}
                    />
                  </FieldScope>
                  <p className="text-xs text-muted-foreground">{t("kpi.review.help")}</p>
                  <Button variant="outline" onClick={() => void saveReview()} disabled={busy}>
                    {t("kpi.review.save")}
                  </Button>
                </div>
              )}
            </section>

            <KpiAppeals dashboard={dashboard} busy={busy} run={run} />

            {canLock && isOpen && (
              <section className="flex flex-col gap-3 border-t pt-4 sm:flex-row sm:items-end">
                <FieldScope className="flex-1">
                  <Label>{t("kpi.lock.note")}</Label>
                  <Input
                    maxLength={1000}
                    placeholder={t("kpi.lock.notePlaceholder")}
                    value={lockNote}
                    onChange={(event) => setLockNote(event.target.value)}
                  />
                </FieldScope>
                <Button
                  variant="outline"
                  onClick={() => void lock()}
                  disabled={busy || blockers.length > 0}
                >
                  <LockKeyhole className="mr-2 h-4 w-4" />
                  {t("kpi.lock.action")}
                </Button>
              </section>
            )}
          </>
        )}

        {canLock && (
          <KpiLockAllPanel
            year={year}
            month={month}
            shown={dashboard}
            onChanged={() => void load()}
          />
        )}
      </div>
    </AdminLayout>
  );
};

/** HCNS closes the month for everyone whose period is ready and sees what blocks the rest. */
const KpiLockAllPanel = ({
  year,
  month,
  shown,
  onChanged,
}: {
  year: number;
  month: number;
  /** The result on screen: a new one means the list of who can be locked may have changed. */
  shown: KpiDashboardResponse | null;
  onChanged: () => void;
}) => {
  const { t, lang } = useI18n();
  const uiError = useUiError();
  const { toast } = useToast();
  const [readiness, setReadiness] = useState<KpiLockReadinessResponse | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [note, setNote] = useState("");
  const [busy, setBusy] = useState(false);
  const number = useMemo(() => new Intl.NumberFormat(lang, { maximumFractionDigits: 2 }), [lang]);

  const load = useCallback(async () => {
    setError(null);
    try {
      setReadiness((await adminApi.getKpiLockReadiness(year, month)).data);
    } catch (reason) {
      setError(uiError(reason));
    }
  }, [month, uiError, year]);

  useEffect(() => {
    void load();
  }, [load, shown]);

  const calculateAll = async () => {
    setBusy(true);
    try {
      const result = (await adminApi.calculateAllKpi(year, month)).data;
      toast({
        title: t("kpi.calculateAll.done", {
          calculated: result.calculatedCount,
          failed: result.failed.length,
        }),
        description: result.failed
          .map((item) => `${item.userName}: ${t(kpiCodeKey(item.code))}`)
          .join(" · "),
        variant: result.failed.length > 0 ? "destructive" : undefined,
      });
      onChanged();
    } catch (reason) {
      toast({ title: t("common.error"), description: uiError(reason), variant: "destructive" });
    } finally {
      setBusy(false);
    }
  };

  const lockAll = async () => {
    if (note.trim().length < 3) {
      toast({ title: t("kpi.error.lockNoteRequired"), variant: "destructive" });
      return;
    }
    setBusy(true);
    try {
      const result = (await adminApi.lockAllKpiPeriods(year, month, { note: note.trim() })).data;
      toast({
        title: t("kpi.lockAll.done", {
          locked: result.lockedCount,
          blocked: result.blocked.length,
        }),
      });
      setNote("");
      onChanged();
    } catch (reason) {
      toast({ title: t("common.error"), description: uiError(reason), variant: "destructive" });
    } finally {
      setBusy(false);
    }
  };

  const ready = readiness?.rows.filter((row) => row.status === "Ready").length ?? 0;
  const blocked = readiness?.rows.filter((row) => row.status === "Blocked").length ?? 0;
  const locked = readiness?.rows.filter((row) => row.status === "Locked").length ?? 0;

  return (
    <section className="space-y-3 rounded-2xl border p-4" aria-labelledby="kpi-lock-all-title">
      <div className="flex flex-wrap items-start justify-between gap-3">
        <div>
          <h2 id="kpi-lock-all-title" className="text-base font-semibold">
            {t("kpi.lockAll.title", { month: `${String(month).padStart(2, "0")}/${year}` })}
          </h2>
          {readiness && (
            <p className="text-sm text-muted-foreground">
              {t("kpi.lockAll.summary", {
                deadline: new Date(`${readiness.lockDeadline}T00:00:00`).toLocaleDateString(lang),
                ready,
                blocked,
                locked,
              })}
            </p>
          )}
        </div>
        <Button variant="outline" onClick={() => void calculateAll()} disabled={busy}>
          <Calculator className="mr-2 h-4 w-4" />
          {t("kpi.calculateAll.action")}
        </Button>
      </div>
      {error && <p className="text-sm text-destructive">{error}</p>}
      {readiness && readiness.rows.length > 0 && (
        <div className="overflow-x-auto">
          <table className="w-full min-w-[640px] text-sm">
            <thead>
              <tr className="border-b text-left text-xs font-medium text-muted-foreground">
                <th className="px-3 py-2">{t("kpi.user")}</th>
                <th className="px-3 py-2">{t("kpi.position")}</th>
                <th className="px-3 py-2">{t("kpi.lockAll.state")}</th>
                <th className="px-3 py-2">{t("kpi.totalScore")}</th>
              </tr>
            </thead>
            <tbody>
              {readiness.rows.map((row) => (
                <tr key={row.userId} className="border-b last:border-b-0 align-top">
                  <td className="px-3 py-2 font-medium">{row.userName}</td>
                  <td className="px-3 py-2">
                    {row.positionNameKey ? t(row.positionNameKey) : "—"}
                  </td>
                  <td className="px-3 py-2">
                    <Badge
                      variant="outline"
                      className={`whitespace-nowrap ${
                        row.status === "Ready"
                          ? statusStyle.Available
                          : row.status === "Blocked"
                            ? statusStyle.MissingData
                            : statusStyle.SourceUnavailable
                      }`}
                    >
                      {t(`kpi.lockAll.status.${row.status}`)}
                    </Badge>
                    {row.blockers.length > 0 && (
                      <ul className="mt-1 space-y-0.5 text-xs text-muted-foreground">
                        {row.blockers.map((code) => (
                          <li key={code}>{t(kpiCodeKey(code))}</li>
                        ))}
                      </ul>
                    )}
                  </td>
                  <td className="px-3 py-2">
                    {row.totalScore == null ? "—" : number.format(row.totalScore)}
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
      <div className="flex flex-col gap-3 sm:flex-row sm:items-end">
        <FieldScope className="flex-1">
          <Label>{t("kpi.lock.note")}</Label>
          <Input
            maxLength={1000}
            placeholder={t("kpi.lock.notePlaceholder")}
            value={note}
            onChange={(event) => setNote(event.target.value)}
          />
        </FieldScope>
        <Button variant="outline" onClick={() => void lockAll()} disabled={busy || ready === 0}>
          <LockKeyhole className="mr-2 h-4 w-4" />
          {t("kpi.lockAll.action", { count: ready })}
        </Button>
      </div>
    </section>
  );
};

const Metric = ({ label, value }: { label: string; value: string }) => (
  <div className="border-l-2 border-primary px-4 py-2">
    <p className="text-xs text-muted-foreground">{label}</p>
    <p className="mt-1 text-xl font-semibold">{value}</p>
  </div>
);

const KpiUsageGuide = () => {
  const { t } = useI18n();
  const steps = [
    { key: "select", icon: UserRoundSearch },
    { key: "calculate", icon: Calculator },
    { key: "review", icon: UserRoundCheck },
    { key: "lock", icon: LockKeyhole },
  ];
  const statusIcons = {
    Available: CheckCircle2,
    MissingData: AlertTriangle,
    MissingConfiguration: ShieldAlert,
    DataError: ShieldAlert,
    SourceUnavailable: AlertTriangle,
  } satisfies Record<KpiScoreStatus, typeof CheckCircle2>;

  return (
    <Accordion
      type="single"
      collapsible
      defaultValue="usage"
      className="border-y border-border bg-muted/70 px-4 sm:px-5"
    >
      <AccordionItem value="usage" className="border-0">
        <AccordionTrigger className="py-4 text-left hover:no-underline">
          <span className="flex items-center gap-3">
            <span className="flex h-9 w-9 shrink-0 items-center justify-center rounded-md border border-primary/20 bg-primary/10 text-primary">
              <BookOpen className="h-4 w-4" />
            </span>
            <span>
              <span className="block text-sm font-semibold">{t("kpi.guide.title")}</span>
              <span className="mt-0.5 block text-xs font-normal leading-5 text-muted-foreground">
                {t("kpi.howto.summary")}
              </span>
            </span>
          </span>
        </AccordionTrigger>
        <AccordionContent className="pb-5">
          <div className="grid gap-3 md:grid-cols-2 xl:grid-cols-4">
            {steps.map(({ key, icon: StepIcon }, index) => (
              <div key={key} className="min-h-36 rounded-md border border-border bg-background p-4">
                <div className="flex items-center justify-between gap-3">
                  <span className="flex h-9 w-9 items-center justify-center rounded-md bg-primary/10 text-primary">
                    <StepIcon className="h-4 w-4" />
                  </span>
                  <span className="text-xs font-semibold text-muted-foreground">
                    {String(index + 1).padStart(2, "0")}
                  </span>
                </div>
                <p className="mt-3 text-sm font-semibold leading-5">
                  {t(`kpi.howto.${key}.title`)}
                </p>
                <p className="mt-1.5 text-xs leading-5 text-muted-foreground">
                  {t(`kpi.howto.${key}.body`)}
                </p>
              </div>
            ))}
          </div>
          <div className="mt-4 grid gap-3 border-t border-border pt-4 md:grid-cols-2 xl:grid-cols-3">
            {SCORE_STATUSES.map((status) => {
              const StatusIcon = statusIcons[status];
              return (
                <div
                  key={status}
                  className="flex min-w-0 items-start gap-3 rounded-md border border-border bg-background p-3"
                >
                  <StatusIcon className="mt-0.5 h-4 w-4 shrink-0 text-muted-foreground" />
                  <div className="min-w-0">
                    <Badge variant="outline" className={statusStyle[status]}>
                      {t(`kpi.scoreStatus.${status}`)}
                    </Badge>
                    <p className="mt-1.5 text-xs leading-5 text-muted-foreground">
                      {t(`kpi.howto.status.${status}`)}
                    </p>
                  </div>
                </div>
              );
            })}
          </div>
        </AccordionContent>
      </AccordionItem>
    </Accordion>
  );
};

export default KpiDashboard;
