import type { ReactNode } from "react";
import { groupNumber } from "@/lib/numberFormat";

/** Consistent, readable construction totals without decorative status colors. */
export default function ConstructionStatTile({
  label,
  value,
  icon,
  note,
  testId,
}: {
  label: string;
  value: ReactNode;
  icon?: ReactNode;
  note?: ReactNode;
  testId?: string;
}) {
  return (
    <div
      className="erp-surface erp-surface-interactive min-w-0 rounded-xl border border-border/80 bg-card p-4"
      data-testid={testId}
    >
      <div className="flex items-start justify-between gap-2 text-xs font-medium text-muted-foreground">
        <span>{label}</span>
        {icon ? (
          <span
            aria-hidden
            className="flex h-7 w-7 shrink-0 items-center justify-center rounded-lg bg-workspace text-muted-foreground ring-1 ring-inset ring-border/70 [&>svg]:h-3.5 [&>svg]:w-3.5"
          >
            {icon}
          </span>
        ) : null}
      </div>
      <div className="mt-2 font-mono text-2xl font-semibold tracking-tight tabular-nums text-foreground">
        {typeof value === "number" ? groupNumber(value) : value}
      </div>
      {note ? <p className="mt-1 text-xs text-muted-foreground">{note}</p> : null}
    </div>
  );
}
