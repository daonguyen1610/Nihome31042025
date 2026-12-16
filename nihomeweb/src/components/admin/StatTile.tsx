import { Link } from "react-router-dom";
import { ArrowUpRight, type LucideIcon } from "lucide-react";
import { cn } from "@/lib/utils";
import { groupNumber } from "@/lib/numberFormat";

export type StatTileTone = "indigo" | "coral" | "green" | "sky";

const TONE_ACCENT: Record<StatTileTone, string> = {
  indigo: "text-foreground/75",
  coral: "text-primary",
  green: "text-success-strong",
  sky: "text-info-strong",
};

/**
 * Architectural flat KPI cell (Procore / Odoo / DESIGN.md): white paper on desk,
 * crisp 1px rule, restrained icon tone, bold tabular figure, zero candy gradients.
 */
export function StatTile({
  tone,
  icon: Icon,
  label,
  value,
  to,
}: {
  tone: StatTileTone;
  icon: LucideIcon;
  label: string;
  value: number | string;
  to: string;
}) {
  return (
    <Link
      to={to}
      className={cn(
        "group flex flex-col justify-between rounded-lg border border-border bg-card px-4 py-3.5 transition-colors duration-150 hover:border-foreground/25 hover:bg-muted/20 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring focus-visible:ring-offset-2",
      )}
    >
      <span className="flex items-center justify-between gap-2">
        <span className="flex min-w-0 items-center gap-2">
          <Icon
            className={cn("h-4 w-4 shrink-0", TONE_ACCENT[tone])}
            strokeWidth={1.75}
            aria-hidden
          />
          <span className="truncate text-xs font-medium text-muted-foreground">{label}</span>
        </span>
        <ArrowUpRight
          className="h-3.5 w-3.5 shrink-0 text-muted-foreground/50 transition-transform duration-150 group-hover:-translate-y-0.5 group-hover:translate-x-0.5 group-hover:text-foreground"
          aria-hidden
        />
      </span>
      <span className="mt-2.5 block break-words text-2xl font-bold leading-none tracking-tight tabular-nums text-foreground sm:text-[1.75rem]">
        {typeof value === "number" ? groupNumber(value) : value}
      </span>
    </Link>
  );
}
