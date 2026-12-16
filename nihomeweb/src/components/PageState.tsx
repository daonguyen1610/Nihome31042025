import type { ReactNode } from "react";
import { AlertCircle, Inbox, Loader2 } from "lucide-react";
import { useI18n } from "@/lib/i18n";
import { Button } from "@/components/ui/button";

export function PageLoading({ label }: { label?: string } = {}) {
  const { t } = useI18n();
  return (
    <div
      className="flex min-h-40 flex-col items-center justify-center gap-3 py-12 text-center text-sm text-muted-foreground"
      role="status"
      aria-live="polite"
    >
      <Loader2 className="h-7 w-7 animate-spin text-primary" aria-hidden />
      <span>{label ?? t("common.loading")}</span>
    </div>
  );
}

export function PageError({ message, onRetry }: { message: string; onRetry?: () => void }) {
  const { t } = useI18n();
  return (
    <div
      className="flex min-h-40 flex-col items-center justify-center gap-3 rounded-lg border border-destructive/20 bg-destructive/5 px-4 py-10 text-center"
      role="alert"
    >
      <span className="rounded-full bg-destructive/10 p-2.5 text-destructive">
        <AlertCircle className="h-5 w-5" aria-hidden />
      </span>
      <p className="max-w-xl text-sm font-medium text-destructive">{message}</p>
      {onRetry && (
        <Button type="button" variant="outline" size="sm" onClick={onRetry}>
          {t("common.retry")}
        </Button>
      )}
    </div>
  );
}

/** A list that is still loading keeps its shape, so the page does not jump when data lands. */
export function ListSkeleton({ rows = 5 }: { rows?: number } = {}) {
  const { t } = useI18n();
  return (
    <div className="space-y-2" role="status" aria-live="polite">
      <span className="sr-only">{t("common.loading")}</span>
      {Array.from({ length: rows }, (_, row) => (
        <div key={row} className="h-12 animate-pulse rounded-md bg-muted" aria-hidden />
      ))}
    </div>
  );
}

/** In-place table skeleton keeping header and row cadence stable while records load. */
export function TableSkeleton({ rows = 5, columns = 5 }: { rows?: number; columns?: number } = {}) {
  const { t } = useI18n();
  return (
    <div className="divide-y" role="status" aria-live="polite">
      <span className="sr-only">{t("common.loading")}</span>
      <div className="flex gap-3 bg-muted/40 px-3 py-3" aria-hidden>
        {Array.from({ length: columns }, (_, col) => (
          <div
            key={col}
            className={col === 0 ? "h-3.5 w-1/3 rounded bg-muted" : "h-3.5 flex-1 rounded bg-muted"}
          />
        ))}
      </div>
      {Array.from({ length: rows }, (_, row) => (
        <div key={row} className="flex items-center gap-3 px-3 py-3.5" aria-hidden>
          {Array.from({ length: columns }, (_, col) => (
            <div
              key={col}
              className={
                col === 0
                  ? "h-4 w-1/3 animate-pulse rounded bg-muted"
                  : "h-4 flex-1 animate-pulse rounded bg-muted/70"
              }
            />
          ))}
        </div>
      ))}
    </div>
  );
}

/** In-place card grid skeleton for dashboard or summary tiles. */
export function CardGridSkeleton({ count = 4 }: { count?: number } = {}) {
  const { t } = useI18n();
  return (
    <div
      className="grid grid-cols-1 gap-4 sm:grid-cols-2 xl:grid-cols-4"
      role="status"
      aria-live="polite"
    >
      <span className="sr-only">{t("common.loading")}</span>
      {Array.from({ length: count }, (_, idx) => (
        <div key={idx} className="h-28 animate-pulse rounded-lg border bg-muted/60" aria-hidden />
      ))}
    </div>
  );
}

/** Non-blocking warning for data the page can live without, e.g. dropdown options. */
export function InlineWarning({
  message,
  onRetry,
  action,
}: {
  message: string;
  onRetry?: () => void;
  action?: ReactNode;
}) {
  const { t } = useI18n();
  return (
    <div
      className="flex flex-wrap items-center gap-2 rounded-md border border-warning/40 bg-warning-soft px-3 py-2 text-sm text-warning-strong"
      role="alert"
    >
      <AlertCircle className="h-4 w-4 shrink-0" aria-hidden />
      <span className="min-w-0 flex-1">{message}</span>
      {onRetry && (
        <Button type="button" variant="outline" size="sm" onClick={onRetry}>
          {t("common.retry")}
        </Button>
      )}
      {action}
    </div>
  );
}

export function PageEmpty({ message, action }: { message: string; action?: ReactNode }) {
  return (
    <div className="bg-blueprint-grid flex min-h-44 flex-col items-center justify-center gap-3 rounded-xl border border-border/90 px-6 py-12 text-center text-sm text-muted-foreground">
      <span className="flex h-10 w-10 items-center justify-center rounded-lg border border-border bg-card text-foreground/70 shadow-[0_1px_2px_rgba(22,25,32,0.06)]">
        <Inbox className="h-4.5 w-4.5" strokeWidth={1.75} aria-hidden />
      </span>
      <p className="max-w-sm text-[13px] font-medium text-foreground/75">{message}</p>
      {action}
    </div>
  );
}

/** Search or filters hide every record: never offer "create the first one" here. */
export function PageNoMatches({ onClear }: { onClear: () => void }) {
  const { t } = useI18n();
  return (
    <PageEmpty
      message={t("common.noResults")}
      action={
        <Button type="button" variant="outline" size="sm" onClick={onClear}>
          {t("common.clearFilters")}
        </Button>
      }
    />
  );
}

/**
 * A route that could not load. `stale` means its bundle file is gone after a
 * deploy, so reloading fetches the new version.
 */
export function PageLoadFailed({ stale }: { stale: boolean }) {
  const { t } = useI18n();
  return (
    <div className="p-4 sm:p-6">
      <PageError
        message={t(stale ? "app.newVersion.reload" : "app.pageLoadFailed")}
        onRetry={() => window.location.reload()}
      />
    </div>
  );
}
