import { useCallback, useEffect, useRef, useState, type ReactNode } from "react";
import { Link, useSearchParams } from "react-router-dom";
import { ChevronLeft, ChevronRight, Inbox } from "lucide-react";
import AdminLayout from "@/components/layout/AdminLayout";
import { InlineWarning, PageEmpty, PageError, PageLoading } from "@/components/PageState";
import { ListTabs, PageHeader } from "@/components/admin/ListLayout";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { Progress } from "@/components/ui/progress";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import { Tabs, TabsContent, TabsTrigger } from "@/components/ui/tabs";
import { ScrollableTabsList } from "@/components/ui/scrollable-tabs-list";
import { useI18n } from "@/lib/i18n";
import { formatDate, todayIsoDate } from "@/lib/displaySettings";
import { extractApiError } from "@/lib/apiError";
import { cn } from "@/lib/utils";
import { IfcReleaseDialog } from "./design/IfcReleaseDetail";
import { statusToneClass } from "./construction/constructionStatus";
import { TaskPriorityBadge, TaskPriorityFilter } from "@/components/admin/TaskPriority";
import {
  priorityRank,
  TASK_PRIORITY_FILTERS,
  type TaskPriorityFilterValue,
} from "@/lib/taskPriority";
import {
  myWorkApi,
  type MyWorkItem,
  type MyWorkResponse,
  type PendingApprovalItem,
} from "@/services/admin/myWorkApi";
import MyWorkBoard from "./MyWorkBoard";
import { workPlace } from "./myWorkPlace";
import { groupNumber } from "@/lib/numberFormat";
import { taskStatusKey } from "@/pages/admin/work-packages/workPackageFormatting";
import { InfoTip } from "@/components/ui/info-tip";

type Period = "day" | "week" | "month" | "year";
type Relation = "all" | "Assigned" | "Created" | "Related";
type PageTab = "attention" | "approvals" | "plan" | "board";
type AttentionView = "all" | "overdue" | "today" | "dueSoon" | "priority";

const PAGE_TABS: readonly PageTab[] = ["attention", "approvals", "plan", "board"];
const RELATIONS: readonly Relation[] = ["all", "Assigned", "Created", "Related"];
const PERIODS: readonly Period[] = ["day", "week", "month", "year"];
const ATTENTION_VIEW_KEYS: readonly AttentionView[] = [
  "all",
  "overdue",
  "today",
  "dueSoon",
  "priority",
];

const iso = (date: Date) => date.toISOString().slice(0, 10);

/** The calendar day, ISO week (Monday first), month or year that contains `day`. */
function periodRange(period: Period, day: string): { from: string; to: string } {
  const date = new Date(`${day}T00:00:00Z`);
  const y = date.getUTCFullYear();
  const m = date.getUTCMonth();
  if (period === "year") return { from: `${y}-01-01`, to: `${y}-12-31` };
  if (period === "month")
    return { from: iso(new Date(Date.UTC(y, m, 1))), to: iso(new Date(Date.UTC(y, m + 1, 0))) };
  if (period === "week") {
    const monday = new Date(Date.UTC(y, m, date.getUTCDate() - ((date.getUTCDay() + 6) % 7)));
    const sunday = new Date(monday);
    sunday.setUTCDate(monday.getUTCDate() + 6);
    return { from: iso(monday), to: iso(sunday) };
  }
  return { from: day, to: day };
}

/** A day in the period `step` periods before or after the one that contains `day`. */
function shiftPeriod(period: Period, day: string, step: number): string {
  const date = new Date(`${day}T00:00:00Z`);
  if (period === "day") date.setUTCDate(date.getUTCDate() + step);
  else if (period === "week") date.setUTCDate(date.getUTCDate() + 7 * step);
  else if (period === "month") date.setUTCMonth(date.getUTCMonth() + step, 1);
  else date.setUTCFullYear(date.getUTCFullYear() + step, 0, 1);
  return iso(date);
}

function useMyWork(range?: { from: string; to: string }) {
  const { t } = useI18n();
  const [data, setData] = useState<MyWorkResponse | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [loading, setLoading] = useState(true);
  const from = range?.from;
  const to = range?.to;
  // Only the latest request may update the list; quick clicks on the period arrows
  // can bring an older reply back after a newer one.
  const latest = useRef(0);
  const load = useCallback(() => {
    const request = ++latest.current;
    const current = () => request === latest.current;
    setLoading(true);
    setError(null);
    myWorkApi
      .get(from && to ? { from, to } : {})
      .then((response) => current() && setData(response.data))
      .catch((err) => current() && setError(extractApiError(err, t("myWork.loadError"), t)))
      .finally(() => current() && setLoading(false));
  }, [from, to, t]);
  useEffect(load, [load]);
  return { data, error, loading, reload: load };
}

/** Records waiting for the caller's decision; the server applies each flow's own decide rule. */
function usePendingApprovals() {
  const { t } = useI18n();
  const [items, setItems] = useState<PendingApprovalItem[] | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [loading, setLoading] = useState(true);
  const latest = useRef(0);
  const load = useCallback(() => {
    const request = ++latest.current;
    const current = () => request === latest.current;
    setLoading(true);
    setError(null);
    myWorkApi
      .approvals()
      .then((response) => current() && setItems(response.data.items))
      .catch(
        (err) => current() && setError(extractApiError(err, t("myWork.approvals.loadError"), t)),
      )
      .finally(() => current() && setLoading(false));
  }, [t]);
  useEffect(load, [load]);
  return { data: items, error, loading, reload: load };
}

// Order of the groups on the tab: the person's own flows first, then construction and design.
const APPROVAL_SOURCE_ORDER = [
  "TaskConfirmation",
  "QuantityPlan",
  "OpportunityAssessment",
  "Quote",
  "ContractReview",
  "ContractAppendix",
  "TenderStage",
  "InputPriceOffer",
  "FinanceReview",
  "WorkPackageBoq",
  "BoqRevision",
  "MaterialRequest",
  "MaterialRequestSiteCheck",
  "ResourceRequestSiteCheck",
  "ResourceRequestApproval",
  "VariationOrderCheck",
  "VariationOrder",
  "ScheduleExtension",
  "PermitExemption",
  "QaQcSiteCheck",
  "QaQcCmReview",
  "CmSchedule",
  "ProjectSchedule",
  "DesignTask",
  "DesignReview",
  "IfcRelease",
  "ProjectClosure",
  "PaymentBatch",
  "EquipmentTransfer",
  "HrRequest",
];

const ROW_LINK =
  "flex flex-col gap-2 px-4 py-3 transition-colors hover:bg-muted/50 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-inset focus-visible:ring-ring sm:flex-row sm:items-start sm:justify-between sm:gap-6";

/** One bordered surface for a list; rows are separated by rules, not cards. */
function Panel({ children, className }: { children: ReactNode; className?: string }) {
  return (
    <div
      className={cn(
        "overflow-hidden rounded-xl border border-border/80 bg-card erp-surface",
        className,
      )}
    >
      {children}
    </div>
  );
}

/** Sources whose record opens in a dialog over the list; every other row opens its own page. */
const DIALOG_SOURCES = new Set(["IfcRelease"]);

function ApprovalRow({
  item,
  onOpenDialog,
}: {
  item: PendingApprovalItem;
  onOpenDialog: (item: PendingApprovalItem) => void;
}) {
  const { t, lang } = useI18n();
  const step = item.stepNameKey ? t(item.stepNameKey) : item.stepName;
  const content = (
    <>
      <div className="min-w-0 space-y-1 break-words">
        <p className="font-medium">{item.title}</p>
        <p className="text-sm text-muted-foreground">
          {[item.code, item.projectCode].filter(Boolean).join(" · ")}
          {item.submittedByName &&
            ` · ${t("myWork.approvals.submittedBy", { name: item.submittedByName })}`}
        </p>
        {item.onBehalfOfUserName && (
          <p className="text-sm font-medium">
            {t("delegation.onBehalfOf", { name: item.onBehalfOfUserName })}
          </p>
        )}
      </div>
      <div className="flex shrink-0 flex-wrap gap-x-3 gap-y-1 text-sm sm:block sm:space-y-1 sm:text-right">
        {step && <p>{t("myWork.approvals.step", { step })}</p>}
        {item.submittedAt && (
          <p className="text-muted-foreground">
            {t("myWork.approvals.since", { date: formatDate(item.submittedAt, lang) })}
          </p>
        )}
      </div>
    </>
  );
  return (
    <li>
      {DIALOG_SOURCES.has(item.source) ? (
        <button
          type="button"
          onClick={() => onOpenDialog(item)}
          className={cn(ROW_LINK, "w-full text-left")}
        >
          {content}
        </button>
      ) : (
        <Link to={item.linkUrl} className={ROW_LINK}>
          {content}
        </Link>
      )}
    </li>
  );
}

function PendingApprovalsPanel({
  items,
  onDecided,
}: {
  items: PendingApprovalItem[];
  onDecided: () => void;
}) {
  const [dialogItem, setDialogItem] = useState<PendingApprovalItem | null>(null);
  const { t } = useI18n();
  const groups = APPROVAL_SOURCE_ORDER.map((source) => ({
    source,
    items: items.filter((item) => item.source === source),
  })).filter((group) => group.items.length > 0);
  return (
    <div className="space-y-3">
      <p className="max-w-[75ch] text-sm text-muted-foreground">{t("myWork.approvals.help")}</p>
      <Panel className="divide-y">
        {groups.length === 0 ? (
          <div className="p-4">
            <PageEmpty message={t("myWork.approvals.empty")} />
          </div>
        ) : (
          groups.map((group) => (
            <section
              key={group.source}
              aria-labelledby={`my-work-approvals-${group.source}`}
              className="pt-4"
            >
              <h2 id={`my-work-approvals-${group.source}`} className="px-4 text-base font-semibold">
                {t(`myWork.approvals.source.${group.source}`)}{" "}
                <span className="font-normal tabular-nums text-muted-foreground">
                  ({groupNumber(group.items.length)})
                </span>
              </h2>
              <ul className="mt-1 divide-y">
                {group.items.map((item) => (
                  <ApprovalRow
                    key={`${item.source}-${item.id}`}
                    item={item}
                    onOpenDialog={setDialogItem}
                  />
                ))}
              </ul>
            </section>
          ))
        )}
      </Panel>
      <IfcReleaseDialog
        releaseId={dialogItem?.source === "IfcRelease" ? dialogItem.id : null}
        onClose={() => setDialogItem(null)}
        onChanged={onDecided}
      />
    </div>
  );
}

/** Where the task sits: its work package or design schedule, by code and name. */
function containerText(item: MyWorkItem, t: (key: string) => string) {
  const source = t(
    item.source === "WorkTask" ? "myWork.source.WorkTask" : "myWork.source.DesignTask",
  );
  return `${source}: ${workPlace(item, t)}`;
}

function WorkRow({ item, showReason }: { item: MyWorkItem; showReason: boolean }) {
  const { t, lang } = useI18n();
  const statusKey =
    item.source === "WorkTask"
      ? taskStatusKey(item.status)
      : `designProjects.schedule.status.${item.status}`;
  return (
    <li>
      <Link to={item.linkUrl} className={ROW_LINK}>
        <div className="min-w-0 space-y-1">
          <div className="flex flex-wrap items-center gap-x-2 gap-y-1">
            <span className="font-medium [overflow-wrap:anywhere]">{item.title}</span>
            {showReason && !item.isOverdue && item.isToday && (
              <span className={statusToneClass("info")}>{t("myWork.group.today")}</span>
            )}
            {showReason && !item.isOverdue && !item.isToday && item.isDueSoon && (
              <span className={statusToneClass("info")}>{t("myWork.group.dueSoon")}</span>
            )}
            <TaskPriorityBadge priority={item.priority} />
            {/* In the priority section for the critical path alone. */}
            {item.isPriority && priorityRank(item.priority) < priorityRank("High") && (
              <span className={statusToneClass("info")}>{t("myWork.criticalBadge")}</span>
            )}
            {item.relation === "Related" && (
              <span className={statusToneClass("muted")}>{t("myWork.relatedBadge")}</span>
            )}
          </div>
          <p className="text-sm text-muted-foreground [overflow-wrap:anywhere]">
            {containerText(item, t)} <span className="tabular-nums">· {item.code}</span>
          </p>
          {item.relation !== "Assigned" && (
            <p className="text-sm text-muted-foreground">
              {t("myWork.assignedTo", { name: item.assigneeName ?? "" })}
            </p>
          )}
        </div>
        <div className="flex shrink-0 flex-wrap items-center gap-x-3 gap-y-1 text-sm sm:block sm:w-44 sm:space-y-1 sm:text-right">
          {(item.plannedEnd || item.isOverdue) && (
            <p className="flex flex-wrap items-center gap-x-2 gap-y-1 tabular-nums sm:justify-end">
              {item.plannedEnd && (
                <span>
                  {t("myWork.due", {
                    date: formatDate(item.plannedEnd, lang, { timeZone: "UTC" }),
                  })}
                </span>
              )}
              {item.isOverdue && (
                <span className={statusToneClass("warning")}>
                  {t("myWork.overdueDays", { days: item.overdueDays ?? 0 })}
                </span>
              )}
            </p>
          )}
          <p className="tabular-nums text-muted-foreground">
            {t(statusKey)} · {item.progressPercent}%
          </p>
          {item.progressPercent > 0 && (
            <Progress
              value={item.progressPercent}
              className="h-1.5 w-full sm:ml-auto sm:w-32"
              aria-hidden
            />
          )}
        </div>
      </Link>
    </li>
  );
}

/** Late work, today's, due soon, then priority work; the higher level first within each. */
function urgency(item: MyWorkItem) {
  if (item.isOverdue) return 0;
  if (item.isToday) return 1;
  if (item.isDueSoon) return 2;
  if (item.isPriority) return 3;
  return 4;
}

function byUrgency(a: MyWorkItem, b: MyWorkItem) {
  return (
    urgency(a) - urgency(b) ||
    priorityRank(b.priority) - priorityRank(a.priority) ||
    (b.overdueDays ?? 0) - (a.overdueDays ?? 0) ||
    (a.plannedEnd ?? "9999").localeCompare(b.plannedEnd ?? "9999")
  );
}

const ATTENTION_VIEWS: Record<AttentionView, (item: MyWorkItem) => boolean> = {
  all: () => true,
  overdue: (item) => item.isOverdue,
  today: (item) => item.isToday,
  dueSoon: (item) => item.isDueSoon,
  priority: (item) => item.isPriority,
};

const ATTENTION_LABELS: Record<AttentionView, string> = {
  all: "myWork.attention.all",
  overdue: "myWork.group.overdue",
  today: "myWork.group.today",
  dueSoon: "myWork.group.dueSoon",
  priority: "myWork.group.priority",
};

/** The filter row at the top of a list panel. */
function Toolbar({ children }: { children: ReactNode }) {
  return <div className="flex flex-wrap items-center gap-x-4 gap-y-3 border-b p-3">{children}</div>;
}

function AttentionList({
  items,
  dueSoonDays,
  toolbar,
  emptyText,
  view,
  onView,
}: {
  items: MyWorkItem[];
  dueSoonDays: number;
  toolbar: ReactNode;
  emptyText: string;
  view: AttentionView;
  onView: (view: AttentionView) => void;
}) {
  const { t } = useI18n();
  const views = (Object.keys(ATTENTION_VIEWS) as AttentionView[]).map((value) => ({
    value,
    label: t(ATTENTION_LABELS[value]),
    count: items.filter(ATTENTION_VIEWS[value]).length,
    urgent: value === "overdue",
  }));
  // A view that empties after the filter changes falls back to "All", and stays there.
  const active = views.find((option) => option.value === view && option.count > 0) ? view : "all";
  useEffect(() => {
    if (view !== active) onView(active);
  }, [view, active, onView]);
  const shown = items.filter(ATTENTION_VIEWS[active]).sort(byUrgency);
  const help: Record<AttentionView, string> = {
    all: t("myWork.group.openHelp"),
    overdue: t("myWork.group.overdueHelp"),
    today: t("myWork.group.todayHelp"),
    dueSoon: t("myWork.group.dueSoonHelp", { days: dueSoonDays }),
    priority: t("myWork.group.priorityLevelHelp"),
  };

  return (
    <div className="space-y-3">
      {items.length > 0 && (
        <ListTabs<AttentionView>
          label={t("myWork.attention.views")}
          tabs={views.filter((option) => option.value === "all" || option.count > 0)}
          value={active}
          onChange={onView}
        />
      )}
      <Panel>
        <Toolbar>
          {toolbar}
          {items.length > 0 && (
            <p className="min-w-0 flex-1 basis-64 text-sm text-muted-foreground lg:text-right">
              {help[active]}
            </p>
          )}
        </Toolbar>
        {items.length === 0 ? (
          <div className="p-4">
            <PageEmpty message={emptyText} />
          </div>
        ) : (
          <>
            <ul className="divide-y">
              {shown.map((item) => (
                <WorkRow
                  key={`${item.source}-${item.id}`}
                  item={item}
                  showReason={active === "all"}
                />
              ))}
            </ul>
          </>
        )}
      </Panel>
    </div>
  );
}

function RelationSelect({
  value,
  onChange,
}: {
  value: Relation;
  onChange: (value: Relation) => void;
}) {
  const { t } = useI18n();
  return (
    <div className="flex items-center gap-2">
      <Label htmlFor="my-work-relation" className="shrink-0">
        {t("myWork.relation.label")}
      </Label>
      <Select value={value} onValueChange={(next) => onChange(next as Relation)}>
        <SelectTrigger id="my-work-relation" className="w-full sm:w-60">
          <SelectValue />
        </SelectTrigger>
        <SelectContent>
          <SelectItem value="all">{t("myWork.relation.all")}</SelectItem>
          <SelectItem value="Assigned">{t("myWork.relation.Assigned")}</SelectItem>
          <SelectItem value="Created">{t("myWork.relation.Created")}</SelectItem>
          <SelectItem value="Related">{t("myWork.relation.Related")}</SelectItem>
        </SelectContent>
      </Select>
    </div>
  );
}

function PeriodControls({
  idPrefix,
  period,
  day,
  onPeriod,
  onDay,
}: {
  idPrefix: string;
  period: Period;
  day: string;
  onPeriod: (period: Period) => void;
  onDay: (day: string) => void;
}) {
  const { t, lang } = useI18n();
  const range = periodRange(period, day);
  const today = todayIsoDate();
  const show = (value: string) => formatDate(value, lang, { timeZone: "UTC" });
  const shown =
    range.from === range.to ? show(range.from) : `${show(range.from)} – ${show(range.to)}`;
  return (
    <div className="flex flex-wrap items-center gap-3">
      <div className="flex items-center gap-2">
        <Label htmlFor={`${idPrefix}-period`} className="shrink-0">
          {t("myWork.plan.period")}
        </Label>
        <Select value={period} onValueChange={(value) => onPeriod(value as Period)}>
          <SelectTrigger id={`${idPrefix}-period`} className="w-28">
            <SelectValue />
          </SelectTrigger>
          <SelectContent>
            {(["day", "week", "month", "year"] as const).map((value) => (
              <SelectItem key={value} value={value}>
                {t(`myWork.plan.${value}`)}
              </SelectItem>
            ))}
          </SelectContent>
        </Select>
      </div>
      <div role="group" aria-label={t("myWork.plan.range")} className="flex items-center gap-1">
        <Button
          type="button"
          variant="outline"
          size="icon"
          aria-label={t("myWork.plan.previous")}
          onClick={() => onDay(shiftPeriod(period, day, -1))}
        >
          <ChevronLeft className="h-4 w-4" aria-hidden="true" />
        </Button>
        <p
          aria-live="polite"
          className="flex h-10 min-w-44 items-center justify-center rounded-md border bg-card px-3 text-sm font-medium tabular-nums"
        >
          {shown}
        </p>
        <Button
          type="button"
          variant="outline"
          size="icon"
          aria-label={t("myWork.plan.next")}
          onClick={() => onDay(shiftPeriod(period, day, 1))}
        >
          <ChevronRight className="h-4 w-4" aria-hidden="true" />
        </Button>
      </div>
      {(today < range.from || today > range.to) && (
        <Button type="button" variant="ghost" onClick={() => onDay(today)}>
          {t("myWork.plan.current")}
        </Button>
      )}
      <div className="flex items-center gap-2">
        <Label htmlFor={`${idPrefix}-day`} className="shrink-0">
          {t("myWork.plan.goTo")}
        </Label>
        <Input
          id={`${idPrefix}-day`}
          type="date"
          className="w-40"
          value={day}
          onChange={(event) => event.target.value && onDay(event.target.value)}
        />
      </div>
    </div>
  );
}

function LoadState({
  loading,
  error,
  reload,
}: {
  loading: boolean;
  error: string | null;
  reload: () => void;
}) {
  const { t } = useI18n();
  if (loading) return <PageLoading label={t("myWork.loading")} />;
  return <PageError message={error ?? t("myWork.loadError")} onRetry={reload} />;
}

/** One text run, so the tab's accessible name reads "Label (3)". */
function tabLabel(label: string, count?: number) {
  return count === undefined ? label : `${label} (${groupNumber(count)})`;
}

export default function MyWork() {
  const { t } = useI18n();
  // Tab, filter, quick view and periods live in the address, so Back from a task
  // returns to the same view.
  const [searchParams, setSearchParams] = useSearchParams();
  const today = todayIsoDate();
  const param = <T extends string>(key: string, allowed: readonly T[], fallback: T): T =>
    allowed.find((value) => value === searchParams.get(key)) ?? fallback;
  const dayParam = (key: string) => {
    const value = searchParams.get(key) ?? "";
    return /^\d{4}-\d{2}-\d{2}$/.test(value) && !Number.isNaN(Date.parse(value)) ? value : today;
  };
  const setParam = useCallback(
    (key: string, value: string, fallback: string) =>
      setSearchParams(
        (params) => {
          if (value === fallback) params.delete(key);
          else params.set(key, value);
          return params;
        },
        { replace: true },
      ),
    [setSearchParams],
  );
  const tab = param<PageTab>("tab", PAGE_TABS, "attention");
  const setTab = (next: PageTab) => setParam("tab", next, "attention");
  const relation = param<Relation>("show", RELATIONS, "all");
  const setRelation = (next: Relation) => setParam("show", next, "all");
  const priority = param<TaskPriorityFilterValue>("priority", TASK_PRIORITY_FILTERS, "all");
  const setPriority = (next: TaskPriorityFilterValue) => setParam("priority", next, "all");
  const view = param<AttentionView>("view", ATTENTION_VIEW_KEYS, "all");
  const setView = useCallback((next: AttentionView) => setParam("view", next, "all"), [setParam]);
  const period = param<Period>("period", PERIODS, "week");
  const setPeriod = (next: Period) => setParam("period", next, "week");
  const day = dayParam("day");
  const setDay = (next: string) => setParam("day", next, today);
  const boardPeriod = param<Period>("boardPeriod", PERIODS, "month");
  const setBoardPeriod = (next: Period) => setParam("boardPeriod", next, "month");
  const boardDay = dayParam("boardDay");
  const setBoardDay = (next: string) => setParam("boardDay", next, today);
  const attention = useMyWork();
  const plan = useMyWork(periodRange(period, day));
  const board = useMyWork(periodRange(boardPeriod, boardDay));
  const approvals = usePendingApprovals();
  const pick = (items: MyWorkItem[] = []) =>
    items.filter(
      (item) =>
        (relation === "all" || item.relation === relation) &&
        (priority === "all" || item.priority === priority),
    );
  const filters = (
    <>
      <RelationSelect value={relation} onChange={setRelation} />
      <TaskPriorityFilter id="my-work-priority" value={priority} onChange={setPriority} />
    </>
  );
  const open = pick(attention.data?.items);
  const waiting = approvals.data?.length ?? 0;
  const planItems = pick(plan.data?.items).sort((a, b) =>
    (a.plannedEnd ?? "9999").localeCompare(b.plannedEnd ?? "9999"),
  );

  return (
    <AdminLayout>
      <div className="space-y-5">
        <PageHeader
          title={t("myWork.title")}
          description={t("myWork.intro")}
          actions={
            <>
              <Button asChild variant="outline">
                <Link to="/admin/approval-delegations">{t("delegation.open")}</Link>
              </Button>
              <Button asChild>
                <Link to="/admin/daily-reports">{t("myWork.openDailyReport")}</Link>
              </Button>
            </>
          }
        />

        <Tabs value={tab} onValueChange={(value) => setTab(value as PageTab)}>
          <ScrollableTabsList previousLabel={t("common.prev")} nextLabel={t("common.next")}>
            <TabsTrigger value="attention">
              {tabLabel(t("myWork.tab.attention"), attention.data ? open.length : undefined)}
            </TabsTrigger>
            <TabsTrigger value="approvals">
              {tabLabel(t("myWork.tab.approvals"), approvals.data ? waiting : undefined)}
            </TabsTrigger>
            <TabsTrigger value="plan">{t("myWork.tab.plan")}</TabsTrigger>
            <TabsTrigger value="board">{t("myWork.tab.board")}</TabsTrigger>
          </ScrollableTabsList>

          <TabsContent value="attention" className="mt-4 space-y-4">
            {waiting > 0 && (
              <div className="flex flex-col gap-3 rounded-lg bg-warning-soft px-4 py-3 sm:flex-row sm:items-center sm:justify-between">
                <p className="flex items-start gap-2 text-sm font-medium text-warning-strong">
                  <Inbox className="mt-0.5 h-4 w-4 shrink-0" aria-hidden="true" />
                  {t("myWork.attention.approvalsWaiting", { count: waiting })}
                </p>
                <Button
                  type="button"
                  variant="outline"
                  size="sm"
                  className="self-start sm:self-auto"
                  onClick={() => setTab("approvals")}
                >
                  {t("myWork.attention.openApprovals")}
                </Button>
              </div>
            )}
            {!attention.data || attention.error ? (
              <LoadState {...attention} />
            ) : (
              <AttentionList
                items={open}
                dueSoonDays={attention.data.dueSoonDays}
                toolbar={filters}
                emptyText={t(
                  relation === "all" && priority === "all"
                    ? "myWork.attention.empty"
                    : "myWork.sectionEmpty",
                )}
                view={view}
                onView={setView}
              />
            )}
          </TabsContent>

          <TabsContent value="approvals" className="mt-4">
            {!approvals.data ? (
              <LoadState {...approvals} />
            ) : (
              <PendingApprovalsPanel items={approvals.data} onDecided={approvals.reload} />
            )}
          </TabsContent>

          <TabsContent value="plan" className="mt-4">
            <Panel>
              <Toolbar>
                {filters}
                <PeriodControls
                  idPrefix="my-work"
                  period={period}
                  day={day}
                  onPeriod={setPeriod}
                  onDay={setDay}
                />
              </Toolbar>
              {!plan.data || plan.loading || plan.error ? (
                <div className="px-4">
                  <LoadState {...plan} />
                </div>
              ) : (
                <>
                  <div className="px-4 pt-3">
                    <h2 className="text-base font-semibold flex items-center gap-2">
                      {t("myWork.plan.title")}{" "}
                      <span className="font-normal tabular-nums text-muted-foreground">
                        ({groupNumber(planItems.length)})
                      </span>
                      <InfoTip>{t("myWork.plan.help")}</InfoTip>
                    </h2>
                  </div>
                  {planItems.length === 0 ? (
                    <div className="p-4">
                      <PageEmpty message={t("myWork.sectionEmpty")} />
                    </div>
                  ) : (
                    <ul className="mt-2 divide-y">
                      {planItems.map((item) => (
                        <WorkRow key={`${item.source}-${item.id}`} item={item} showReason={false} />
                      ))}
                    </ul>
                  )}
                </>
              )}
            </Panel>
          </TabsContent>

          <TabsContent value="board" className="mt-4">
            <Panel>
              <Toolbar>
                {filters}
                <PeriodControls
                  idPrefix="my-work-board"
                  period={boardPeriod}
                  day={boardDay}
                  onPeriod={setBoardPeriod}
                  onDay={setBoardDay}
                />
              </Toolbar>
              <div className="space-y-3 p-3">
                {!board.data ? (
                  <LoadState {...board} />
                ) : (
                  <>
                    {board.error && <InlineWarning message={board.error} onRetry={board.reload} />}
                    <MyWorkBoard
                      items={pick(board.data.items)}
                      loading={board.loading}
                      locked={board.loading || !!board.error}
                      onChanged={() => {
                        board.reload();
                        attention.reload();
                        plan.reload();
                        approvals.reload();
                      }}
                    />
                  </>
                )}
              </div>
            </Panel>
          </TabsContent>
        </Tabs>
      </div>
    </AdminLayout>
  );
}
