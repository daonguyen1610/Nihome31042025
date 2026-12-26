import { ListPagination } from "@/components/admin/ListPagination";
import {
  constructionProjectPageSize,
  useConstructionProjectPage,
} from "./useConstructionProjectPage";
import { useCallback, useEffect, useRef, useState } from "react";
import { AlertTriangle, Ban, CheckCircle2, CircleDashed, Plus, Trash2 } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import { Textarea } from "@/components/ui/textarea";
import { InlineWarning, PageEmpty, PageError, PageLoading } from "@/components/PageState";
import { useToast } from "@/hooks/use-toast";
import { usePermissions } from "@/hooks/usePermissions";
import { useUiError } from "@/hooks/useUiError";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { formatDate, formatDateTime } from "@/lib/displaySettings";
import { useI18n } from "@/lib/i18n";
import { randomId } from "@/lib/randomId";
import { cn } from "@/lib/utils";
import {
  rollingPlansApi,
  type RollingPlan,
  type RollingPlanChange,
  type RollingPlanLine,
  type RollingPlanLineInput,
  type RollingPlanMember,
  type RollingPlanSuggestedLine,
  type RollingPlanSummary,
} from "@/services/rollingPlansApi";
import { ConstructionStatusBadge } from "./constructionUi";
import { PersonChip } from "@/components/admin/PersonChip";
import { groupNumber } from "@/lib/numberFormat";

const MAX_PERCENT = 100;
const WEEK_DAYS = 7;

function addDays(iso: string, days: number): string {
  const day = new Date(`${iso}T00:00:00Z`);
  day.setUTCDate(day.getUTCDate() + days);
  return day.toISOString().slice(0, 10);
}

interface LineDraft {
  taskId: number;
  wbs: string | null;
  taskName: string;
  responsibleUserId: string;
  week1: string;
  week2: string;
  obstacle: string;
  lateCause: string;
  showCause: boolean;
  carriedOver: boolean;
  /** Late or already changed: the server keeps the line in the plan until the week ends. */
  isLocked: boolean;
  changes: RollingPlanChange[];
}

interface Editor {
  planId: number | null;
  rowVersion: string | null;
  weekStart: string;
  lines: LineDraft[];
  members: RollingPlanMember[];
  suggestions: RollingPlanSuggestedLine[];
}

const fromSuggestion = (line: RollingPlanSuggestedLine): LineDraft => ({
  taskId: line.taskId,
  wbs: line.wbs,
  taskName: line.taskName,
  responsibleUserId: "",
  week1: "",
  week2: "",
  obstacle: "",
  lateCause: "",
  showCause: false,
  carriedOver: line.carriedOver,
  isLocked: false,
  changes: [],
});

const fromLine = (line: RollingPlanLine): LineDraft => ({
  taskId: line.taskId,
  wbs: line.wbs,
  taskName: line.taskName,
  responsibleUserId: String(line.responsibleUserId),
  week1: String(line.expectedWeek1Percent),
  week2: String(line.expectedWeek2Percent),
  obstacle: line.obstacle ?? "",
  lateCause: line.lateCause ?? "",
  showCause: line.isLate,
  carriedOver: false,
  isLocked: line.isLate || line.changes.length > 0,
  changes: line.changes,
});

const isPercent = (value: string) =>
  value.trim() !== "" && Number(value) >= 0 && Number(value) <= MAX_PERCENT;

/** Late lines first, so the people in the meeting see what needs attention before what is fine. */
const attentionRank = (line: RollingPlanLine) => (line.needsCause ? 0 : line.isLate ? 1 : 2);

/** Two-week look-ahead plan of the site team (spec 005, User Story 10). */
export function RollingPlanPanel({ projectId }: { projectId: number }) {
  const { t, lang } = useI18n();
  const uiError = useUiError();
  const { toast } = useToast();
  const { has } = usePermissions();
  const canManage = has(ADMIN_PERMS.rollingPlansManage);
  const [summaries, setSummaries] = useState<RollingPlanSummary[]>([]);
  const [plan, setPlan] = useState<RollingPlan | null>(null);
  const [editor, setEditor] = useState<Editor | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [actionError, setActionError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const [causes, setCauses] = useState<Record<number, string>>({});
  // One key per save attempt: a double click or a retry after a dropped connection saves once.
  const idempotencyKey = useRef(randomId());

  const date = (value: string) => formatDate(value, lang, { timeZone: "UTC" });
  const weekLabel = (weekStart: string) =>
    t("rollingPlans.week", {
      start: date(weekStart),
      end: date(addDays(weekStart, WEEK_DAYS - 1)),
    });

  const open = useCallback(
    async (id: number) => {
      try {
        const { data } = await rollingPlansApi.get(projectId, id);
        setPlan(data);
        setCauses({});
      } catch (cause) {
        setActionError(uiError(cause));
      }
    },
    [projectId, uiError],
  );

  const { page, setPage, total, readTotal, recordId } = useConstructionProjectPage("planId");
  const load = useCallback(
    async (select?: number) => {
      setLoading(true);
      setError(null);
      try {
        const { data, headers } = await rollingPlansApi.list(projectId, { page, recordId });
        readTotal(headers["x-total-count"]);
        setSummaries(data);
        const target = select ?? data.find((x) => !x.isClosed)?.id ?? data[0]?.id;
        if (target) await open(target);
        else setPlan(null);
      } catch (cause) {
        setError(uiError(cause));
      } finally {
        setLoading(false);
      }
    },
    [page, recordId, readTotal, projectId, uiError, open],
  );
  useEffect(() => {
    void load(recordId);
  }, [load, recordId]);

  async function startNew() {
    setActionError(null);
    setBusy(true);
    try {
      const { data } = await rollingPlansApi.prefill(projectId);
      if (data.missingCauses.length > 0) {
        setActionError(
          t("rollingPlans.missingCauses", {
            count: data.missingCauses.length,
            names: data.missingCauses.map((x) => x.taskName).join(", "),
          }),
        );
        return;
      }
      idempotencyKey.current = randomId();
      setEditor({
        planId: null,
        rowVersion: null,
        weekStart: data.weekStart,
        lines: data.lines.map(fromSuggestion),
        members: data.members,
        suggestions: [],
      });
    } catch (cause) {
      setActionError(uiError(cause));
    } finally {
      setBusy(false);
    }
  }

  async function startEdit(current: RollingPlan) {
    setActionError(null);
    setBusy(true);
    try {
      const { data } = await rollingPlansApi.prefill(projectId, current.weekStart);
      idempotencyKey.current = randomId();
      setEditor({
        planId: current.id,
        rowVersion: current.rowVersion,
        weekStart: current.weekStart,
        lines: current.lines.map(fromLine),
        members: data.members,
        suggestions: data.lines,
      });
    } catch (cause) {
      setActionError(uiError(cause));
    } finally {
      setBusy(false);
    }
  }

  const changeLine = (taskId: number, patch: Partial<LineDraft>) => {
    // A message about the last save no longer applies once the person edits a line.
    setActionError(null);
    setEditor(
      (current) =>
        current && {
          ...current,
          lines: current.lines.map((x) => (x.taskId === taskId ? { ...x, ...patch } : x)),
        },
    );
  };

  async function save() {
    if (!editor) return;
    const invalid = editor.lines.some(
      (x) => !x.responsibleUserId || !isPercent(x.week1) || !isPercent(x.week2),
    );
    if (invalid || editor.lines.length === 0) {
      setActionError(t("rollingPlans.error.lineInvalid"));
      return;
    }
    const lines: RollingPlanLineInput[] = editor.lines.map((x) => ({
      taskId: x.taskId,
      responsibleUserId: Number(x.responsibleUserId),
      expectedWeek1Percent: Number(x.week1),
      expectedWeek2Percent: Number(x.week2),
      obstacle: x.obstacle.trim() || null,
      lateCause: x.lateCause.trim() || null,
    }));
    setBusy(true);
    setActionError(null);
    try {
      const { data } =
        editor.planId === null
          ? await rollingPlansApi.create(projectId, editor.weekStart, lines, idempotencyKey.current)
          : await rollingPlansApi.update(
              projectId,
              editor.planId,
              lines,
              editor.rowVersion ?? "",
              idempotencyKey.current,
            );
      toast({ title: t("rollingPlans.saved") });
      setEditor(null);
      await load(data.id);
    } catch (cause) {
      setActionError(uiError(cause));
      // The failed attempt is over; a retry is a new save and must not replay the old key.
      idempotencyKey.current = randomId();
      // Another user changed the plan: take the current version so a retry can succeed, and keep what was typed.
      const planId = editor.planId;
      if (
        (cause as { response?: { status?: number } }).response?.status === 409 &&
        planId !== null
      ) {
        try {
          const { data } = await rollingPlansApi.get(projectId, planId);
          setPlan(data);
          setEditor((current) => current && { ...current, rowVersion: data.rowVersion });
        } catch {
          // The error above already tells the person what happened; the editor stays as it is.
        }
      }
    } finally {
      setBusy(false);
    }
  }

  async function saveCause(current: RollingPlan, line: RollingPlanLine) {
    const text = (causes[line.id] ?? line.lateCause ?? "").trim();
    if (!text) return;
    setBusy(true);
    setActionError(null);
    try {
      const { data } = await rollingPlansApi.setLateCause(
        projectId,
        current.id,
        line.id,
        text,
        current.rowVersion,
        randomId(),
      );
      setPlan(data);
      toast({ title: t("rollingPlans.causeSaved") });
    } catch (cause) {
      setActionError(uiError(cause));
      void open(current.id);
    } finally {
      setBusy(false);
    }
  }

  if (loading) return <PageLoading />;
  if (error) return <PageError message={error} onRetry={() => void load()} />;

  const currentWeekPlanned = summaries.some((x) => !x.isClosed);
  const showNew = canManage && !editor && !currentWeekPlanned;
  const showEdit = canManage && !editor && plan !== null && !plan.isClosed;
  const createButton = (
    <Button onClick={() => void startNew()} disabled={busy} className="w-full sm:w-auto">
      <Plus className="mr-2 h-4 w-4" aria-hidden />
      {t("rollingPlans.create")}
    </Button>
  );

  return (
    <div className="space-y-5" data-testid="rolling-plans">
      {!recordId && (
        <ListPagination
          page={page}
          pageSize={constructionProjectPageSize}
          total={total}
          onPageChange={setPage}
          disabled={loading}
        />
      )}
      {editor ? (
        <PlanEditor
          editor={editor}
          busy={busy}
          error={actionError}
          weekLabel={weekLabel(editor.weekStart)}
          onChange={changeLine}
          onRemove={(taskId) =>
            setEditor(
              (current) =>
                current && { ...current, lines: current.lines.filter((x) => x.taskId !== taskId) },
            )
          }
          onAdd={(line) =>
            setEditor(
              (current) =>
                current && { ...current, lines: [...current.lines, fromSuggestion(line)] },
            )
          }
          onSave={() => void save()}
          onCancel={() => {
            setEditor(null);
            setActionError(null);
          }}
        />
      ) : (
        <>
          {summaries.length > 1 || (showNew && plan) ? (
            <div className="flex flex-col gap-3 sm:flex-row sm:items-end sm:justify-between">
              {summaries.length > 1 ? (
                <div className="space-y-1 sm:w-80">
                  <Label htmlFor="rolling-plan-week">{t("rollingPlans.weekField")}</Label>
                  <Select
                    value={plan ? String(plan.id) : undefined}
                    onValueChange={(value) => void open(Number(value))}
                  >
                    <SelectTrigger id="rolling-plan-week">
                      <SelectValue />
                    </SelectTrigger>
                    <SelectContent>
                      {summaries.map((item) => (
                        <SelectItem key={item.id} value={String(item.id)}>
                          {weekLabel(item.weekStart)}
                          {item.isClosed ? "" : ` · ${t("rollingPlans.status.open")}`}
                        </SelectItem>
                      ))}
                    </SelectContent>
                  </Select>
                </div>
              ) : (
                <span />
              )}
              {showNew && plan ? createButton : null}
            </div>
          ) : null}
          {!canManage ? (
            <p className="text-sm text-muted-foreground">{t("rollingPlans.noPermission")}</p>
          ) : null}
          {actionError ? <InlineWarning message={actionError} /> : null}
          {plan ? (
            <PlanView
              plan={plan}
              weekLabel={weekLabel(plan.weekStart)}
              windowEnd={date(plan.windowEnd)}
              canManage={canManage}
              busy={busy}
              onEdit={showEdit ? () => void startEdit(plan) : undefined}
              causes={causes}
              onCause={(lineId, value) => setCauses((current) => ({ ...current, [lineId]: value }))}
              onSaveCause={(line) => void saveCause(plan, line)}
            />
          ) : (
            <PageEmpty
              message={t("rollingPlans.empty")}
              action={showNew ? createButton : undefined}
            />
          )}
        </>
      )}
    </div>
  );
}

function PlanView({
  plan,
  weekLabel,
  windowEnd,
  canManage,
  busy,
  onEdit,
  causes,
  onCause,
  onSaveCause,
}: {
  plan: RollingPlan;
  weekLabel: string;
  windowEnd: string;
  canManage: boolean;
  busy: boolean;
  onEdit?: () => void;
  causes: Record<number, string>;
  onCause: (lineId: number, value: string) => void;
  onSaveCause: (line: RollingPlanLine) => void;
}) {
  const { t } = useI18n();
  const lines = [...plan.lines].sort((a, b) => attentionRank(a) - attentionRank(b));
  const late = lines.filter((x) => x.isLate).length;
  const noData = lines.filter((x) => !x.hasActual || x.actualPercent === null).length;
  const onTrack = lines.filter((x) => x.hasActual && !x.isLate && !x.isCancelledTask).length;
  const missing = lines.filter((x) => x.needsCause);
  return (
    <section className="space-y-4" aria-label={weekLabel}>
      <div className="flex flex-wrap items-start justify-between gap-x-4 gap-y-3">
        <div className="space-y-1">
          <div className="flex flex-wrap items-center gap-x-3 gap-y-1">
            <h3 className="text-lg font-semibold">{weekLabel}</h3>
            <ConstructionStatusBadge tone={plan.isClosed ? "muted" : "info"}>
              {t(plan.isClosed ? "rollingPlans.status.closed" : "rollingPlans.status.open")}
            </ConstructionStatusBadge>
          </div>
          <p className="text-sm text-muted-foreground">
            {t("rollingPlans.windowEnd", { end: windowEnd })}.{" "}
            {t("rollingPlans.threshold", { value: plan.thresholdPercent })}.
          </p>
        </div>
        {onEdit ? (
          <Button variant="outline" disabled={busy} onClick={onEdit} className="w-full sm:w-auto">
            {t("rollingPlans.edit")}
          </Button>
        ) : null}
      </div>
      <dl className="erp-surface grid grid-cols-2 gap-px overflow-hidden rounded-xl border bg-border/80 sm:grid-cols-4">
        <Figure label={t("rollingPlans.summary.tasks")} value={lines.length} />
        <Figure label={t("rollingPlans.late")} value={late} attention={late > 0} />
        <Figure label={t("rollingPlans.onTrack")} value={onTrack} />
        <Figure label={t("rollingPlans.noActual")} value={noData} />
      </dl>
      {missing.length > 0 && !plan.nextWeekPlanExists ? (
        <InlineWarning
          message={t("rollingPlans.needCauseNotice", {
            names: missing.map((x) => x.taskName).join(", "),
          })}
        />
      ) : null}
      <ul className="space-y-3">
        {lines.map((line) => (
          <PlanLineCard
            key={line.id}
            line={line}
            canEditCause={canManage && line.isLate && !plan.nextWeekPlanExists}
            cause={causes[line.id] ?? line.lateCause ?? ""}
            busy={busy}
            onCause={(value) => onCause(line.id, value)}
            onSaveCause={() => onSaveCause(line)}
          />
        ))}
      </ul>
    </section>
  );
}

function Figure({
  label,
  value,
  attention = false,
}: {
  label: string;
  value: number;
  attention?: boolean;
}) {
  return (
    <div className="bg-card px-4 py-3.5">
      <dt className="text-[11px] font-semibold text-muted-foreground">{label}</dt>
      <dd
        className={cn(
          "mt-1 font-mono text-2xl font-semibold tabular-nums text-foreground",
          attention && "text-destructive",
        )}
      >
        {groupNumber(value)}
      </dd>
    </div>
  );
}

function LineStatus({ line }: { line: RollingPlanLine }) {
  const { t } = useI18n();
  if (line.isCancelledTask)
    return (
      <ConstructionStatusBadge tone="muted">
        <Ban className="mr-1 h-3.5 w-3.5" aria-hidden />
        {t("rollingPlans.cancelledTask")}
      </ConstructionStatusBadge>
    );
  if (!line.hasActual || line.deviation === null)
    return (
      <ConstructionStatusBadge tone="muted">
        <CircleDashed className="mr-1 h-3.5 w-3.5" aria-hidden />
        {t("rollingPlans.noActual")}
      </ConstructionStatusBadge>
    );
  const value = t("rollingPlans.deviationValue", {
    value: line.deviation > 0 ? `+${line.deviation}` : String(line.deviation),
  });
  return line.isLate ? (
    <ConstructionStatusBadge tone="danger">
      <AlertTriangle className="mr-1 h-3.5 w-3.5" aria-hidden />
      {t("rollingPlans.late")}: {value}
    </ConstructionStatusBadge>
  ) : (
    <ConstructionStatusBadge tone="success">
      <CheckCircle2 className="mr-1 h-3.5 w-3.5" aria-hidden />
      {t("rollingPlans.onTrack")}: {value}
    </ConstructionStatusBadge>
  );
}

/** Actual progress as a bar, with a tick where each week is expected to end. The numbers repeat it in text. */
function ProgressTrack({ line }: { line: RollingPlanLine }) {
  const { t } = useI18n();
  const actual = line.hasActual ? line.actualPercent : null;
  return (
    <div
      role="img"
      aria-label={t("rollingPlans.progressLabel", {
        actual: actual ?? "–",
        week1: line.expectedWeek1Percent,
        week2: line.expectedWeek2Percent,
      })}
      className="relative h-2 rounded-full bg-muted"
    >
      {actual !== null ? (
        <div
          className={cn("h-full rounded-full", line.isLate ? "bg-danger" : "bg-foreground/70")}
          style={{ width: `${actual}%` }}
        />
      ) : null}
      <span
        className="absolute -top-1 h-4 w-0.5 -translate-x-1/2 bg-foreground"
        style={{ left: `${line.expectedWeek1Percent}%` }}
      />
      <span
        className="absolute -top-1 h-4 w-0.5 -translate-x-1/2 bg-foreground/35"
        style={{ left: `${line.expectedWeek2Percent}%` }}
      />
    </div>
  );
}

function Reading({
  label,
  value,
  mark,
}: {
  label: string;
  value: string;
  mark?: "strong" | "soft";
}) {
  return (
    <div className="flex items-center gap-1.5 text-sm">
      {mark ? (
        <span
          aria-hidden
          className={cn("h-3.5 w-0.5", mark === "strong" ? "bg-foreground" : "bg-foreground/35")}
        />
      ) : null}
      <dt className="text-muted-foreground">{label}</dt>
      <dd className="font-mono font-semibold tabular-nums text-foreground">{value}</dd>
    </div>
  );
}

function PlanLineCard({
  line,
  canEditCause,
  cause,
  busy,
  onCause,
  onSaveCause,
}: {
  line: RollingPlanLine;
  canEditCause: boolean;
  cause: string;
  busy: boolean;
  onCause: (value: string) => void;
  onSaveCause: () => void;
}) {
  const { t } = useI18n();
  const changed = cause.trim() !== "" && cause.trim() !== (line.lateCause ?? "");
  return (
    <li
      className={cn(
        "erp-surface erp-surface-interactive space-y-3 rounded-xl border bg-card p-4",
        line.isLate && "border-l-[3px] border-l-destructive",
      )}
      data-testid="rolling-plan-line"
    >
      <div className="flex flex-wrap items-start justify-between gap-x-3 gap-y-2">
        <div className="min-w-0">
          <p className="flex flex-wrap items-center gap-2 font-semibold text-foreground">
            {line.wbs ? (
              <span className="rounded border border-warning/30 bg-warning-soft px-1.5 py-0.5 font-mono text-[11px] font-semibold text-warning-strong">
                {line.wbs}
              </span>
            ) : null}
            <span>{line.taskName}</span>
          </p>
          <div className="mt-1.5">
            {line.responsibleName ? (
              <PersonChip name={line.responsibleName} size="xs" />
            ) : (
              <span className="text-xs text-muted-foreground">—</span>
            )}
          </div>
        </div>
        <LineStatus line={line} />
      </div>
      <ProgressTrack line={line} />
      <dl className="flex flex-wrap gap-x-5 gap-y-1">
        <Reading
          label={t("rollingPlans.short.actual")}
          value={line.hasActual && line.actualPercent !== null ? `${line.actualPercent}%` : "—"}
        />
        <Reading
          label={t("rollingPlans.short.week1")}
          value={`${line.expectedWeek1Percent}%`}
          mark="strong"
        />
        <Reading
          label={t("rollingPlans.short.week2")}
          value={`${line.expectedWeek2Percent}%`}
          mark="soft"
        />
      </dl>
      {line.obstacle ? (
        <p className="text-sm">
          <span className="text-muted-foreground">{t("rollingPlans.col.obstacle")}: </span>
          {line.obstacle}
        </p>
      ) : null}
      {line.isLate ? (
        <div className="space-y-2 border-t pt-3">
          {canEditCause ? (
            <>
              <Label htmlFor={`cause-${line.id}`}>{t("rollingPlans.col.lateCause")}</Label>
              <Textarea
                id={`cause-${line.id}`}
                value={cause}
                maxLength={1000}
                rows={2}
                placeholder={t("rollingPlans.causePlaceholder")}
                onChange={(event) => onCause(event.target.value)}
              />
              <Button
                size="sm"
                variant={changed ? "default" : "outline"}
                disabled={busy || !changed}
                onClick={onSaveCause}
              >
                {t("rollingPlans.saveCause")}
              </Button>
            </>
          ) : (
            <p className="text-sm">
              <span className="text-muted-foreground">{t("rollingPlans.col.lateCause")}: </span>
              {line.lateCause ?? t("rollingPlans.causeMissing")}
            </p>
          )}
        </div>
      ) : null}
      <LineHistory changes={line.changes} />
    </li>
  );
}

const PERCENT_FIELDS = new Set(["ExpectedWeek1Percent", "ExpectedWeek2Percent"]);

/** Every change to the expected % or the late cause after the first save, newest first (spec 005, FR-059). */
function LineHistory({ changes }: { changes: RollingPlanChange[] }) {
  const { t, lang } = useI18n();
  if (changes.length === 0) return null;
  const fieldLabel = (field: string) =>
    field === "ExpectedWeek1Percent"
      ? t("rollingPlans.history.ExpectedWeek1Percent")
      : field === "ExpectedWeek2Percent"
        ? t("rollingPlans.history.ExpectedWeek2Percent")
        : t("rollingPlans.history.LateCause");
  const show = (field: string, value: string | null) => {
    if (!value) return t("rollingPlans.history.empty");
    return PERCENT_FIELDS.has(field) ? `${value}%` : value;
  };
  return (
    <details className="border-t pt-3 text-sm">
      <summary className="cursor-pointer text-muted-foreground">
        {t("rollingPlans.history.title", { count: changes.length })}
      </summary>
      <ul className="mt-2 space-y-1.5">
        {changes.map((change) => (
          <li key={`${change.changedAt}-${change.field}`}>
            <span className="tabular-nums text-muted-foreground">
              {formatDateTime(change.changedAt, lang)}{" "}
            </span>
            {t("rollingPlans.history.entry", {
              who: change.changedByName ?? "—",
              field: fieldLabel(change.field),
              from: show(change.field, change.oldValue),
              to: show(change.field, change.newValue),
            })}
          </li>
        ))}
      </ul>
    </details>
  );
}

function PlanEditor({
  editor,
  busy,
  error,
  weekLabel,
  onChange,
  onRemove,
  onAdd,
  onSave,
  onCancel,
}: {
  editor: Editor;
  busy: boolean;
  error: string | null;
  weekLabel: string;
  onChange: (taskId: number, patch: Partial<LineDraft>) => void;
  onRemove: (taskId: number) => void;
  onAdd: (line: RollingPlanSuggestedLine) => void;
  onSave: () => void;
  onCancel: () => void;
}) {
  const { t } = useI18n();
  const addable = editor.suggestions.filter(
    (x) => !editor.lines.some((l) => l.taskId === x.taskId),
  );
  return (
    <section className="space-y-4" aria-label={t("rollingPlans.draftTitle")}>
      <div className="flex flex-wrap items-center gap-x-3 gap-y-1">
        <h3 className="text-lg font-semibold">
          {editor.planId === null ? t("rollingPlans.draftTitle") : t("rollingPlans.edit")}
        </h3>
        <span className="text-sm text-muted-foreground">{weekLabel}</span>
      </div>
      {editor.lines.length === 0 ? <PageEmpty message={t("rollingPlans.noLines")} /> : null}
      <ul className="space-y-3">
        {editor.lines.map((line) => (
          <li
            key={line.taskId}
            className="erp-surface min-w-0 space-y-3 rounded-xl border bg-card p-4 [overflow-wrap:anywhere]"
          >
            <div className="flex items-start justify-between gap-2">
              <div className="min-w-0">
                <p className="font-medium">
                  {line.wbs ? <span className="mr-2 text-muted-foreground">{line.wbs}</span> : null}
                  {line.taskName}
                </p>
                {line.carriedOver ? (
                  <p className="text-sm text-muted-foreground">{t("rollingPlans.carriedOver")}</p>
                ) : null}
              </div>
              {line.isLocked ? (
                <p className="max-w-48 text-right text-sm text-muted-foreground">
                  {t("rollingPlans.lineKept")}
                </p>
              ) : (
                <Button
                  type="button"
                  variant="ghost"
                  size="icon"
                  className="shrink-0"
                  aria-label={`${t("rollingPlans.removeLine")}: ${line.taskName}`}
                  onClick={() => onRemove(line.taskId)}
                >
                  <Trash2 className="h-4 w-4" aria-hidden />
                </Button>
              )}
            </div>
            <div className="grid grid-cols-2 gap-3 lg:grid-cols-4">
              <div className="col-span-2 min-w-0 space-y-1">
                <Label htmlFor={`rp-${line.taskId}`}>{t("rollingPlans.col.responsible")} *</Label>
                <Select
                  value={line.responsibleUserId}
                  onValueChange={(value) => onChange(line.taskId, { responsibleUserId: value })}
                >
                  <SelectTrigger
                    id={`rp-${line.taskId}`}
                    aria-required="true"
                    aria-label={t("rollingPlans.col.responsible")}
                  >
                    <SelectValue placeholder={t("rollingPlans.selectResponsible")} />
                  </SelectTrigger>
                  <SelectContent>
                    {editor.members.map((member) => (
                      <SelectItem key={member.userId} value={String(member.userId)}>
                        {member.name}
                      </SelectItem>
                    ))}
                  </SelectContent>
                </Select>
              </div>
              <PercentField
                id={`w1-${line.taskId}`}
                label={t("rollingPlans.short.week1")}
                value={line.week1}
                onChange={(value) => onChange(line.taskId, { week1: value })}
              />
              <PercentField
                id={`w2-${line.taskId}`}
                label={t("rollingPlans.short.week2")}
                value={line.week2}
                onChange={(value) => onChange(line.taskId, { week2: value })}
              />
              <div className="col-span-2 space-y-1 lg:col-span-4">
                <Label htmlFor={`ob-${line.taskId}`}>{t("rollingPlans.col.obstacle")}</Label>
                <Input
                  id={`ob-${line.taskId}`}
                  value={line.obstacle}
                  maxLength={1000}
                  placeholder={t("rollingPlans.obstaclePlaceholder")}
                  onChange={(event) => onChange(line.taskId, { obstacle: event.target.value })}
                />
              </div>
              {line.showCause ? (
                <div className="col-span-2 space-y-1 lg:col-span-4">
                  <Label htmlFor={`lc-${line.taskId}`}>{t("rollingPlans.col.lateCause")}</Label>
                  <Textarea
                    id={`lc-${line.taskId}`}
                    value={line.lateCause}
                    maxLength={1000}
                    rows={2}
                    placeholder={t("rollingPlans.causePlaceholder")}
                    onChange={(event) => onChange(line.taskId, { lateCause: event.target.value })}
                  />
                </div>
              ) : null}
            </div>
            <LineHistory changes={line.changes} />
          </li>
        ))}
      </ul>
      {addable.length > 0 ? (
        <div className="max-w-sm space-y-1">
          <Label htmlFor="rolling-plan-add-task">{t("rollingPlans.addTask")}</Label>
          <Select
            value=""
            onValueChange={(value) => {
              const line = addable.find((x) => String(x.taskId) === value);
              if (line) onAdd(line);
            }}
          >
            <SelectTrigger id="rolling-plan-add-task">
              <SelectValue placeholder={t("rollingPlans.chooseTask")} />
            </SelectTrigger>
            <SelectContent>
              {addable.map((line) => (
                <SelectItem key={line.taskId} value={String(line.taskId)}>
                  {line.wbs ? `${line.wbs} ` : ""}
                  {line.taskName}
                </SelectItem>
              ))}
            </SelectContent>
          </Select>
        </div>
      ) : null}
      {/* On a phone the save bar stays in thumb reach while the list scrolls. */}
      <div className="sticky bottom-0 z-10 -mx-4 space-y-2 border-t bg-background px-4 py-3 sm:static sm:mx-0 sm:border-0 sm:bg-transparent sm:p-0">
        {error ? <InlineWarning message={error} /> : null}
        <div className="flex flex-wrap gap-2 sm:justify-end">
          <Button
            type="button"
            variant="outline"
            disabled={busy}
            onClick={onCancel}
            className="flex-1 sm:flex-none"
          >
            {t("rollingPlans.cancelEdit")}
          </Button>
          <Button type="button" disabled={busy} onClick={onSave} className="flex-1 sm:flex-none">
            {t("rollingPlans.save")}
          </Button>
        </div>
      </div>
    </section>
  );
}

function PercentField({
  id,
  label,
  value,
  onChange,
}: {
  id: string;
  label: string;
  value: string;
  onChange: (value: string) => void;
}) {
  return (
    <div className="space-y-1">
      <Label htmlFor={id}>{label}</Label>
      <div className="relative">
        <Input
          id={id}
          type="number"
          inputMode="decimal"
          min={0}
          max={MAX_PERCENT}
          value={value}
          className="pr-9"
          onChange={(event) => onChange(event.target.value)}
        />
        <span
          aria-hidden
          className="pointer-events-none absolute inset-y-0 right-3 flex items-center text-sm text-muted-foreground"
        >
          %
        </span>
      </div>
    </div>
  );
}
