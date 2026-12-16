import { Link } from "react-router-dom";
import { ArrowUpRight, ChevronRight, type LucideIcon } from "lucide-react";
import { cn } from "@/lib/utils";
import { groupNumber } from "@/lib/numberFormat";

export type StatTileTone = "indigo" | "coral" | "green" | "sky";

const TONE_STYLE: Record<
  StatTileTone,
  { borderTop: string; iconBg: string; bar: string; pill: string }
> = {
  indigo: {
    borderTop: "border-t-indigo-500",
    iconBg: "bg-indigo-50 text-indigo-600 ring-indigo-100",
    bar: "bg-indigo-500",
    pill: "border-indigo-200/80 bg-indigo-50 text-indigo-700",
  },
  coral: {
    borderTop: "border-t-[#D91E36]",
    iconBg: "bg-rose-50 text-[#D91E36] ring-rose-100",
    bar: "bg-[#D91E36]",
    pill: "border-rose-200/80 bg-rose-50 text-[#C81B31]",
  },
  green: {
    borderTop: "border-t-emerald-500",
    iconBg: "bg-emerald-50 text-emerald-600 ring-emerald-100",
    bar: "bg-emerald-500",
    pill: "border-emerald-200/80 bg-emerald-50 text-emerald-700",
  },
  sky: {
    borderTop: "border-t-blue-500",
    iconBg: "bg-blue-50 text-blue-600 ring-blue-100",
    bar: "bg-blue-500",
    pill: "border-blue-200/80 bg-blue-50 text-blue-700",
  },
};

/**
 * Executive KPI metric tile: supports standalone card mode or unified Jobber-style
 * multi-metric overview strip segments with hairline dividers and drill-down chevron.
 */
export function StatTile({
  tone,
  icon: Icon,
  label,
  value,
  progress,
  to,
  variant = "card",
}: {
  tone: StatTileTone;
  icon: LucideIcon;
  label: string;
  value: number | string;
  /** Optional 0-100 ratio bar when the metric represents a part-to-whole figure. */
  progress?: number;
  to: string;
  variant?: "card" | "strip";
}) {
  const clamped =
    typeof progress === "number" && Number.isFinite(progress)
      ? Math.max(0, Math.min(100, progress))
      : null;
  const style = TONE_STYLE[tone];

  if (variant === "strip") {
    return (
      <Link
        to={to}
        className="group flex flex-col justify-between px-4 py-3.5 transition-colors duration-150 hover:bg-slate-50/90 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-inset focus-visible:ring-ring sm:px-5 sm:py-4"
      >
        <span className="flex items-center justify-between gap-2">
          <span className="flex min-w-0 items-center gap-2">
            <span
              className={cn(
                "flex h-7 w-7 shrink-0 items-center justify-center rounded-lg ring-1 ring-inset transition-transform duration-150 ease-out group-hover:scale-[1.05]",
                style.iconBg,
              )}
            >
              <Icon className="h-3.5 w-3.5" strokeWidth={2} aria-hidden />
            </span>
            <span className="truncate text-xs font-medium text-slate-600 transition-colors group-hover:text-slate-900">
              {label}
            </span>
          </span>
          <ChevronRight
            className="h-3.5 w-3.5 shrink-0 text-slate-300 transition-[transform,color] duration-150 group-hover:translate-x-0.5 group-hover:text-slate-700"
            aria-hidden
          />
        </span>
        <div className="mt-3">
          <div className="flex flex-wrap items-baseline gap-2">
            <span className="break-words text-2xl font-bold leading-none tracking-[-0.03em] tabular-nums text-slate-900 sm:text-[1.7rem]">
              {typeof value === "number" ? groupNumber(value) : value}
            </span>
            {clamped !== null && (
              <span
                className={cn(
                  "inline-flex items-center rounded-full border px-1.5 py-0.5 font-mono text-[10.5px] font-semibold leading-none tabular-nums",
                  style.pill,
                )}
              >
                {Math.round(clamped)}%
              </span>
            )}
          </div>
          {clamped !== null && (
            <div
              className="mt-2.5 h-1.5 w-full overflow-hidden rounded-full bg-slate-100"
              aria-hidden
            >
              <div
                className={cn("h-full rounded-full transition-[width] duration-300", style.bar)}
                style={{ width: `${clamped}%` }}
              />
            </div>
          )}
        </div>
      </Link>
    );
  }

  return (
    <Link
      to={to}
      className={cn(
        "erp-surface erp-surface-interactive group flex flex-col justify-between rounded-xl border border-border/80 border-t-[3px] bg-card px-4 py-3.5 hover:-translate-y-0.5 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring focus-visible:ring-offset-2",
        style.borderTop,
      )}
    >
      <span className="flex items-center justify-between gap-2">
        <span className="flex min-w-0 items-center gap-2.5">
          <span
            className={cn(
              "flex h-8 w-8 shrink-0 items-center justify-center rounded-lg ring-1 ring-inset transition-transform duration-150 ease-out group-hover:scale-[1.06]",
              style.iconBg,
            )}
          >
            <Icon className="h-4 w-4" strokeWidth={2} aria-hidden />
          </span>
          <span className="truncate text-xs font-semibold text-slate-600">{label}</span>
        </span>
        <ArrowUpRight
          className="h-3.5 w-3.5 shrink-0 text-slate-400 transition-transform duration-150 group-hover:-translate-y-0.5 group-hover:translate-x-0.5 group-hover:text-slate-800"
          aria-hidden
        />
      </span>
      <div className="mt-3">
        <span className="block break-words text-2xl font-bold leading-none tracking-[-0.03em] tabular-nums text-slate-900 sm:text-[1.75rem]">
          {typeof value === "number" ? groupNumber(value) : value}
        </span>
        {clamped !== null && (
          <div className="mt-2.5 flex items-center gap-2">
            <div className="h-1.5 flex-1 overflow-hidden rounded-full bg-slate-100" aria-hidden>
              <div
                className={cn("h-full rounded-full transition-[width] duration-300", style.bar)}
                style={{ width: `${clamped}%` }}
              />
            </div>
            <span className="font-mono text-[11px] font-semibold tabular-nums text-slate-600">
              {Math.round(clamped)}%
            </span>
          </div>
        )}
      </div>
    </Link>
  );
}
