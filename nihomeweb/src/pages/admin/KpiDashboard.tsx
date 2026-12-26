import { useUiError } from "@/hooks/useUiError";
import { FieldScope } from "@/components/ui/field-scope";
import { personOption } from "@/lib/people";
import { SearchableSelect } from "@/components/ui/searchable-select";
import { useCallback, useEffect, useMemo, useState } from "react";
import {
  AlertTriangle,
  BookOpen,
  Calculator,
  Check,
  ChevronLeft,
  ChevronRight,
  Download,
  LockKeyhole,
  UserRoundCheck,
} from "lucide-react";
import { Link, useSearchParams } from "react-router-dom";
import AdminLayout from "@/components/layout/AdminLayout";
import { PageEmpty, PageError, PageLoading } from "@/components/PageState";
import { PageHeader } from "@/components/admin/ListLayout";
import { PersonChip } from "@/components/admin/PersonChip";
import { StatusPill, type StatusTone } from "@/components/admin/StatusPill";
import { KeyFigureStrip } from "@/components/admin/KeyFigureStrip";
import { cn } from "@/lib/utils";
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
import {
  DATE_2DIGIT,
  formatDate,
  formatMonthName,
  todayIsoDate,
  numberFormatter,
} from "@/lib/displaySettings";
import { kpiCodeKey } from "@/lib/apiError";
import { useKpiValueFormat } from "@/lib/kpi";
import { KpiAppeals, KpiExclusionDecision, KpiWorkTasks } from "./KpiAppeals";
import { groupNumber } from "@/lib/numberFormat";

const SCORE_TONE: Record<KpiScoreStatus, StatusTone> = {
  Available: "success",
  MissingData: "warning",
  MissingConfiguration: "warning",
  DataError: "warning",
  SourceUnavailable: "neutral",
};

const LOCK_TONE: Record<KpiLockRowStatus, StatusTone> = {
  Ready: "success",
  Blocked: "warning",
  Locked: "neutral",
};

/** Whoever can be locked now comes first, finished months last. */
const LOCK_ORDER: Record<KpiLockRowStatus, number> = { Ready: 0, Blocked: 1, Locked: 2 };

const CARD = "rounded-xl border border-border/80 bg-card erp-surface";

const SCORE_STATUSES: KpiScoreStatus[] = [
  "Available",
  "MissingData",
  "MissingConfiguration",
  "DataError",
  "SourceUnavailable",
];

type KpiLockRowStatus = KpiLockReadinessResponse["rows"][number]["status"];

interface KpiEvidenceRecord {
  Type: string;
  Id: number;
  Code: string;
  Name: string;
  Value: number;
  Basis: number;
  /** Permits: times the authority sent the permit back. */
  ReturnCount?: number | null;
  ScheduleSnapshot?: {
    ProjectId: number;
    RevisionVersion: number;
    AsOfDate: string;
    PlanPercent: number;
    ActualPercent: number;
    DelayPercent: number;
  } | null;
}

/** The records behind a value, by code and name, with what each one contributed. */
const KpiEvidence = ({
  item,
  openableScheduleProjectIds,
}: {
  item: KpiScoreResponse;
  openableScheduleProjectIds?: number[];
}) => {
  const { t, lang } = useI18n();
  const formatValue = useKpiValueFormat();
  const points = numberFormatter({ maximumFractionDigits: 1 });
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
            <div className="min-w-0 break-words">
              <p>
                {[
                  record.Code,
                  record.Name,
                  record.ReturnCount != null
                    ? t("permits.returnCount", { count: record.ReturnCount })
                    : "",
                ]
                  .filter(Boolean)
                  .join(" · ")}
              </p>
              {record.ScheduleSnapshot && (
                <div className="mt-1 space-y-1 tabular-nums">
                  <p>
                    {t("kpi.scheduleEvidence.date", {
                      date: formatDate(record.ScheduleSnapshot.AsOfDate, lang, DATE_2DIGIT),
                      version: record.ScheduleSnapshot.RevisionVersion,
                    })}
                  </p>
                  <p>
                    {t("kpi.scheduleEvidence.figures", {
                      plan: formatValue(record.ScheduleSnapshot.PlanPercent, "Percent"),
                      actual: formatValue(record.ScheduleSnapshot.ActualPercent, "Percent"),
                      delay: points.format(record.ScheduleSnapshot.DelayPercent),
                    })}
                  </p>
                  {openableScheduleProjectIds?.includes(record.ScheduleSnapshot.ProjectId) && (
                    <Link
                      className="inline-block py-1 font-medium text-primary underline underline-offset-2"
                      to={`/admin/operational-projects/${record.ScheduleSnapshot.ProjectId}?tab=schedule&view=progress`}
                    >
                      {t("kpi.scheduleEvidence.openCurrent")}
                    </Link>
                  )}
                </div>
              )}
            </div>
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
  const [scoreFilter, setScoreFilter] = useState<KpiScoreStatus | null>(null);
  const [dashboard, setDashboard] = useState<KpiDashboardResponse | null>(null);
  const [loading, setLoading] = useState(true);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [appealError, setAppealError] = useState<{ period: string; message: string } | null>(null);
  const appealPeriod = `${userId}:${year}:${month}`;
  const [lockNote, setLockNote] = useState("");
  const [reviewScores, setReviewScores] = useState<Record<string, string>>({});
  const [reviewComment, setReviewComment] = useState("");

  const number = useMemo(() => numberFormatter({ maximumFractionDigits: 2 }), [lang]);

  const showDashboard = useCallback((next: KpiDashboardResponse | null) => {
    setScoreFilter(null);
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

  useEffect(() => {
    setAppealError(null);
  }, [appealPeriod]);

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
    if (busy) return false;
    setAppealError(null);
    setBusy(true);
    try {
      showDashboard((await action()).data);
      toast({ title: done });
      return true;
    } catch (reason) {
      setAppealError({ period: appealPeriod, message: uiError(reason) });
      return false;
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

  const shiftMonth = (step: -1 | 1) => {
    const next = new Date(year, month - 1 + step, 1);
    if (next.getFullYear() < 2020 || next.getFullYear() > 2100) return;
    setYear(next.getFullYear());
    setMonth(next.getMonth() + 1);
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

  const scores = dashboard?.scores ?? [];
  const visibleScores = scoreFilter ? scores.filter((item) => item.status === scoreFilter) : scores;
  const isOpen = dashboard?.periodStatus === "Open";
  const blockers = dashboard?.lockBlockers ?? [];
  // The server says what is missing; the steps only put it in order.
  const steps = [
    {
      key: "calculate",
      label: t("kpi.calculate.action"),
      done: !blockers.includes("KPI_NOT_CALCULATED") && !blockers.includes("KPI_LOCK_RECALCULATE"),
    },
    {
      key: "review",
      label: t("kpi.next.review"),
      done: !blockers.includes("KPI_LOCK_REVIEW_MISSING"),
    },
    { key: "lock", label: t("kpi.lock.action"), done: false },
  ];
  const current = steps.find((step) => !step.done)?.key;
  // The lock form shows only when the server would accept it; otherwise the reasons say why.
  const lockable = canLock && current === "lock" && blockers.length === 0;
  const figure = (label: string, value: number | null | undefined) => ({
    label,
    value: value == null ? "—" : number.format(value),
    note: value == null ? t("kpi.incomplete") : undefined,
  });
  const hint =
    current === "calculate"
      ? t("kpi.next.hint.calculate")
      : current === "review"
        ? t(dashboard?.canReview ? "kpi.next.hint.review" : "kpi.next.hint.waitReview")
        : canLock
          ? lockable
            ? t("kpi.next.hint.lock")
            : null
          : t("kpi.next.hint.waitLock");
  const calculateButton = (primary: boolean) => (
    <Button
      variant={primary ? "default" : "outline"}
      onClick={() => void calculate()}
      disabled={busy}
    >
      <Calculator className="mr-2 h-4 w-4" />
      {t("kpi.calculate.action")}
    </Button>
  );

  return (
    <AdminLayout>
      <div className="space-y-5">
        <PageHeader
          title={t("kpi.title")}
          description={t("kpi.howto.summary")}
          actions={
            canExport && dashboard ? (
              <Button variant="outline" onClick={() => void exportCsv()}>
                <Download className="mr-2 h-4 w-4" />
                {t("kpi.export")}
              </Button>
            ) : undefined
          }
        />

        <section className={cn(CARD, "flex flex-wrap items-end gap-3 p-4")}>
          <div className="flex w-full flex-wrap items-end gap-2 sm:w-auto sm:flex-nowrap">
            <Button
              variant="outline"
              size="icon"
              aria-label={t("kpi.period.previous")}
              onClick={() => shiftMonth(-1)}
            >
              <ChevronLeft className="h-4 w-4" />
            </Button>
            <FieldScope className="min-w-[6.5rem] flex-1 sm:w-36 sm:flex-none">
              <Label>{t("kpi.period.month")}</Label>
              <Select value={String(month)} onValueChange={(value) => setMonth(Number(value))}>
                <SelectTrigger>
                  <SelectValue />
                </SelectTrigger>
                <SelectContent>
                  {Array.from({ length: 12 }, (_, index) => index + 1).map((value) => (
                    <SelectItem key={value} value={String(value)}>
                      {formatMonthName(value, lang)}
                    </SelectItem>
                  ))}
                </SelectContent>
              </Select>
            </FieldScope>
            <FieldScope className="w-24">
              <Label>{t("kpi.period.year")}</Label>
              <Input
                type="number"
                grouping={false}
                min={2020}
                max={2100}
                value={year}
                onChange={(event) => setYear(Number(event.target.value))}
              />
            </FieldScope>
            <Button
              variant="outline"
              size="icon"
              aria-label={t("kpi.period.next")}
              onClick={() => shiftMonth(1)}
            >
              <ChevronRight className="h-4 w-4" />
            </Button>
          </div>
          {users.length > 1 && (
            <FieldScope className="w-full sm:w-auto sm:min-w-64 sm:flex-1">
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
            className="rounded-md border border-warning/40 bg-warning-soft px-3 py-2 text-sm text-warning-strong"
          >
            {t("kpi.viewForbidden")}
          </p>
        )}
        {exclusionId > 0 && <KpiExclusionDecision id={exclusionId} onDecided={() => void load()} />}

        {!dashboard ? (
          <PageEmpty message={t("kpi.empty")} action={calculateButton(true)} />
        ) : (
          <>
            <section className={cn(CARD, "space-y-4 p-4 sm:p-5")}>
              <div className="flex flex-wrap items-center justify-between gap-2">
                <div className="flex flex-wrap items-center gap-2.5">
                  <PersonChip name={dashboard.userName} size="sm" />
                  {dashboard.positionNameKey && (
                    <span className="text-sm text-muted-foreground">
                      {t(dashboard.positionNameKey)}
                    </span>
                  )}
                </div>
                <StatusPill tone={isOpen ? "info" : "neutral"}>
                  {t(`kpi.periodStatus.${dashboard.periodStatus}`)}
                </StatusPill>
              </div>

              {isOpen ? (
                <>
                  <h2 className="text-base font-semibold">{t("kpi.next.title")}</h2>
                  <ol className="flex flex-col gap-2 sm:flex-row sm:flex-wrap sm:gap-x-8">
                    {steps.map((step, index) => {
                      const state = step.done
                        ? "done"
                        : step.key === current
                          ? "current"
                          : "waiting";
                      return (
                        <li
                          key={step.key}
                          aria-current={state === "current" ? "step" : undefined}
                          className="flex items-center gap-2 text-sm"
                        >
                          <span
                            className={cn(
                              "flex h-6 w-6 shrink-0 items-center justify-center rounded-full border text-xs font-semibold tabular-nums",
                              state === "done" &&
                                "border-success/30 bg-success-soft text-success-strong",
                              state === "current" &&
                                "border-foreground bg-foreground text-background",
                              state === "waiting" && "border-border text-muted-foreground",
                            )}
                          >
                            {step.done ? (
                              <Check className="h-3.5 w-3.5" aria-hidden />
                            ) : (
                              groupNumber(index + 1)
                            )}
                          </span>
                          <span
                            className={
                              state === "current" ? "font-semibold" : "text-muted-foreground"
                            }
                          >
                            {step.label}
                          </span>
                          <span className="sr-only">{t(`kpi.next.state.${state}`)}</span>
                        </li>
                      );
                    })}
                  </ol>

                  {blockers.length > 0 && (
                    <div
                      role="status"
                      className="flex items-start gap-2.5 rounded-lg border border-warning/35 bg-warning-soft/60 p-3 text-sm"
                    >
                      <AlertTriangle
                        className="mt-0.5 h-4 w-4 shrink-0 text-warning-strong"
                        aria-hidden
                      />
                      <div>
                        <p className="font-medium">{t("kpi.lock.blockedTitle")}</p>
                        <ul className="mt-1 space-y-0.5 text-muted-foreground">
                          {blockers.map((code) => (
                            <li key={code}>{t(kpiCodeKey(code))}</li>
                          ))}
                        </ul>
                      </div>
                    </div>
                  )}

                  {hint && <p className="text-sm">{hint}</p>}
                  <div className="flex flex-col gap-3 sm:flex-row sm:flex-wrap sm:items-end">
                    {lockable && (
                      <FieldScope className="sm:min-w-64 sm:flex-1">
                        <Label>{t("kpi.lock.note")}</Label>
                        <Input
                          maxLength={1000}
                          placeholder={t("kpi.lock.notePlaceholder")}
                          value={lockNote}
                          onChange={(event) => setLockNote(event.target.value)}
                        />
                      </FieldScope>
                    )}
                    {lockable && (
                      <Button onClick={() => void lock()} disabled={busy}>
                        <LockKeyhole className="mr-2 h-4 w-4" />
                        {t("kpi.lock.action")}
                      </Button>
                    )}
                    {current === "review" && dashboard.canReview && (
                      <Button
                        variant="outline"
                        className="xl:hidden"
                        onClick={() =>
                          document.getElementById("kpi-review")?.scrollIntoView({ block: "start" })
                        }
                      >
                        <UserRoundCheck className="mr-2 h-4 w-4" />
                        {t("kpi.next.goReview")}
                      </Button>
                    )}
                    {calculateButton(current === "calculate")}
                  </div>
                </>
              ) : (
                <div className="flex items-start gap-2.5 text-sm">
                  <LockKeyhole
                    className="mt-0.5 h-4 w-4 shrink-0 text-muted-foreground"
                    aria-hidden
                  />
                  <div>
                    <p className="font-medium">
                      {t("kpi.lock.lockedBy", { name: dashboard.lockedByName ?? "—" })}
                    </p>
                    <p className="text-muted-foreground">{dashboard.lockNote ?? "—"}</p>
                  </div>
                </div>
              )}
            </section>

            <div className="grid items-start gap-5 xl:grid-cols-[minmax(0,1fr)_352px]">
              <div className="min-w-0 space-y-5">
                <KeyFigureStrip
                  columns={3}
                  items={[
                    figure(t("kpi.totalScore"), dashboard.totalScore),
                    figure(
                      t("kpi.quantitativeScore", { share: dashboard.quantitativeSharePercent }),
                      dashboard.quantitativeScore,
                    ),
                    figure(
                      t("kpi.managerScore", { share: 100 - dashboard.quantitativeSharePercent }),
                      dashboard.managerScore,
                    ),
                  ]}
                />

                <section className={cn(CARD, "overflow-hidden")}>
                  {scores.length > 0 && (
                    <div className="space-y-2 border-b border-border/80 p-3">
                      <div
                        role="group"
                        aria-label={t("kpi.status")}
                        className="flex flex-wrap gap-2"
                      >
                        {[null, ...SCORE_STATUSES].map((status) => {
                          const count = status
                            ? scores.filter((item) => item.status === status).length
                            : scores.length;
                          if (!count) return null;
                          return (
                            <Button
                              key={status ?? "all"}
                              type="button"
                              size="sm"
                              variant={scoreFilter === status ? "default" : "outline"}
                              aria-pressed={scoreFilter === status}
                              className="h-auto min-h-9 whitespace-normal py-2 max-md:min-h-11"
                              onClick={() => setScoreFilter(status)}
                            >
                              {status ? t(`kpi.scoreStatus.${status}`) : t("common.all")}
                              <span className="ml-1.5 tabular-nums">{count}</span>
                            </Button>
                          );
                        })}
                      </div>
                      {scoreFilter && (
                        <p role="status" className="text-sm text-muted-foreground">
                          {t(`kpi.howto.status.${scoreFilter}`)}
                        </p>
                      )}
                    </div>
                  )}
                  {scores.length === 0 ? (
                    <p className="p-4 text-sm text-muted-foreground">{t("kpi.empty")}</p>
                  ) : (
                    <table className="block w-full text-sm md:table">
                      <thead className="hidden bg-workspace/65 md:table-header-group">
                        <tr className="border-b border-border/80 text-left text-xs text-muted-foreground">
                          <th className="px-4 py-3 font-medium">{t("kpi.metric")}</th>
                          <th className="px-3 py-3 font-medium">{t("kpi.target")}</th>
                          <th className="px-3 py-3 font-medium">{t("kpi.raw")}</th>
                          <th className="px-3 py-3 font-medium">{t("kpi.score")}</th>
                          <th className="px-3 py-3 font-medium">{t("kpi.status")}</th>
                        </tr>
                      </thead>
                      <tbody className="block divide-y divide-border/70 md:table-row-group">
                        {visibleScores.map((item) => {
                          const reason = reasonOf(item.evidenceJson);
                          return (
                            <tr
                              key={item.id}
                              className="grid grid-cols-3 gap-3 p-4 align-top [overflow-wrap:anywhere] md:table-row md:p-0"
                            >
                              <td className="col-span-3 md:px-4 md:py-3">
                                <p className="font-medium">
                                  {item.names?.[lang] ?? t(item.nameKey)}
                                </p>
                                <p className="mt-0.5 text-xs text-muted-foreground">
                                  {t("kpi.weight")} {number.format(item.weight * 100)}%
                                  {item.effectiveWeight != null &&
                                  Math.abs(item.effectiveWeight - item.weight) > 0.0001
                                    ? ` (${t("kpi.effectiveWeight", { value: number.format(item.effectiveWeight * 100) })})`
                                    : ""}
                                </p>
                                <details className="mt-1 text-xs text-muted-foreground">
                                  <summary className="cursor-pointer hover:text-foreground">
                                    {t("kpi.evidence")}
                                  </summary>
                                  <p className="mt-1">
                                    {item.sourceModule} · {t("kpi.version")} v
                                    {item.definitionVersion}
                                  </p>
                                  <KpiEvidence
                                    item={item}
                                    openableScheduleProjectIds={
                                      dashboard.openableScheduleProjectIds
                                    }
                                  />
                                </details>
                              </td>
                              <td className="md:px-3 md:py-3">
                                <CellLabel text={t("kpi.target")} />
                                <span className="font-medium tabular-nums">
                                  {formatValue(item.targetValue, item.unit)}
                                </span>
                                <span className="block text-xs text-muted-foreground">
                                  {t(`kpi.direction.${item.targetDirection}`)}
                                </span>
                              </td>
                              <td className="tabular-nums md:px-3 md:py-3">
                                <CellLabel text={t("kpi.raw")} />
                                {formatValue(item.rawValue, item.unit)}
                              </td>
                              <td className="font-semibold tabular-nums md:px-3 md:py-3">
                                <CellLabel text={t("kpi.score")} />
                                {item.score == null ? "—" : number.format(item.score)}
                              </td>
                              <td className="col-span-3 md:px-3 md:py-3">
                                <StatusPill
                                  tone={SCORE_TONE[item.status]}
                                  className="whitespace-normal"
                                >
                                  {t(`kpi.scoreStatus.${item.status}`)}
                                </StatusPill>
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
                  )}
                </section>
              </div>

              <div className="min-w-0 space-y-5">
                <section id="kpi-review" className={cn(CARD, "scroll-mt-20 space-y-3 p-4")}>
                  <div>
                    <h2 className="flex items-center gap-2 text-base font-semibold">
                      <UserRoundCheck className="h-4 w-4 text-muted-foreground" aria-hidden />
                      {t("kpi.review.title")}
                    </h2>
                    <p className="mt-1 text-sm text-muted-foreground">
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
                  {dashboard.managerReview && !dashboard.canReview && (
                    <ul className="text-sm">
                      {dashboard.managerReview.criteria.map((item) => (
                        <li key={item.code} className="flex justify-between gap-3 border-b py-1.5">
                          <span>{t(item.nameKey)}</span>
                          <span className="font-medium tabular-nums">
                            {number.format(item.score)}
                          </span>
                        </li>
                      ))}
                      {dashboard.managerReview.comment && (
                        <li className="pt-2 text-muted-foreground">
                          {dashboard.managerReview.comment}
                        </li>
                      )}
                    </ul>
                  )}
                  {dashboard.canReview && (
                    <div className="space-y-3">
                      <div className="grid gap-3 sm:grid-cols-2 xl:grid-cols-1">
                        {dashboard.criteria.map((item) => (
                          <FieldScope
                            key={item.code}
                            className="flex items-center justify-between gap-3"
                          >
                            <Label>
                              {t(item.nameKey)} ({number.format(item.weight * 100)}%)
                            </Label>
                            <Input
                              className="w-20 shrink-0 text-right"
                              type="number"
                              inputMode="decimal"
                              min={0}
                              max={100}
                              placeholder="0–100"
                              value={reviewScores[item.code] ?? ""}
                              onChange={(event) =>
                                setReviewScores((previous) => ({
                                  ...previous,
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
                      <Button
                        variant={current === "review" ? "default" : "outline"}
                        onClick={() => void saveReview()}
                        disabled={busy}
                      >
                        {t("kpi.review.save")}
                      </Button>
                    </div>
                  )}
                </section>

                {appealError?.period === appealPeriod && (
                  <p role="alert" className="text-sm text-destructive">
                    {appealError.message}
                  </p>
                )}
                <KpiAppeals dashboard={dashboard} busy={busy} run={run} />
              </div>
            </div>
          </>
        )}

        {canLock && (
          <KpiLockAllPanel
            year={year}
            month={month}
            shown={dashboard}
            onChanged={() => void load()}
            onSelect={(id) => {
              setForbidden(false);
              setUserId(id);
            }}
          />
        )}

        <KpiUsageGuide />
      </div>
    </AdminLayout>
  );
};

/** Column name shown beside a value when a table row is stacked on a phone. */
const CellLabel = ({ text }: { text: string }) => (
  <span className="block text-xs font-normal text-muted-foreground md:hidden">{text}</span>
);

/** HCNS closes the month for everyone whose period is ready and sees what blocks the rest. */
const KpiLockAllPanel = ({
  year,
  month,
  shown,
  onChanged,
  onSelect,
}: {
  year: number;
  month: number;
  /** The result on screen: a new one means the list of who can be locked may have changed. */
  shown: KpiDashboardResponse | null;
  onChanged: () => void;
  onSelect: (userId: number) => void;
}) => {
  const { t, lang } = useI18n();
  const uiError = useUiError();
  const { toast } = useToast();
  const [readiness, setReadiness] = useState<KpiLockReadinessResponse | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [note, setNote] = useState("");
  const [busy, setBusy] = useState(false);
  const number = useMemo(() => numberFormatter({ maximumFractionDigits: 2 }), [lang]);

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

  const rows = [...(readiness?.rows ?? [])].sort(
    (a, b) => LOCK_ORDER[a.status] - LOCK_ORDER[b.status],
  );

  return (
    <section className={cn(CARD, "space-y-3 p-4 sm:p-5")} aria-labelledby="kpi-lock-all-title">
      <div className="flex flex-wrap items-start justify-between gap-3">
        <div>
          <h2 id="kpi-lock-all-title" className="text-base font-semibold">
            {t("kpi.lockAll.title", { month: `${String(month).padStart(2, "0")}/${year}` })}
          </h2>
          {readiness && (
            <p className="text-sm text-muted-foreground">
              {t("kpi.lockAll.summary", {
                deadline: formatDate(`${readiness.lockDeadline}T00:00:00`, lang, DATE_2DIGIT),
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
      {rows.length > 0 && (
        <table className="block w-full text-sm md:table">
          <thead className="hidden md:table-header-group">
            <tr className="border-b text-left text-xs text-muted-foreground">
              <th className="px-3 py-2 font-medium">{t("kpi.user")}</th>
              <th className="px-3 py-2 font-medium">{t("kpi.position")}</th>
              <th className="px-3 py-2 font-medium">{t("kpi.lockAll.state")}</th>
              <th className="px-3 py-2 font-medium">{t("kpi.totalScore")}</th>
            </tr>
          </thead>
          <tbody className="block md:table-row-group">
            {rows.map((row) => (
              <tr
                key={row.userId}
                className="block border-b py-3 align-top last:border-b-0 md:table-row md:py-0"
              >
                <td className="block md:table-cell md:px-3 md:py-2">
                  <button
                    type="button"
                    className="text-left font-medium underline decoration-border underline-offset-4 hover:decoration-foreground pointer-coarse:min-h-11"
                    onClick={() => onSelect(row.userId)}
                  >
                    {row.userName}
                  </button>
                </td>
                <td className="block text-muted-foreground md:table-cell md:px-3 md:py-2">
                  {row.positionNameKey ? t(row.positionNameKey) : "—"}
                </td>
                <td className="block py-1 md:table-cell md:px-3 md:py-2">
                  <StatusPill tone={LOCK_TONE[row.status]}>
                    {t(`kpi.lockAll.status.${row.status}`)}
                  </StatusPill>
                  {row.blockers.length > 0 && (
                    <ul className="mt-1 space-y-0.5 text-xs text-muted-foreground">
                      {row.blockers.map((code) => (
                        <li key={code}>{t(kpiCodeKey(code))}</li>
                      ))}
                    </ul>
                  )}
                </td>
                {/* Phones skip the empty score so the stacked list stays short. */}
                <td
                  className={cn(
                    "block tabular-nums md:table-cell md:px-3 md:py-2",
                    row.totalScore == null && "hidden",
                  )}
                >
                  <CellLabel text={t("kpi.totalScore")} />
                  {row.totalScore == null ? "—" : number.format(row.totalScore)}
                </td>
              </tr>
            ))}
          </tbody>
        </table>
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

/** How the page works. Closed by default, so the person's scores lead the page. */
const KpiUsageGuide = () => {
  const { t } = useI18n();
  const steps = ["pick", "calculate", "scoring", "lock"];

  return (
    <Accordion type="single" collapsible className={cn(CARD, "px-4")}>
      <AccordionItem value="usage" className="border-0">
        <AccordionTrigger className="py-3 text-left text-sm hover:no-underline">
          <span className="flex items-center gap-2">
            <BookOpen className="h-4 w-4 shrink-0 text-muted-foreground" aria-hidden />
            {t("kpi.guide.title")}
          </span>
        </AccordionTrigger>
        <AccordionContent className="space-y-5 pb-4">
          {/* The steps happen in this order every month, so they are numbered. */}
          <ol className="grid gap-4 md:grid-cols-2 xl:grid-cols-4">
            {steps.map((key, index) => (
              <li key={key} className="flex gap-3">
                <span className="flex h-6 w-6 shrink-0 items-center justify-center rounded-full bg-muted text-xs font-semibold tabular-nums">
                  {groupNumber(index + 1)}
                </span>
                <div className="min-w-0">
                  <p className="text-sm font-medium">{t(`kpi.howto.${key}.title`)}</p>
                  <p className="mt-1 text-sm text-muted-foreground">{t(`kpi.howto.${key}.body`)}</p>
                </div>
              </li>
            ))}
          </ol>
          <dl className="grid gap-x-6 gap-y-3 border-t pt-4 md:grid-cols-2 xl:grid-cols-3">
            {SCORE_STATUSES.map((status) => (
              <div key={status} className="min-w-0">
                <dt>
                  <StatusPill tone={SCORE_TONE[status]}>
                    {t(`kpi.scoreStatus.${status}`)}
                  </StatusPill>
                </dt>
                <dd className="mt-1 text-sm text-muted-foreground">
                  {t(`kpi.howto.status.${status}`)}
                </dd>
              </div>
            ))}
          </dl>
        </AccordionContent>
      </AccordionItem>
    </Accordion>
  );
};

export default KpiDashboard;
