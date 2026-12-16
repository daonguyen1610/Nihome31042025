import { Link } from "react-router-dom";
import { ArrowUpRight, type LucideIcon } from "lucide-react";
import { cn } from "@/lib/utils";
import { groupNumber } from "@/lib/numberFormat";

export type StatTileTone = "indigo" | "coral" | "green" | "sky";

const TONE_ACCENT: Record<StatTileTone, string> = {
  indigo: "text-foreground/75",
  coral: "text-brand",
  green: "text-success-strong",
  sky: "text-info-strong",
};

const TONE_BAR: Record<StatTileTone, string> = {
  indigo: "bg-foreground/70",
  coral: "bg-brand",
  green: "bg-success",
  sky: "bg-info",
};

/**
 * Architectural flat KPI cell (Warm Architectural Paper): stone tint inside white sheet,
 * framed micro-icon, tight tabular figure, and optional real progress bar.
 */
export function StatTile({
  tone,
  icon: Icon,
  label,
  value,
  progress,
  to,
}: {
  tone: StatTileTone;
  icon: LucideIcon;
  label: string;
  value: number | string;
  /** Optional 0-100 ratio bar when the metric represents a part-to-whole figure. */
  progress?: number;
  to: string;
}) {
  const clamped =
    typeof progress === "number" && Number.isFinite(progress)
      ? Math.max(0, Math.min(100, progress))
      : null;

  return (
    <Link
      to={to}
      className={cn(
        "group flex flex-col justify-between rounded-xl border border-border/90 bg-workspace/45 px-4 py-3.5 transition-all duration-150 hover:border-foreground/20 hover:bg-workspace/80 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring focus-visible:ring-offset-2",
      )}
    >
      <span className="flex items-center justify-between gap-2">
        <span className="flex min-w-0 items-center gap-2">
          <span className="flex h-7 w-7 shrink-0 items-center justify-center rounded-md border border-border/80 bg-card shadow-[0_1px_2px_rgba(22,25,32,0.04)]">
            <Icon className={cn("h-3.5 w-3.5", TONE_ACCENT[tone])} strokeWidth={1.85} aria-hidden />
          </span>
          <span className="truncate text-xs font-medium text-muted-foreground">{label}</span>
        </span>
        <ArrowUpRight
          className="h-3.5 w-3.5 shrink-0 text-muted-foreground/45 transition-transform duration-150 group-hover:-translate-y-0.5 group-hover:translate-x-0.5 group-hover:text-foreground"
          aria-hidden
        />
      </span>
      <div className="mt-3">
        <span className="block break-words text-2xl font-semibold leading-none tracking-[-0.03em] tabular-nums text-foreground sm:text-[1.75rem]">
          {typeof value === "number" ? groupNumber(value) : value}
        </span>
        {clamped !== null && (
          <div className="mt-2.5 flex items-center gap-2">
            <div className="h-1 flex-1 overflow-hidden rounded-full bg-border/80" aria-hidden>
              <div
                className={cn(
                  "h-full rounded-full transition-[width] duration-300",
                  TONE_BAR[tone],
                )}
                style={{ width: `${clamped}%` }}
              />
            </div>
            <span className="font-mono text-[10.5px] font-medium tabular-nums text-muted-foreground">
              {Math.round(clamped)}%
            </span>
          </div>
        )}
      </div>
    </Link>
  );
}
