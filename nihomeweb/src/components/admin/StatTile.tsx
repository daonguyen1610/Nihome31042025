import { Link } from "react-router-dom";
import { ArrowUpRight, type LucideIcon } from "lucide-react";
import { cn } from "@/lib/utils";
import { groupNumber } from "@/lib/numberFormat";

export type StatTileTone = "indigo" | "coral" | "green" | "sky";

const TONE_STYLE: Record<StatTileTone, { borderTop: string; iconBg: string; bar: string }> = {
  indigo: {
    borderTop: "border-t-indigo-500",
    iconBg: "bg-indigo-50 text-indigo-600 ring-indigo-100",
    bar: "bg-gradient-to-r from-indigo-500 to-violet-500",
  },
  coral: {
    borderTop: "border-t-[#D91E36]",
    iconBg: "bg-rose-50 text-[#D91E36] ring-rose-100",
    bar: "bg-gradient-to-r from-[#D91E36] to-[#F97316]",
  },
  green: {
    borderTop: "border-t-emerald-500",
    iconBg: "bg-emerald-50 text-emerald-600 ring-emerald-100",
    bar: "bg-gradient-to-r from-emerald-500 to-teal-500",
  },
  sky: {
    borderTop: "border-t-blue-500",
    iconBg: "bg-blue-50 text-blue-600 ring-blue-100",
    bar: "bg-gradient-to-r from-blue-500 to-cyan-500",
  },
};

/**
 * Luminous Executive KPI card: pure white elevated surface, crisp color-coded top edge,
 * jewel-tinted icon badge, tight tabular figure, and optional gradient progress bar.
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
  const style = TONE_STYLE[tone];

  return (
    <Link
      to={to}
      className={cn(
        "group flex flex-col justify-between rounded-xl border border-border/80 border-t-[3px] bg-card px-4 py-3.5 shadow-[0_2px_10px_-3px_rgba(15,23,42,0.07)] transition-all duration-150 hover:-translate-y-0.5 hover:shadow-[0_8px_20px_-6px_rgba(15,23,42,0.12)] focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring focus-visible:ring-offset-2",
        style.borderTop,
      )}
    >
      <span className="flex items-center justify-between gap-2">
        <span className="flex min-w-0 items-center gap-2.5">
          <span
            className={cn(
              "flex h-8 w-8 shrink-0 items-center justify-center rounded-lg ring-1 ring-inset",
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
