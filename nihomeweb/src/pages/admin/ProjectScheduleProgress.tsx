import { useCallback, useEffect, useState } from "react";
import { AlertTriangle } from "lucide-react";
import { PageEmpty, PageError, PageLoading } from "@/components/PageState";
import { StatusPill, type StatusTone } from "@/components/admin/StatusPill";
import { InfoTip } from "@/components/ui/info-tip";
import { useUiError } from "@/hooks/useUiError";
import { formatDate, formatNumber } from "@/lib/displaySettings";
import { useI18n } from "@/lib/i18n";
import { cn } from "@/lib/utils";
import {
  adminApi,
  type ProjectScheduleProgressResponse,
  type ProjectScheduleProgressRowStatus,
  type ProjectScheduleProgressStatus,
} from "@/services/adminApi";

const STATUS_TONE: Record<
  ProjectScheduleProgressRowStatus | ProjectScheduleProgressStatus,
  StatusTone
> = {
  NotPublished: "muted",
  NoData: "muted",
  Unlinked: "muted",
  Early: "info",
  OnTrack: "success",
  Delayed: "danger",
};

// Narrow screens stack each item as a small card; the numbers sit in three labelled columns.
const ROW_COLUMNS =
  "grid-cols-3 gap-x-3 gap-y-2 sm:grid-cols-[3rem_minmax(0,1fr)_8rem_4rem_4rem_4rem_6.5rem] sm:items-center sm:gap-3";
const WIDE_CELL = "col-span-3 sm:col-span-1";

/** Fill = actual, tick = where the plan says it should be today. Numbers and status beside it carry the meaning. */
function RowBar({ plan, actual, late }: { plan: number; actual?: number | null; late: boolean }) {
  const clamp = (value: number) => Math.min(Math.max(value, 0), 100);
  return (
    <span aria-hidden className="relative mt-2 block h-1.5 overflow-hidden rounded-full bg-muted">
      {actual != null && (
        <span
          className={cn(
            "absolute inset-y-0 left-0 rounded-full",
            late ? "bg-danger" : "bg-primary",
          )}
          style={{ width: `${clamp(actual)}%` }}
        />
      )}
      <span
        className="absolute inset-y-0 w-0.5 bg-foreground/70"
        style={{ left: `calc(${clamp(plan)}% - 1px)` }}
      />
    </span>
  );
}

function Tile({ label, value, hint }: { label: string; value: string; hint?: string }) {
  return (
    <div className="min-w-0 rounded-lg bg-muted/40 px-4 py-3">
      <p className="flex items-center gap-2 text-xs text-muted-foreground">
        {label}
        {hint && <InfoTip>{hint}</InfoTip>}
      </p>
      <p className="mt-1 break-words text-2xl font-semibold tabular-nums">{value}</p>
    </div>
  );
}

/** Plan against actual for the published master schedule, built from the work each department links to it. */
export function ProjectScheduleProgress({
  projectId,
  publishedRevisionId,
}: {
  projectId: number;
  /** Reloads the figures when the published schedule changes; null when nothing is published, so no request is made. */
  publishedRevisionId?: number | null;
}) {
  const { t, lang } = useI18n();
  const uiError = useUiError();
  const [data, setData] = useState<ProjectScheduleProgressResponse | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [loading, setLoading] = useState(true);
  const [attempt, setAttempt] = useState(0);
  const key = useCallback(
    (suffix: string, values?: Record<string, string | number>) =>
      t(`projectScheduleProgress.${suffix}`, values),
    [t],
  );

  useEffect(() => {
    if (publishedRevisionId === null) {
      setData(null);
      setError(null);
      setLoading(false);
      return;
    }
    const controller = new AbortController();
    setLoading(true);
    setError(null);
    adminApi
      .getProjectScheduleProgress(projectId, controller.signal)
      .then(
        ({ data: result }) => {
          if (controller.signal.aborted) return;
          setData(result);
        },
        (cause: unknown) => {
          if (controller.signal.aborted) return;
          setData(null);
          setError(uiError(cause));
        },
      )
      .finally(() => {
        if (!controller.signal.aborted) setLoading(false);
      });
    return () => controller.abort();
  }, [projectId, publishedRevisionId, attempt, uiError]);

  const percent = (value?: number | null) =>
    value == null ? "—" : `${formatNumber(value, lang, { maximumFractionDigits: 1 })}%`;
  const count = (value: number) => formatNumber(value, lang);

  const body = () => {
    if (loading) return <PageLoading />;
    if (error)
      return <PageError message={error} onRetry={() => setAttempt((value) => value + 1)} />;
    if (!data || data.status === "NotPublished") return <PageEmpty message={key("notPublished")} />;
    return renderContent(data);
  };

  function renderContent(progress: ProjectScheduleProgressResponse) {
    const { contract, quantity } = progress;
    const delay = progress.delayPercent;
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
    return (
      <div className="space-y-4">
        {progress.status === "Delayed" && (
          <div
            role="alert"
            className="flex items-start gap-2 rounded-lg border border-danger/25 bg-danger-soft/85 px-4 py-3 text-sm text-danger-strong"
          >
            <AlertTriangle className="mt-0.5 h-4 w-4 shrink-0" aria-hidden />
            <p>
              {key("alert", {
                delay: percent(delay),
                threshold: percent(progress.thresholdPercent),
              })}
            </p>
          </div>
        )}
        {progress.linkedLeafCount === 0 ? (
          <p className="rounded-lg bg-muted/40 px-4 py-3 text-sm text-muted-foreground">
            {key("noLinkedWork")}
          </p>
        ) : null}
        <div className="grid grid-cols-2 gap-3 lg:grid-cols-4">
          <Tile label={key("plan")} value={percent(progress.planPercent)} hint={key("planHint")} />
          <Tile
            label={key("actual")}
            value={percent(progress.actualPercent)}
            hint={key("actualHint")}
          />
          <Tile
            label={key(`gap.${progress.status}`)}
            value={percent(delay == null ? null : Math.abs(delay))}
          />
          {quantity.state !== "Hidden" && (
            <Tile
              label={key("quantity.label")}
              value={quantity.state === "Ready" ? percent(quantity.percent) : "—"}
              hint={key("quantity.hint")}
            />
          )}
        </div>
        {quantity.state === "NoApprovedBoq" && (
          <p className="text-xs text-muted-foreground">{key("quantity.noApprovedBoq")}</p>
        )}
        {quantity.state === "Ready" && quantity.unmatchedCodeCount > 0 && (
          <p className="text-xs text-warning-strong">
            {key("quantity.unmatched", { count: count(quantity.unmatchedCodeCount) })}
          </p>
        )}
        <ul className="space-y-1 text-xs text-muted-foreground">
          <li>{contractText}</li>
          <li>
            {key("coverage", {
              linked: count(progress.linkedLeafCount),
              total: count(progress.leafCount),
            })}
          </li>
          {progress.uncountedWorkCount > 0 && (
            <li>{key("uncounted", { count: count(progress.uncountedWorkCount) })}</li>
          )}
          <li>{key("threshold", { threshold: percent(progress.thresholdPercent) })}</li>
        </ul>
        <div role="table" aria-label={key("rows")} className="text-sm">
          <div
            role="row"
            className={cn(
              "hidden border-b pb-2 text-xs font-medium text-muted-foreground sm:grid",
              ROW_COLUMNS,
            )}
          >
            <span role="columnheader">{key("col.wbs")}</span>
            <span role="columnheader">{key("col.item")}</span>
            <span role="columnheader">{key("col.period")}</span>
            <span role="columnheader" className="text-right">
              {key("col.plan")}
            </span>
            <span role="columnheader" className="text-right">
              {key("col.actual")}
            </span>
            <span role="columnheader" className="text-right">
              {key("col.delay")}
            </span>
            <span role="columnheader">{key("col.status")}</span>
          </div>
          {progress.rows.map((row) => (
            <div
              key={row.nodeId}
              role="row"
              className={cn("grid border-b py-3 last:border-b-0", ROW_COLUMNS)}
            >
              <span role="cell" className={cn(WIDE_CELL, "text-xs text-muted-foreground")}>
                {row.wbsCode}
              </span>
              <span role="cell" className={cn(WIDE_CELL, "min-w-0 break-words font-medium")}>
                {row.title}
                <RowBar
                  plan={row.planPercent}
                  actual={row.actualPercent}
                  late={row.status === "Delayed"}
                />
              </span>
              <span role="cell" className={cn(WIDE_CELL, "text-xs text-muted-foreground")}>
                {formatDate(row.plannedStart, lang)} – {formatDate(row.plannedEnd, lang)}
              </span>
              {(
                [
                  ["col.plan", row.planPercent],
                  ["col.actual", row.actualPercent],
                  ["col.delay", row.delayPercent],
                ] as const
              ).map(([label, value]) => (
                <span key={label} role="cell" className="tabular-nums sm:text-right">
                  <span className="block text-xs text-muted-foreground sm:hidden">
                    {key(label)}
                  </span>
                  {percent(value)}
                </span>
              ))}
              <span role="cell" className={WIDE_CELL}>
                <StatusPill tone={STATUS_TONE[row.status]}>{key(`row.${row.status}`)}</StatusPill>
              </span>
            </div>
          ))}
        </div>
      </div>
    );
  }

  return (
    <section
      id="project-schedule-progress"
      className="erp-surface scroll-mt-20 rounded-xl border bg-card p-4 sm:p-5"
      aria-labelledby="project-schedule-progress-title"
    >
      <header className="mb-4 flex flex-wrap items-start justify-between gap-2">
        <div className="min-w-0">
          <h2 id="project-schedule-progress-title" className="text-base font-semibold">
            {key("title")}
          </h2>
          {data && data.status !== "NotPublished" && (
            <p className="mt-0.5 text-xs text-muted-foreground">
              {key("asOf", {
                date: formatDate(data.asOfDate, lang),
                version: data.revisionVersion,
              })}
            </p>
          )}
        </div>
        {data && data.status !== "NotPublished" && (
          <StatusPill tone={STATUS_TONE[data.status]}>{key(`status.${data.status}`)}</StatusPill>
        )}
      </header>
      {body()}
    </section>
  );
}
