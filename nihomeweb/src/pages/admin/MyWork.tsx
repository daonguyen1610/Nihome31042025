import { useCallback, useEffect, useRef, useState, type ReactNode } from "react";
import { Link, Navigate, useSearchParams, type To } from "react-router-dom";
import { ChevronLeft, ChevronRight, Plus } from "lucide-react";
import AdminLayout from "@/components/layout/AdminLayout";
import { InlineWarning, PageEmpty, PageError, PageLoading } from "@/components/PageState";
import { ApprovalRow, ROW_LINK } from "@/components/admin/approvals/PendingApprovals";
import { usePendingApprovals } from "@/components/admin/approvals/usePendingApprovals";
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
import { DailyReportsBody } from "./DailyReports";
import { PersonalTaskDialog } from "@/components/admin/mywork/PersonalTaskDialog";
import { usePermissions } from "@/hooks/usePermissions";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { myWorkStatusKey, workPlace } from "./myWorkPlace";
import { groupNumber } from "@/lib/numberFormat";
import { InfoTip } from "@/components/ui/info-tip";

type Period = "day" | "week" | "month" | "year";
type Relation = "all" | "Assigned" | "Created" | "Related";
type PageTab = "overview" | "manage";
type Section = "plan" | "assign" | "report";
type Layout = "list" | "board";
type AttentionView = "all" | "overdue" | "today" | "dueSoon" | "early" | "priority";

const PAGE_TABS: readonly PageTab[] = ["overview", "manage"];
const SECTIONS: readonly Section[] = ["plan", "assign", "report"];
const LAYOUTS: readonly Layout[] = ["list", "board"];
/** Addresses of the tabs this page had before, kept working for links already sent. */
const OLD_TABS: Record<string, Record<string, string>> = {
  attention: { tab: "overview" },
  approvals: { tab: "overview" },
  plan: { tab: "manage", section: "plan" },
  board: { tab: "manage", section: "plan", layout: "board" },
};
const RELATIONS: readonly Relation[] = ["all", "Assigned", "Created", "Related"];
const PERIODS: readonly Period[] = ["day", "week", "month", "year"];
const ATTENTION_VIEW_KEYS: readonly AttentionView[] = [
  "all",
  "overdue",
  "today",
  "dueSoon",
  "early",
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

// Order of the groups on the tab: the person's own flows first, then construction and design.
const APPROVAL_SOURCE_ORDER = [
  "TaskConfirmation",
  "QuantityPlan",
  "QsBatch",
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
  "RfqSelection",
  "ResourceRequestSiteCheck",
  "ResourceRequestApproval",
  "VariationOrderCheck",
  "VariationOrder",
  "ScheduleExtension",
  "PermitExemption",
  "QaQcSiteCheck",
  "QaQcCmReview",
  "HseFine",
  "CmSchedule",
  "CmPreparationChange",
  "ProjectSchedule",
  "DesignTask",
  "DesignReview",
  "IfcRelease",
  "ProjectClosure",
  "PaymentBatch",
  "EquipmentTransfer",
  "HrRequest",
];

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
              <h3 id={`my-work-approvals-${group.source}`} className="px-4 text-base font-semibold">
                {t(`myWork.approvals.source.${group.source}`)}{" "}
                <span className="font-normal tabular-nums text-muted-foreground">
                  ({groupNumber(group.items.length)})
                </span>
              </h3>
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

function containerText(item: MyWorkItem, t: (key: string) => string) {
  const source = t(`myWork.source.${item.source}`);
  return `${source}: ${workPlace(item, t)}`;
}

function WorkRow({ item, showReason, to }: { item: MyWorkItem; showReason: boolean; to: To }) {
  const { t, lang } = useI18n();
  return (
    <li>
      <Link to={to} className={ROW_LINK}>
        <div className="min-w-0 space-y-1">
          <div className="flex flex-wrap items-center gap-x-2 gap-y-1">
            <span className="font-medium [overflow-wrap:anywhere]">{item.title}</span>
            {showReason && !item.isOverdue && item.isDueToday && (
              <span className={statusToneClass("info")}>{t("myWork.group.today")}</span>
            )}
            {showReason && !item.isOverdue && !item.isDueToday && item.isDueSoon && (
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
                <span className={statusToneClass("late")}>
                  {t("myWork.overdueDays", { days: item.overdueDays ?? 0 })}
                </span>
              )}
            </p>
          )}
          <p className="tabular-nums text-muted-foreground">
            {t(myWorkStatusKey(item))} · {item.progressPercent}%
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
  if (item.isDueToday) return 1;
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
  today: (item) => item.isDueToday,
  dueSoon: (item) => item.isDueSoon,
  early: (item) => item.isEarly,
  priority: (item) => item.isPriority,
};

const ATTENTION_LABELS: Record<AttentionView, string> = {
  all: "myWork.attention.all",
  overdue: "myWork.group.overdue",
  today: "myWork.group.today",
  dueSoon: "myWork.group.dueSoon",
  early: "myWork.group.early",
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
  linkFor,
}: {
  items: MyWorkItem[];
  dueSoonDays: number;
  toolbar: ReactNode;
  emptyText: string;
  view: AttentionView;
  onView: (view: AttentionView) => void;
  linkFor: (item: MyWorkItem) => To;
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
    today: t("myWork.group.dueTodayHelp"),
    dueSoon: t("myWork.group.dueSoonHelp", { days: dueSoonDays }),
    early: t("myWork.group.earlyHelp"),
    priority: t("myWork.group.priorityLevelHelp"),
  };

  return (
    <Panel>
      {items.length > 0 && (
        <div className="px-2 pt-1">
          <ListTabs<AttentionView>
            label={t("myWork.attention.views")}
            tabs={views.filter((option) => option.value === "all" || option.count > 0)}
            value={active}
            onChange={onView}
          />
        </div>
      )}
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
        <ul className="divide-y">
          {shown.map((item) => (
            <WorkRow
              key={`${item.source}-${item.id}`}
              item={item}
              showReason={active === "all"}
              to={linkFor(item)}
            />
          ))}
        </ul>
      )}
    </Panel>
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
  const [searchParams] = useSearchParams();
  const moved = OLD_TABS[searchParams.get("tab") ?? ""];
  if (!moved) return <MyWorkPage />;
  const next = new URLSearchParams(searchParams);
  Object.entries(moved).forEach(([key, value]) => next.set(key, value));
  return <Navigate to={{ search: next.toString() }} replace />;
}

function MyWorkPage() {
  const { t } = useI18n();
  const { has } = usePermissions();
  // Tab, section, filter, quick view and periods live in the address, so Back from a task
  // returns to the same view.
  const [searchParams, setSearchParams] = useSearchParams();
  const [adding, setAdding] = useState(false);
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
  const tab = param<PageTab>("tab", PAGE_TABS, "overview");
  const setTab = (next: PageTab) => setParam("tab", next, "overview");
  const section = param<Section>("section", SECTIONS, "plan");
  const setSection = (next: Section) => setParam("section", next, "plan");
  const layout = param<Layout>("layout", LAYOUTS, "list");
  const setLayout = (next: Layout) => setParam("layout", next, "list");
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
  const reloadAll = () => {
    attention.reload();
    plan.reload();
    board.reload();
    approvals.reload();
  };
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
  const delegated = (attention.data?.items ?? [])
    .filter((item) => item.relation === "Created" && item.isOpen)
    .sort(byUrgency);

  // A task the person added opens in a dialog here; every other row goes to its own page.
  const canReport = has(ADMIN_PERMS.workPackagesProgress);
  const isEditable = (item: MyWorkItem) => canReport && item.isPersonal && item.isOpen;
  const linkFor = (item: MyWorkItem): To => {
    if (!isEditable(item)) return item.linkUrl;
    const next = new URLSearchParams(searchParams);
    next.set("task", String(item.id));
    return { search: next.toString() };
  };
  const editing = [...(attention.data?.items ?? []), ...(plan.data?.items ?? [])].find(
    (item) => isEditable(item) && String(item.id) === searchParams.get("task"),
  );
  const closeDialog = () => {
    setAdding(false);
    setParam("task", "", "");
  };
  const canAssign = has(ADMIN_PERMS.workPackagesManage) || has(ADMIN_PERMS.workPackagesAssign);

  return (
    <AdminLayout>
      <div className="space-y-5">
        <PageHeader title={t("myWork.title")} description={t("myWork.intro")} />

        <Tabs value={tab} onValueChange={(value) => setTab(value as PageTab)}>
          <ScrollableTabsList previousLabel={t("common.prev")} nextLabel={t("common.next")}>
            <TabsTrigger value="overview">
              {tabLabel(t("myWork.tab.overview"), attention.data ? open.length : undefined)}
            </TabsTrigger>
            <TabsTrigger value="manage">{t("myWork.tab.manage")}</TabsTrigger>
          </ScrollableTabsList>

          <TabsContent value="overview" className="mt-4 space-y-6">
            <section aria-labelledby="my-work-approvals-title" className="space-y-3">
              <h2 id="my-work-approvals-title" className="text-lg font-semibold">
                {tabLabel(t("myWork.tab.approvals"), approvals.data ? waiting : undefined)}
              </h2>
              {!approvals.data ? (
                <LoadState {...approvals} />
              ) : (
                <PendingApprovalsPanel items={approvals.data} onDecided={approvals.reload} />
              )}
              <Link
                to="/admin/approval-delegations"
                className="inline-block text-sm font-medium underline underline-offset-4 pointer-coarse:py-2"
              >
                {t("myWork.delegateHint")}
              </Link>
            </section>
            <section aria-labelledby="my-work-list-title" className="space-y-3">
              <h2 id="my-work-list-title" className="text-lg font-semibold">
                {t("myWork.list.title")}
              </h2>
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
                  linkFor={linkFor}
                />
              )}
            </section>
          </TabsContent>

          <TabsContent value="manage" className="mt-4 space-y-4">
            <ListTabs<Section>
              label={t("myWork.section.label")}
              tabs={SECTIONS.map((value) => ({ value, label: t(`myWork.section.${value}`) }))}
              value={section}
              onChange={setSection}
            />

            {section === "plan" && (
              <Panel>
                <div className="flex flex-wrap items-center justify-between gap-3 px-3 pt-2">
                  <ListTabs<Layout>
                    label={t("myWork.layout.label")}
                    tabs={[
                      { value: "list", label: t("myWork.layout.list") },
                      { value: "board", label: t("myWork.tab.board") },
                    ]}
                    value={layout}
                    onChange={setLayout}
                  />
                  {canReport && (
                    <Button type="button" onClick={() => setAdding(true)}>
                      <Plus aria-hidden="true" /> {t("myWork.personal.add")}
                    </Button>
                  )}
                </div>
                <Toolbar>
                  {filters}
                  {layout === "list" ? (
                    <PeriodControls
                      idPrefix="my-work"
                      period={period}
                      day={day}
                      onPeriod={setPeriod}
                      onDay={setDay}
                    />
                  ) : (
                    <PeriodControls
                      idPrefix="my-work-board"
                      period={boardPeriod}
                      day={boardDay}
                      onPeriod={setBoardPeriod}
                      onDay={setBoardDay}
                    />
                  )}
                </Toolbar>
                {layout === "board" ? (
                  <div className="space-y-3 p-3">
                    {!board.data ? (
                      <LoadState {...board} />
                    ) : (
                      <>
                        {board.error && (
                          <InlineWarning message={board.error} onRetry={board.reload} />
                        )}
                        <MyWorkBoard
                          items={pick(board.data.items)}
                          loading={board.loading}
                          locked={board.loading || !!board.error}
                          onChanged={reloadAll}
                          linkFor={linkFor}
                        />
                      </>
                    )}
                  </div>
                ) : !plan.data || plan.loading || plan.error ? (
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
                          <WorkRow
                            key={`${item.source}-${item.id}`}
                            item={item}
                            showReason={false}
                            to={linkFor(item)}
                          />
                        ))}
                      </ul>
                    )}
                  </>
                )}
              </Panel>
            )}

            {section === "assign" && (
              <Panel>
                <Toolbar>
                  <p className="min-w-0 flex-1 basis-64 text-sm text-muted-foreground">
                    {t(canAssign ? "myWork.assign.help" : "myWork.assign.noPermission")}
                  </p>
                  <Link
                    to="/admin/work-packages"
                    className="text-sm font-medium underline underline-offset-4 pointer-coarse:py-2"
                  >
                    {t("myWork.assign.openPackages")}
                  </Link>
                  {canAssign && (
                    <Button asChild>
                      <Link to="/admin/work-packages">{t("myWork.assign.button")}</Link>
                    </Button>
                  )}
                </Toolbar>
                {!attention.data || attention.error ? (
                  <div className="px-4">
                    <LoadState {...attention} />
                  </div>
                ) : delegated.length === 0 ? (
                  <div className="p-4">
                    <PageEmpty message={t("myWork.assign.empty")} />
                  </div>
                ) : (
                  <ul className="divide-y">
                    {delegated.map((item) => (
                      <WorkRow
                        key={`${item.source}-${item.id}`}
                        item={item}
                        showReason
                        to={item.linkUrl}
                      />
                    ))}
                  </ul>
                )}
              </Panel>
            )}

            {section === "report" && <DailyReportsBody />}
          </TabsContent>
        </Tabs>
      </div>
      {(adding || editing) && (
        <PersonalTaskDialog
          key={editing?.id ?? "new"}
          task={editing}
          onClose={closeDialog}
          onChanged={reloadAll}
        />
      )}
    </AdminLayout>
  );
}
