import { useEffect, useMemo, useState } from "react";
import { AlertTriangle } from "lucide-react";
import { StatusPill, type StatusTone } from "@/components/admin/StatusPill";
import { InfoTip } from "@/components/ui/info-tip";
import { useUiError } from "@/hooks/useUiError";
import { formatDate, formatNumber } from "@/lib/displaySettings";
import { useI18n } from "@/lib/i18n";
import {
  adminApi,
  type ProjectScheduleProgressResponse,
  type ProjectScheduleProgressRowResponse,
  type ProjectScheduleProgressRowStatus,
} from "@/services/adminApi";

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
    percent: (value?: number | null) =>
      value == null ? "—" : `${formatNumber(value, lang, { maximumFractionDigits: 1 })}%`,
    count: (value: number) => formatNumber(value, lang),
  };
}

/** Loads the figures for the published revision; nothing is requested while no revision is published. */
export function useProjectScheduleProgress(projectId: number, publishedRevisionId: number | null) {
  const uiError = useUiError();
  const [progress, setProgress] = useState<ProjectScheduleProgressResponse | null>(null);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    if (publishedRevisionId == null) {
      setProgress(null);
      setError(null);
      return;
    }
    const controller = new AbortController();
    adminApi.getProjectScheduleProgress(projectId, controller.signal).then(
      ({ data }) => {
        if (controller.signal.aborted) return;
        setProgress(data.status === "NotPublished" ? null : data);
        setError(null);
      },
      (cause: unknown) => {
        if (controller.signal.aborted) return;
        setProgress(null);
        setError(uiError(cause));
      },
    );
    return () => controller.abort();
  }, [projectId, publishedRevisionId, uiError]);

  const rowByNode = useMemo(
    () => new Map(progress?.rows.map((row) => [row.nodeId, row]) ?? []),
    [progress],
  );
  return { progress, error, rowByNode };
}

function Figure({ label, value, hint }: { label: string; value: string; hint?: string }) {
  return (
    <div>
      <dt className="flex items-center gap-2 text-xs text-muted-foreground">
        {label}
        {hint && <InfoTip>{hint}</InfoTip>}
      </dt>
      <dd className="mt-1 text-sm font-medium tabular-nums">{value}</dd>
    </div>
  );
}

/** Late alert, the plan and actual figures, and the notes that explain them. */
export function ScheduleProgressSummary({
  progress,
}: {
  progress: ProjectScheduleProgressResponse;
}) {
  const { key, percent, count, lang } = useProgressText();
  const { contract, quantity, delayPercent: delay } = progress;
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
    <div className="space-y-3">
      {progress.status === "Delayed" && (
        <div
          role="alert"
          className="flex items-start gap-2 rounded-md bg-danger-soft px-3 py-2 text-sm font-medium text-danger-strong"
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
      <dl className="grid grid-cols-2 gap-x-6 gap-y-3 border-t pt-3 sm:grid-cols-4">
        <Figure label={key("plan")} value={percent(progress.planPercent)} hint={key("planHint")} />
        <Figure
          label={key("actual")}
          value={percent(progress.actualPercent)}
          hint={key("actualHint")}
        />
        <Figure
          label={key(`gap.${progress.status}`)}
          value={percent(delay == null ? null : Math.abs(delay))}
        />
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
        {quantity.state === "NoApprovedBoq" && <li>{key("quantity.noApprovedBoq")}</li>}
        {quantity.state === "Ready" && quantity.unmatchedCodeCount > 0 && (
          <li className="text-warning-strong">
            {key("quantity.unmatched", { count: count(quantity.unmatchedCodeCount) })}
          </li>
        )}
        <li>{key("threshold", { threshold: percent(progress.thresholdPercent) })}</li>
      </ul>
    </div>
  );
}

/** The "actual" cell of a schedule row. Parents and milestones have no linked work, so they show a dash. */
export function ScheduleActualCell({ row }: { row?: ProjectScheduleProgressRowResponse }) {
  const { key, percent } = useProgressText();
  if (!row) return <span className="text-muted-foreground">—</span>;
  return (
    <div className="flex flex-col items-start gap-1">
      <span className="tabular-nums">{percent(row.actualPercent)}</span>
      <StatusPill tone={ROW_TONE[row.status]}>{key(`row.${row.status}`)}</StatusPill>
    </div>
  );
}
