import { type KeyboardEvent, useEffect, useRef, useState, type ReactNode } from "react";
import { Link } from "react-router-dom";
import { AlertTriangle, ChevronDown, ChevronRight, Diamond } from "lucide-react";
import { StatusPill, type StatusTone } from "@/components/admin/StatusPill";
import { RegisterTable } from "@/components/admin/RegisterTable";
import { Button } from "@/components/ui/button";
import { PageEmpty, PageError, PageLoading } from "@/components/PageState";
import { InfoTip } from "@/components/ui/info-tip";
import { useUiError } from "@/hooks/useUiError";
import { ScheduleFrameBadge } from "@/components/admin/schedule/ScheduleFrameBadge";
import { TodayLine } from "@/components/admin/schedule/ScheduleTimelineParts";
import { barPosition, dayNumber, type Timeline } from "@/lib/scheduleTimeline";
import { DATE_2DIGIT, formatDate, formatNumber } from "@/lib/displaySettings";
import { useI18n } from "@/lib/i18n";
import { cn } from "@/lib/utils";
import {
  adminApi,
  type ProjectScheduleLinkedWorkResponse,
  type ProjectScheduleProgressResponse,
  type ProjectScheduleProgressRowResponse,
  type ProjectScheduleProgressRowStatus,
} from "@/services/adminApi";
import { taskStatusKey } from "@/pages/admin/work-packages/workPackageFormatting";
import { usePermissions } from "@/hooks/usePermissions";
import { ADMIN_PERMS } from "@/lib/adminPermissions";

/**
 * Plan against actual for the published master schedule (issue #644). The pieces below sit inside the
 * existing schedule view: a summary strip above its table, an "actual" cell on each row and a fill in
 * its Gantt bar.
 */
const ROW_TONE: Record<ProjectScheduleProgressRowStatus, StatusTone> = {
  Unlinked: "muted",
  Early: "info",
  OnTrack: "success",
  Delayed: "danger",
};

function useProgressText() {
  const { t, lang } = useI18n();
  return {
    lang,
    key: (suffix: string, values?: Record<string, string | number>) =>
      t(`projectScheduleProgress.${suffix}`, values),
    number: (value?: number | null) =>
      value == null ? "—" : formatNumber(value, lang, { maximumFractionDigits: 1 }),
    percent: (value?: number | null) =>
      value == null ? "—" : `${formatNumber(value, lang, { maximumFractionDigits: 1 })}%`,
    count: (value: number) => formatNumber(value, lang),
  };
}

function Figure({ label, value, hint }: { label: string; value: string; hint?: string }) {
  return (
    <div>
      <dt className="flex items-center gap-2 text-xs text-muted-foreground">
        {label}
        {hint && <InfoTip>{hint}</InfoTip>}
      </dt>
      <dd className="mt-1 text-base font-semibold tabular-nums">{value}</dd>
    </div>
  );
}

export type ScheduleRowFilter = "all" | ProjectScheduleProgressRowStatus;
export type ScheduleView = "list" | "gantt";

/** Late alert with its scope, the plan and actual figures, and the notes that explain them. */
export function ScheduleProgressSummary({
  projectId,
  progress,
  onShowLate,
}: {
  projectId: number;
  progress: ProjectScheduleProgressResponse;
  onShowLate?: () => void;
}) {
  const { key, percent, count, number, lang } = useProgressText();
  const { has } = usePermissions();
  const { contract, quantity, delayPercent: delay } = progress;
  const quantityValue =
    quantity.state === "NoData"
      ? key("quantity.noData")
      : percent(quantity.state === "Ready" ? quantity.percent : null);
  const missing = progress.leafCount - progress.linkedLeafCount;
  const lateRows = progress.rows.filter((row) => row.status === "Delayed").length;
  const contractText =
    contract.daysDifference == null
      ? key("contract.noDeadline")
      : key(
          contract.daysDifference > 0
            ? "contract.late"
            : contract.daysDifference < 0
              ? "contract.early"
              : "contract.onTime",
          {
            days: count(Math.abs(contract.daysDifference)),
            end: formatDate(contract.projectEndDate, lang),
          },
        );
  const coverage = (
    <>
      {key("coverage", {
        linked: count(progress.linkedLeafCount),
        total: count(progress.leafCount),
      })}
      {missing > 0 && ` ${key("coverageMissing", { missing: count(missing) })}`}
    </>
  );

  return (
    <div className="space-y-3">
      {progress.status === "Delayed" && (
        <div
          role="alert"
          className="flex flex-wrap items-start gap-x-3 gap-y-2 rounded-md bg-danger-soft px-3 py-2 text-sm text-danger-strong"
        >
          <AlertTriangle className="mt-0.5 h-4 w-4 shrink-0" aria-hidden />
          <div className="min-w-0 flex-1 basis-56 space-y-0.5">
            <p className="flex flex-wrap items-center gap-x-2 font-medium">
              {key("alert", {
                points: number(delay),
                threshold: percent(progress.thresholdPercent),
              })}
              <InfoTip>{key("thresholdHint")}</InfoTip>
            </p>
            <p className="text-xs">{coverage}</p>
          </div>
          {onShowLate && lateRows > 0 && (
            <Button type="button" variant="outline" size="sm" onClick={onShowLate}>
              {key("showLate")}
            </Button>
          )}
        </div>
      )}
      <dl className="grid grid-cols-2 gap-x-4 gap-y-3 border-y py-3 [overflow-wrap:anywhere] sm:grid-cols-[repeat(auto-fit,minmax(min(100%,7.5rem),1fr))]">
        <Figure label={key("plan")} value={percent(progress.planPercent)} hint={key("planHint")} />
        <Figure
          label={key("actual")}
          value={percent(progress.actualPercent)}
          hint={key("actualHint")}
        />
        {progress.status !== "Delayed" && (
          <Figure
            label={key(`gap.${progress.status}`)}
            value={percent(delay == null ? null : Math.abs(delay))}
          />
        )}
        {quantity.state !== "Hidden" && (
          <Figure
            label={key("quantity.label")}
            value={quantityValue}
            hint={key("quantity.hintWithVariations")}
          />
        )}
      </dl>
      <ul className="space-y-1 text-xs text-muted-foreground">
        {progress.linkedLeafCount === 0 && <li>{key("noLinkedWork")}</li>}
        {progress.status !== "Delayed" && <li>{coverage}</li>}
        <li>{contractText}</li>
        {progress.uncountedWorkCount > 0 && (
          <li>{key("uncounted", { count: count(progress.uncountedWorkCount) })}</li>
        )}
        {quantity.state === "NoApprovedBoq" && <li>{key("quantity.noApprovedBoq")}</li>}
        {(quantity.state === "NoData" || quantity.state === "Ready") &&
          has(ADMIN_PERMS.constructionQs) && (
            <li>
              <Link
                className="inline-flex min-h-8 items-center font-medium text-primary underline underline-offset-2 pointer-coarse:min-h-11"
                to={`/admin/construction/bch/qs?projectId=${projectId}&view=compare`}
              >
                {key("quantity.openComparison")}
              </Link>
            </li>
          )}
        {(quantity.state === "Ready" || quantity.state === "NoData") &&
          quantity.unmatchedCodeCount > 0 && (
            <li className="text-warning-strong">
              {key("quantity.unmatched", { count: count(quantity.unmatchedCodeCount) })}
            </li>
          )}
        {progress.status !== "Delayed" && (
          <li className="flex items-center gap-2">
            {key("threshold", { threshold: percent(progress.thresholdPercent) })}
            <InfoTip>{key("thresholdHint")}</InfoTip>
          </li>
        )}
      </ul>
    </div>
  );
}

export function ScheduleSubPlans({
  plans,
  selected,
  onSelect,
}: {
  plans: ProjectScheduleProgressResponse["subPlans"];
  selected?: string;
  onSelect: (key: string | null) => void;
}) {
  const { t } = useI18n();
  const { key, count, percent } = useProgressText();
  const title = key("subPlans.title");
  const numeric = { className: "md:text-right", cellClassName: "tabular-nums md:text-right" };
  return (
    <section className="min-w-0 space-y-2 py-2">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <h3 className="text-sm font-semibold">{title}</h3>
        {selected && (
          <Button type="button" size="sm" variant="ghost" onClick={() => onSelect(null)}>
            {key("subPlans.showAll")}
          </Button>
        )}
      </div>
      <RegisterTable
        label={title}
        rows={plans.map((plan, id) => ({ ...plan, id }))}
        emptyMessage={t("common.noResults")}
        // Five short numbers: three per row keeps a phone block short.
        rowClassName="grid-cols-3"
        columns={[
          {
            header: key("subPlans.filter"),
            cellClassName: "col-span-3",
            cell: (plan) => (
              <Button
                type="button"
                size="sm"
                variant={selected === plan.key ? "secondary" : "outline"}
                className="h-auto max-w-full whitespace-normal border py-2 text-start [overflow-wrap:anywhere] aria-pressed:border-foreground"
                aria-pressed={selected === plan.key}
                onClick={() => onSelect(selected === plan.key ? null : plan.key)}
              >
                {plan.departmentLabelKey
                  ? t(plan.departmentLabelKey)
                  : key(`work.source.${plan.kind === "Department" ? "WorkPackage" : plan.kind}`)}
              </Button>
            ),
          },
          { ...numeric, header: key("subPlans.linked"), cell: (plan) => count(plan.linkedCount) },
          {
            ...numeric,
            header: key("actual"),
            cell: (plan) =>
              plan.actualPercent == null ? key("row.Unlinked") : percent(plan.actualPercent),
          },
          {
            ...numeric,
            header: key("subPlans.uncounted"),
            cell: (plan) => count(plan.uncountedCount),
          },
          { ...numeric, header: key("subPlans.overdue"), cell: (plan) => count(plan.overdueCount) },
          {
            ...numeric,
            header: key("subPlans.unlinkedOpen"),
            cell: (plan) => count(plan.unlinkedOpenCount),
          },
        ]}
      />
    </section>
  );
}

/** Filter chips and the list or Gantt switch above the schedule rows. */
export function ScheduleProgressToolbar({
  progress,
  filter,
  onFilter,
  view,
  onView,
}: {
  progress: ProjectScheduleProgressResponse;
  filter: ScheduleRowFilter;
  onFilter: (filter: ScheduleRowFilter) => void;
  view: ScheduleView;
  onView: (view: ScheduleView) => void;
}) {
  const { key, count } = useProgressText();
  const { t } = useI18n();
  const late = progress.rows.filter((row) => row.status === "Delayed").length;
  const unlinked = progress.rows.filter((row) => row.status === "Unlinked").length;
  const chips: { value: ScheduleRowFilter; label: string }[] = [
    { value: "all", label: key("filter.all") },
    { value: "Delayed", label: `${key("row.Delayed")} ${count(late)}` },
    { value: "Unlinked", label: `${key("row.Unlinked")} ${count(unlinked)}` },
  ];
  const views: { value: ScheduleView; label: string }[] = [
    { value: "list", label: key("view.list") },
    { value: "gantt", label: key("view.gantt") },
  ];
  const group = (
    label: string,
    options: { value: string; label: string }[],
    current: string,
    pick: (value: string) => void,
  ) => (
    <div role="group" aria-label={label} className="flex flex-wrap gap-1">
      {options.map((option) => (
        <Button
          key={option.value}
          type="button"
          size="sm"
          variant={current === option.value ? "secondary" : "outline"}
          aria-pressed={current === option.value}
          className={cn("min-h-9", current === option.value && "border border-foreground")}
          onClick={() => pick(option.value)}
        >
          {option.label}
        </Button>
      ))}
    </div>
  );
  return (
    <div className="flex flex-wrap items-center justify-between gap-2">
      {group(key("filter.label"), chips, filter, (value) => onFilter(value as ScheduleRowFilter))}
      {group(key("view.label"), views, view, (value) => onView(value as ScheduleView))}
      {(progress.overrunTaskCount > 0 || progress.needsActionCount > 0) && (
        <p className="basis-full text-sm text-destructive">
          {[
            progress.overrunTaskCount > 0 &&
              t("scheduleOverrun.counts.overrun", { count: progress.overrunTaskCount }),
            progress.needsActionCount > 0 &&
              t("scheduleOverrun.counts.needsAction", { count: progress.needsActionCount }),
          ]
            .filter(Boolean)
            .join(" · ")}
        </p>
      )}
    </div>
  );
}

/** The "actual" cell of a schedule row: actual over plan, then the status in words. */
export function ScheduleActualCell({
  row,
  children,
}: {
  row?: ProjectScheduleProgressRowResponse;
  children?: ReactNode;
}) {
  const { key, percent } = useProgressText();
  const { t } = useI18n();
  if (!row) return <span className="text-muted-foreground">—</span>;
  return (
    <div className="flex flex-col items-start gap-1">
      <span className="tabular-nums">
        {percent(row.actualPercent)}
        <span className="text-muted-foreground"> / {percent(row.planPercent)}</span>
      </span>
      <StatusPill tone={ROW_TONE[row.status]}>{key(`row.${row.status}`)}</StatusPill>
      {row.overrunCount > 0 && (
        <span className="text-xs text-destructive">
          {t("scheduleOverrun.counts.row", { count: row.overrunCount })}
        </span>
      )}
      {children}
    </div>
  );
}

export interface ScheduleListRow {
  nodeId: string;
  wbsCode: string;
  title: string;
  period: string;
  depth: number;
  hasChildren: boolean;
  collapsed: boolean;
  isMilestone: boolean;
}

/** Phone-friendly rows: name, status, bar, plan, actual and gap without sideways scrolling. */
export function ScheduleProgressList({
  rows,
  progressRows,
  linkedWork,
  workPanel,
  onToggle,
}: {
  rows: ScheduleListRow[];
  progressRows: Map<string, ProjectScheduleProgressRowResponse>;
  workPanel: (row: ProjectScheduleProgressRowResponse) => ReactNode;
  linkedWork: (row: ProjectScheduleProgressRowResponse) => ReactNode;
  onToggle: (nodeId: string) => void;
}) {
  const { t } = useI18n();
  const { key, percent, number } = useProgressText();
  return (
    <ul className="divide-y border-y">
      {rows.map((row) => {
        const progress = progressRows.get(row.nodeId);
        const gap =
          progress?.delayPercent != null &&
          (progress.status === "Early" || progress.status === "Delayed")
            ? key(`rowGap.${progress.status}`, {
                points: number(Math.abs(progress.delayPercent)),
              })
            : null;
        return (
          <li
            key={row.nodeId}
            className="space-y-2 py-3"
            style={{ paddingInlineStart: `${Math.min(row.depth, 4) * 8}px` }}
          >
            <div className="flex flex-wrap items-center gap-x-2 gap-y-1">
              {row.hasChildren && (
                <button
                  type="button"
                  onClick={() => onToggle(row.nodeId)}
                  aria-expanded={!row.collapsed}
                  aria-label={t(
                    row.collapsed ? "scheduleUx.expandItem" : "scheduleUx.collapseItem",
                    {
                      name: row.title,
                    },
                  )}
                  className="inline-flex size-11 shrink-0 items-center justify-center rounded-md text-muted-foreground hover:bg-muted hover:text-foreground focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring"
                >
                  {row.collapsed ? (
                    <ChevronRight className="h-4 w-4" />
                  ) : (
                    <ChevronDown className="h-4 w-4" />
                  )}
                </button>
              )}
              <p className="min-w-0 flex-[1_1_11rem] break-words text-sm font-semibold">
                <span className="mr-2 font-mono text-xs text-muted-foreground">{row.wbsCode}</span>
                {row.title}
              </p>
              {row.isMilestone && (
                <span className="inline-flex items-center gap-1 text-xs text-muted-foreground">
                  <Diamond className="size-3 shrink-0" aria-hidden />
                  {t("scheduleUx.milestone")}
                </span>
              )}
              {progress && (
                <StatusPill tone={ROW_TONE[progress.status]}>
                  {key(`row.${progress.status}`)}
                </StatusPill>
              )}
            </div>
            {progress && (
              <>
                <p className="text-xs tabular-nums text-muted-foreground">
                  {key("rowPlanActual", {
                    plan: percent(progress.planPercent),
                    actual: percent(progress.actualPercent),
                  })}
                  {gap && ` · ${gap}`}
                </p>
                {progress.actualPercent != null && (
                  <div
                    aria-hidden
                    className={cn(
                      "relative h-2 overflow-hidden rounded-full",
                      progress.status === "Delayed"
                        ? "bg-danger/20"
                        : progress.status === "Early"
                          ? "bg-info/20"
                          : "bg-success/20",
                    )}
                  >
                    <span
                      className={cn(
                        "absolute inset-y-0 start-0 rounded-full",
                        progress.status === "Delayed"
                          ? "bg-danger"
                          : progress.status === "Early"
                            ? "bg-info"
                            : "bg-success",
                      )}
                      style={{ width: `${Math.min(Math.max(progress.actualPercent, 0), 100)}%` }}
                    />
                    <span
                      className="absolute inset-y-0 w-px bg-foreground/70"
                      style={{
                        insetInlineStart: `min(${Math.min(Math.max(progress.planPercent, 0), 100)}%, calc(100% - 1px))`,
                      }}
                    />
                  </div>
                )}
              </>
            )}
            <div className="flex flex-wrap items-center justify-between gap-x-3 gap-y-1">
              <p
                className={cn(
                  "text-xs tabular-nums text-muted-foreground",
                  row.hasChildren && "ps-[3.25rem]",
                )}
              >
                {row.period}
              </p>
              {progress && linkedWork(progress)}
            </div>
            {progress && workPanel(progress)}
          </li>
        );
      })}
    </ul>
  );
}

function useLinkedWork(projectId: number, version: number, nodeId: string) {
  const uiError = useUiError();
  const [items, setItems] = useState<ProjectScheduleLinkedWorkResponse[] | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [attempt, setAttempt] = useState(0);
  useEffect(() => {
    const controller = new AbortController();
    adminApi.getProjectScheduleLinkedWork(projectId, version, nodeId, controller.signal).then(
      ({ data }) => {
        if (!controller.signal.aborted) setItems(data);
      },
      (cause: unknown) => {
        if (!controller.signal.aborted) setError(uiError(cause));
      },
    );
    return () => controller.abort();
  }, [projectId, version, nodeId, uiError, attempt]);
  const retry = () => {
    setError(null);
    setAttempt((previous) => previous + 1);
  };
  return { items, error, retry };
}

/** Linked work opens under its item, often below the fold. */
function useRevealWhenLoaded<T extends HTMLElement>(loaded: boolean) {
  const ref = useRef<T>(null);
  useEffect(() => {
    if (loaded) ref.current?.scrollIntoView({ block: "nearest", inline: "nearest" });
  }, [loaded]);
  return ref;
}

/** "Source · owner · status" of one linked task. */
function useLinkedWorkMeta() {
  const { t } = useI18n();
  const { key } = useProgressText();
  return (item: ProjectScheduleLinkedWorkResponse) =>
    [
      key(`work.source.${item.source}`),
      item.ownerName,
      t(
        item.source === "WorkPackage"
          ? taskStatusKey(item.status)
          : `${item.source === "Design" ? "designProjects.schedule" : "constructionTasks"}.status.${item.status}`,
      ),
    ]
      .filter(Boolean)
      .join(" · ");
}

/** The linked tasks of one item as read-only bars on the master schedule's own axis. */
export function ScheduleLinkedWorkBars({
  id,
  projectId,
  version,
  nodeId,
  itemStart,
  itemEnd,
  timeline,
  labelSpan,
  label,
  onClose,
}: {
  id: string;
  projectId: number;
  version: number;
  nodeId: string;
  itemStart: string;
  itemEnd: string;
  timeline: Timeline;
  /** Columns the task name takes before the hidden wide-screen ones. */
  labelSpan: number;
  label: string;
  onClose: () => void;
}) {
  const { lang } = useI18n();
  const meta = useLinkedWorkMeta();
  const { key, percent } = useProgressText();
  const { items, error, retry } = useLinkedWork(projectId, version, nodeId);
  const bodyRef = useRevealWhenLoaded<HTMLTableSectionElement>(Boolean(items || error));
  const from = dayNumber(itemStart);
  const to = dayNumber(itemEnd);
  const band = from != null && to != null ? barPosition(timeline, from, to) : null;
  const closeOnEscape = (event: KeyboardEvent) => {
    if (event.key !== "Escape") return;
    event.preventDefault();
    onClose();
  };

  const body = { id, ref: bodyRef, "aria-label": label, onKeyDown: closeOnEscape };
  if (error || !items || items.length === 0)
    return (
      <tbody {...body}>
        <tr className="border-b">
          <td colSpan={7} className="p-2">
            {error ? (
              <PageError message={error} onRetry={retry} />
            ) : !items ? (
              <PageLoading />
            ) : (
              <PageEmpty message={key("work.empty")} />
            )}
          </td>
        </tr>
      </tbody>
    );
  return (
    <tbody {...body}>
      {items.map((item) => {
        const start = dayNumber(item.plannedStart);
        const end = dayNumber(item.plannedEnd);
        const bar = start != null && end != null ? barPosition(timeline, start, end) : null;
        const late = to != null && end != null && start != null && end > to;
        return (
          <tr key={`${item.source}-${item.id}`} className="border-b bg-muted/20 text-xs">
            <td colSpan={labelSpan} className="py-1.5 pl-8 pr-3 align-middle">
              <Link
                className="break-words font-medium text-foreground underline-offset-2 hover:underline focus-visible:underline"
                to={item.href}
              >
                {item.title}
              </Link>
              <p className="break-words text-muted-foreground">
                {meta(item)} · {percent(item.progressPercent)}
              </p>
              {item.plannedStart && item.plannedEnd && (
                <p className="tabular-nums text-muted-foreground">
                  {formatDate(item.plannedStart, lang, DATE_2DIGIT)} –{" "}
                  {formatDate(item.plannedEnd, lang, DATE_2DIGIT)}
                </p>
              )}
              <ScheduleFrameBadge frame={item.scheduleFrame} />
            </td>
            <td colSpan={4} className="hidden @min-[1000px]:table-cell" />
            <td className="py-1.5 align-middle">
              <div className="relative h-6 overflow-hidden" aria-hidden>
                {band && (
                  <span
                    className="absolute inset-y-0 rounded-sm bg-muted-foreground/15"
                    style={{ left: `${band.left}%`, width: `${band.width}%` }}
                  />
                )}
                {bar && (
                  <span
                    className={cn(
                      "absolute top-1/2 h-1.5 -translate-y-1/2 overflow-hidden rounded-sm",
                      late ? "bg-danger/35" : "bg-info/30",
                    )}
                    style={{ left: `${bar.left}%`, width: `${bar.width}%`, minWidth: "3px" }}
                  >
                    <span
                      className={cn("absolute inset-y-0 left-0", late ? "bg-danger" : "bg-info")}
                      style={{ width: `${Math.min(Math.max(item.progressPercent, 0), 100)}%` }}
                    />
                  </span>
                )}
                <TodayLine timeline={timeline} />
              </div>
            </td>
          </tr>
        );
      })}
    </tbody>
  );
}

export function ScheduleLinkedWorkList({
  projectId,
  version,
  nodeId,
  linkedCount,
}: {
  projectId: number;
  version: number;
  nodeId: string;
  linkedCount: number;
}) {
  const { lang } = useI18n();
  const { key, percent, count } = useProgressText();
  const { items, error, retry } = useLinkedWork(projectId, version, nodeId);
  const meta = useLinkedWorkMeta();

  const listRef = useRevealWhenLoaded<HTMLDivElement>(Boolean(items || error));

  const loadedLabel = items?.length ? key("rowWork", { count: count(items.length) }) : "";
  return (
    <div ref={listRef} className="max-h-[min(40dvh,20rem)] overflow-y-auto">
      <div role="status" className={cn(loadedLabel && "sr-only", items?.length === 0 && "p-4")}>
        {loadedLabel || (items && <PageEmpty message={key("work.empty")} />)}
      </div>
      {error ? (
        <div className="p-4">
          <PageError message={error} onRetry={retry} />
        </div>
      ) : !items ? (
        <PageLoading />
      ) : items.length > 0 ? (
        <>
          {items.length < linkedCount && (
            <p className="border-b bg-muted/25 px-4 py-2.5 text-xs text-muted-foreground sm:px-5">
              {loadedLabel}
            </p>
          )}
          <ul className="divide-y">
            {items.map((item) => (
              <li key={`${item.source}-${item.id}`}>
                <Link
                  className="group flex min-h-12 items-center gap-2 px-3 py-2 hover:bg-muted/55 focus-visible:outline focus-visible:outline-2 focus-visible:-outline-offset-2 focus-visible:outline-ring sm:px-5"
                  to={item.href}
                >
                  <div className="min-w-0 flex-1 space-y-1">
                    <p className="break-words text-sm font-semibold leading-snug text-foreground group-hover:underline group-hover:underline-offset-2">
                      {item.title}
                    </p>
                    <p className="break-words text-xs leading-relaxed text-muted-foreground">
                      {meta(item)}
                    </p>
                    {item.plannedStart && item.plannedEnd && (
                      <p className="text-xs tabular-nums text-muted-foreground">
                        {formatDate(item.plannedStart, lang, DATE_2DIGIT)} –{" "}
                        {formatDate(item.plannedEnd, lang, DATE_2DIGIT)}
                      </p>
                    )}
                    <ScheduleFrameBadge frame={item.scheduleFrame} />
                  </div>
                  <span className="shrink-0 text-sm font-semibold tabular-nums text-foreground">
                    <span className="sr-only">{key("actual")} </span>
                    {percent(item.progressPercent)}
                  </span>
                  <ChevronRight className="size-4 shrink-0 text-muted-foreground" aria-hidden />
                </Link>
              </li>
            ))}
          </ul>
        </>
      ) : null}
    </div>
  );
}
