import { useEffect, useState, type ReactNode } from "react";
import { Link } from "react-router-dom";
import { AlertTriangle, ChevronDown, ChevronRight, Diamond } from "lucide-react";
import { StatusPill, type StatusTone } from "@/components/admin/StatusPill";
import { Button } from "@/components/ui/button";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogHeader,
  DialogTitle,
  DialogTrigger,
} from "@/components/ui/dialog";
import { PageEmpty, PageError, PageLoading } from "@/components/PageState";
import { InfoTip } from "@/components/ui/info-tip";
import { useUiError } from "@/hooks/useUiError";
import { formatDate, formatNumber } from "@/lib/displaySettings";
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
  progress,
  onShowLate,
}: {
  progress: ProjectScheduleProgressResponse;
  onShowLate?: () => void;
}) {
  const { key, percent, count, number, lang } = useProgressText();
  const { contract, quantity, delayPercent: delay } = progress;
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
      <dl className="grid grid-cols-2 gap-x-4 gap-y-3 rounded-lg border bg-muted/25 px-3 py-2.5 sm:grid-cols-[repeat(auto-fit,minmax(7.5rem,1fr))]">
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
            value={quantity.state === "Ready" ? percent(quantity.percent) : "—"}
            hint={key("quantity.hint")}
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
        {quantity.state === "Ready" && quantity.unmatchedCodeCount > 0 && (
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
  if (!row) return <span className="text-muted-foreground">—</span>;
  return (
    <div className="flex flex-col items-start gap-1">
      <span className="tabular-nums">
        {percent(row.actualPercent)}
        <span className="text-muted-foreground"> / {percent(row.planPercent)}</span>
      </span>
      <StatusPill tone={ROW_TONE[row.status]}>{key(`row.${row.status}`)}</StatusPill>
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
  onToggle,
}: {
  rows: ScheduleListRow[];
  progressRows: Map<string, ProjectScheduleProgressRowResponse>;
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
                  <div aria-hidden className="relative h-2 overflow-hidden rounded-full bg-muted">
                    <span
                      className={cn(
                        "absolute inset-y-0 start-0 rounded-full",
                        progress.status === "Delayed" ? "bg-danger" : "bg-foreground",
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
          </li>
        );
      })}
    </ul>
  );
}

export function ScheduleLinkedWork({
  projectId,
  version,
  row,
}: {
  projectId: number;
  version: number;
  row: ProjectScheduleProgressRowResponse;
}) {
  const { key, count } = useProgressText();
  if (!row.linkedCount) return null;
  return (
    <Dialog>
      <DialogTrigger asChild>
        <Button
          type="button"
          variant="outline"
          size="sm"
          className="h-auto min-h-8 max-w-full gap-1 whitespace-normal text-start max-sm:min-h-11"
        >
          <span>{key("work.open", { count: count(row.linkedCount) })}</span>
          <ChevronRight aria-hidden />
          <span className="sr-only"> · {row.wbsCode}</span>
        </Button>
      </DialogTrigger>
      <DialogContent className="flex max-h-[min(85dvh,42rem)] flex-col gap-0 overflow-hidden rounded-xl p-0 sm:max-w-lg sm:p-0">
        <DialogHeader className="px-4 py-4 pe-12 text-start pointer-coarse:px-4 pointer-coarse:pe-14 sm:px-5 sm:pe-12">
          <DialogTitle className="break-words leading-snug">
            {key("work.title", { wbs: row.wbsCode })}
          </DialogTitle>
          <DialogDescription className="break-words">{row.title}</DialogDescription>
        </DialogHeader>
        <ScheduleLinkedWorkList
          projectId={projectId}
          version={version}
          nodeId={row.nodeId}
          linkedCount={row.linkedCount}
        />
      </DialogContent>
    </Dialog>
  );
}

function ScheduleLinkedWorkList({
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
  const { t } = useI18n();
  const { key, percent, count } = useProgressText();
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
  const loadedLabel = items?.length ? key("rowWork", { count: count(items.length) }) : "";
  return (
    <div className="min-h-0 overflow-y-auto overscroll-contain">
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
                  className="group flex min-h-14 items-center gap-3 px-4 py-3 hover:bg-muted/55 focus-visible:outline focus-visible:outline-2 focus-visible:-outline-offset-2 focus-visible:outline-ring sm:px-5"
                  to={item.href}
                >
                  <div className="min-w-0 flex-1 space-y-1">
                    <p className="break-words text-sm font-semibold leading-snug text-foreground group-hover:underline group-hover:underline-offset-2">
                      {item.title}
                    </p>
                    <p className="break-words text-xs leading-relaxed text-muted-foreground">
                      {[
                        key(`work.source.${item.source}`),
                        item.ownerName,
                        t(
                          item.source === "WorkPackage"
                            ? taskStatusKey(item.status)
                            : `${item.source === "Design" ? "designProjects.schedule" : "constructionTasks"}.status.${item.status}`,
                        ),
                      ]
                        .filter(Boolean)
                        .join(" · ")}
                    </p>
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
