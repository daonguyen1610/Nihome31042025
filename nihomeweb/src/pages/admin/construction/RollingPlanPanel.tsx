import { useCallback, useEffect, useRef, useState } from "react";
import { AlertTriangle, CheckCircle2, Plus, Trash2 } from "lucide-react";
import { Badge } from "@/components/ui/badge";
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
import { PageEmpty, PageError, PageLoading } from "@/components/PageState";
import { useToast } from "@/hooks/use-toast";
import { usePermissions } from "@/hooks/usePermissions";
import { useUiError } from "@/hooks/useUiError";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { formatDate, todayIsoDate } from "@/lib/displaySettings";
import { useI18n } from "@/lib/i18n";
import { randomId } from "@/lib/randomId";
import { cn } from "@/lib/utils";
import {
  rollingPlansApi,
  type RollingPlan,
  type RollingPlanLine,
  type RollingPlanLineInput,
  type RollingPlanMember,
  type RollingPlanSuggestedLine,
  type RollingPlanSummary,
} from "@/services/rollingPlansApi";

const MAX_PERCENT = 100;
const WEEK_DAYS = 7;

/** The Monday of the week that holds an ISO date: plans start on Monday. */
function mondayOf(iso: string): string {
  const day = new Date(`${iso}T00:00:00Z`);
  return addDays(iso, -((day.getUTCDay() + 6) % WEEK_DAYS));
}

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
});

const isPercent = (value: string) =>
  value.trim() !== "" && Number(value) >= 0 && Number(value) <= MAX_PERCENT;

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

  const load = useCallback(
    async (select?: number) => {
      setLoading(true);
      setError(null);
      try {
        const { data } = await rollingPlansApi.list(projectId);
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
    [projectId, uiError, open],
  );
  useEffect(() => {
    void load();
  }, [load]);

  async function startNew() {
    setActionError(null);
    setBusy(true);
    try {
      const { data } = await rollingPlansApi.prefill(projectId, mondayOf(todayIsoDate()));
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

  const changeLine = (taskId: number, patch: Partial<LineDraft>) =>
    setEditor(
      (current) =>
        current && {
          ...current,
          lines: current.lines.map((x) => (x.taskId === taskId ? { ...x, ...patch } : x)),
        },
    );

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

  return (
    <div className="space-y-4" data-testid="rolling-plans">
      <div className="flex flex-col gap-3 sm:flex-row sm:items-start sm:justify-between">
        <p className="max-w-2xl text-sm text-muted-foreground">{t("rollingPlans.description")}</p>
        {canManage && !editor && !currentWeekPlanned ? (
          <Button onClick={() => void startNew()} disabled={busy} className="sm:shrink-0">
            <Plus className="mr-2 h-4 w-4" />
            {t("rollingPlans.create")}
          </Button>
        ) : null}
      </div>
      {!canManage ? (
        <p className="text-sm text-muted-foreground">{t("rollingPlans.noPermission")}</p>
      ) : null}
      {actionError ? (
        <p role="alert" className="text-sm text-danger-strong">
          {actionError}
        </p>
      ) : null}
      {editor ? (
        <PlanEditor
          editor={editor}
          busy={busy}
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
      ) : summaries.length === 0 ? (
        <PageEmpty message={t("rollingPlans.empty")} />
      ) : (
        <>
          <div
            className="flex gap-2 overflow-x-auto pb-1"
            role="group"
            aria-label={t("rollingPlans.weekPicker")}
          >
            {summaries.map((item) => (
              <Button
                key={item.id}
                type="button"
                variant={plan?.id === item.id ? "secondary" : "outline"}
                size="sm"
                aria-pressed={plan?.id === item.id}
                className="h-auto shrink-0 flex-col items-start gap-0.5 py-2 text-left"
                onClick={() => void open(item.id)}
              >
                <span>{weekLabel(item.weekStart)}</span>
                <span className="text-xs font-normal opacity-80">
                  {t(item.isClosed ? "rollingPlans.status.closed" : "rollingPlans.status.open")}
                  {item.lateLineCount > 0
                    ? ` · ${t("rollingPlans.lateCount", { count: item.lateLineCount })}`
                    : ""}
                </span>
              </Button>
            ))}
          </div>
          {plan ? (
            <section className="space-y-3" aria-label={weekLabel(plan.weekStart)}>
              <div className="flex flex-wrap items-center gap-2">
                <h3 className="text-base font-semibold">{weekLabel(plan.weekStart)}</h3>
                <Badge variant="outline">
                  {t(plan.isClosed ? "rollingPlans.status.closed" : "rollingPlans.status.open")}
                </Badge>
                <span className="text-xs text-muted-foreground">
                  {t("rollingPlans.windowEnd", { end: date(plan.windowEnd) })}
                  {" · "}
                  {t("rollingPlans.threshold", { value: plan.thresholdPercent })}
                </span>
                {canManage && !plan.isClosed ? (
                  <Button
                    size="sm"
                    variant="outline"
                    className="ml-auto"
                    disabled={busy}
                    onClick={() => void startEdit(plan)}
                  >
                    {t("rollingPlans.edit")}
                  </Button>
                ) : null}
              </div>
              {plan.lines.some((x) => x.isLate) ? (
                <p className="text-sm text-muted-foreground">{t("rollingPlans.lateCauseHint")}</p>
              ) : null}
              <ul className="space-y-3">
                {plan.lines.map((line) => (
                  <PlanLineCard
                    key={line.id}
                    line={line}
                    canEditCause={canManage && line.isLate && !plan.nextWeekPlanExists}
                    cause={causes[line.id] ?? line.lateCause ?? ""}
                    busy={busy}
                    onCause={(value) => setCauses((current) => ({ ...current, [line.id]: value }))}
                    onSaveCause={() => void saveCause(plan, line)}
                  />
                ))}
              </ul>
            </section>
          ) : null}
        </>
      )}
    </div>
  );
}

function Deviation({ line }: { line: RollingPlanLine }) {
  const { t } = useI18n();
  if (line.isCancelledTask)
    return <span className="text-sm text-muted-foreground">{t("rollingPlans.cancelledTask")}</span>;
  if (!line.hasActual || line.deviation === null)
    return <span className="text-sm text-muted-foreground">{t("rollingPlans.noActual")}</span>;
  const value = t("rollingPlans.deviationValue", {
    value: line.deviation > 0 ? `+${line.deviation}` : String(line.deviation),
  });
  return line.isLate ? (
    <span className="inline-flex items-center gap-1 text-sm font-semibold text-danger-strong">
      <AlertTriangle className="h-4 w-4" aria-hidden />
      {t("rollingPlans.late")}: {value}
    </span>
  ) : (
    <span className="inline-flex items-center gap-1 text-sm text-success-strong">
      <CheckCircle2 className="h-4 w-4" aria-hidden />
      {t("rollingPlans.onTrack")}: {value}
    </span>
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
  return (
    <li className="space-y-3 rounded-lg border p-3" data-testid="rolling-plan-line">
      <div>
        <p className="font-medium">
          {line.wbs ? <span className="mr-2 text-muted-foreground">{line.wbs}</span> : null}
          {line.taskName}
        </p>
        <p className="text-xs text-muted-foreground">{line.responsibleName ?? "—"}</p>
      </div>
      <dl className="grid grid-cols-2 gap-3 text-sm sm:grid-cols-4">
        <Fact label={t("rollingPlans.col.week1")} value={`${line.expectedWeek1Percent}%`} />
        <Fact label={t("rollingPlans.col.week2")} value={`${line.expectedWeek2Percent}%`} />
        <Fact
          label={t("rollingPlans.col.actual")}
          value={line.hasActual && line.actualPercent !== null ? `${line.actualPercent}%` : "—"}
        />
        <div>
          <dt className="text-xs text-muted-foreground">{t("rollingPlans.col.deviation")}</dt>
          <dd>
            <Deviation line={line} />
          </dd>
        </div>
      </dl>
      {line.obstacle ? (
        <p className="text-sm">
          <span className="text-xs text-muted-foreground">{t("rollingPlans.col.obstacle")}: </span>
          {line.obstacle}
        </p>
      ) : null}
      {canEditCause ? (
        <div className="space-y-2">
          <Label htmlFor={`cause-${line.id}`}>{t("rollingPlans.col.lateCause")}</Label>
          <Textarea
            id={`cause-${line.id}`}
            value={cause}
            maxLength={1000}
            rows={2}
            placeholder={t("rollingPlans.causePlaceholder")}
            onChange={(event) => onCause(event.target.value)}
          />
          <Button size="sm" disabled={busy || !cause.trim()} onClick={onSaveCause}>
            {t("rollingPlans.saveCause")}
          </Button>
        </div>
      ) : line.lateCause ? (
        <p className="text-sm">
          <span className="text-xs text-muted-foreground">{t("rollingPlans.col.lateCause")}: </span>
          {line.lateCause}
        </p>
      ) : null}
    </li>
  );
}

function Fact({ label, value }: { label: string; value: string }) {
  return (
    <div>
      <dt className="text-xs text-muted-foreground">{label}</dt>
      <dd className="font-medium">{value}</dd>
    </div>
  );
}

function PlanEditor({
  editor,
  busy,
  weekLabel,
  onChange,
  onRemove,
  onAdd,
  onSave,
  onCancel,
}: {
  editor: Editor;
  busy: boolean;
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
    <section className="space-y-3" aria-label={t("rollingPlans.draftTitle")}>
      <h3 className="text-base font-semibold">
        {editor.planId === null ? t("rollingPlans.draftTitle") : weekLabel}
        {editor.planId === null ? <span className="ml-2 font-normal">{weekLabel}</span> : null}
      </h3>
      {editor.lines.length === 0 ? <PageEmpty message={t("rollingPlans.noLines")} /> : null}
      <ul className="space-y-3">
        {editor.lines.map((line) => (
          <li key={line.taskId} className="space-y-3 rounded-lg border p-3">
            <div className="flex items-start justify-between gap-2">
              <p className="font-medium">
                {line.wbs ? <span className="mr-2 text-muted-foreground">{line.wbs}</span> : null}
                {line.taskName}
                {line.carriedOver ? (
                  <Badge variant="outline" className="ml-2">
                    {t("rollingPlans.carriedOver")}
                  </Badge>
                ) : null}
              </p>
              <Button
                type="button"
                variant="ghost"
                size="sm"
                aria-label={`${t("rollingPlans.removeLine")}: ${line.taskName}`}
                onClick={() => onRemove(line.taskId)}
              >
                <Trash2 className="h-4 w-4" aria-hidden />
              </Button>
            </div>
            <div className="grid grid-cols-1 gap-3 sm:grid-cols-2 lg:grid-cols-4">
              <div className="space-y-1">
                <Label htmlFor={`rp-${line.taskId}`}>{t("rollingPlans.col.responsible")}</Label>
                <Select
                  value={line.responsibleUserId}
                  onValueChange={(value) => onChange(line.taskId, { responsibleUserId: value })}
                >
                  <SelectTrigger id={`rp-${line.taskId}`}>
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
                label={t("rollingPlans.col.week1")}
                value={line.week1}
                onChange={(value) => onChange(line.taskId, { week1: value })}
              />
              <PercentField
                id={`w2-${line.taskId}`}
                label={t("rollingPlans.col.week2")}
                value={line.week2}
                onChange={(value) => onChange(line.taskId, { week2: value })}
              />
              <div className="space-y-1">
                <Label htmlFor={`ob-${line.taskId}`}>{t("rollingPlans.col.obstacle")}</Label>
                <Input
                  id={`ob-${line.taskId}`}
                  value={line.obstacle}
                  maxLength={1000}
                  placeholder={t("rollingPlans.obstaclePlaceholder")}
                  onChange={(event) => onChange(line.taskId, { obstacle: event.target.value })}
                />
              </div>
            </div>
            {line.showCause ? (
              <div className="space-y-1">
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
      <div className={cn("flex flex-col-reverse gap-2 sm:flex-row sm:justify-end")}>
        <Button type="button" variant="outline" disabled={busy} onClick={onCancel}>
          {t("rollingPlans.cancelEdit")}
        </Button>
        <Button type="button" disabled={busy} onClick={onSave}>
          {t("rollingPlans.save")}
        </Button>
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
      <Input
        id={id}
        type="number"
        inputMode="numeric"
        min={0}
        max={MAX_PERCENT}
        value={value}
        onChange={(event) => onChange(event.target.value)}
      />
    </div>
  );
}
