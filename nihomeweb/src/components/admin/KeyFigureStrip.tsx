import type { ReactNode } from "react";
import { cn } from "@/lib/utils";
import { groupNumber } from "@/lib/numberFormat";

export interface KeyFigureItem {
  label: string;
  value: ReactNode;
  note?: ReactNode;
  valueClassName?: string;
  testId?: string;
}

/**
 * Quiet bordered strip of key figures from DESIGN.md ("Record detail" and "Project overview").
 * Flat white surface, 1px rules between figures, tabular numerals.
 */
export function KeyFigureStrip({
  items,
  columns,
  className,
}: {
  items: KeyFigureItem[];
  columns?: 2 | 3 | 4;
  className?: string;
}) {
  const count = columns ?? Math.min(Math.max(items.length, 2), 4);
  const gridClass =
    count === 2
      ? "sm:grid-cols-2"
      : count === 3
        ? "sm:grid-cols-3"
        : "sm:grid-cols-2 xl:grid-cols-4";

  return (
    <dl
      className={cn(
        "erp-surface grid divide-y divide-border/80 rounded-xl border border-border/80 bg-card sm:divide-x sm:divide-y-0",
        gridClass,
        className,
      )}
    >
      {items.map((item) => (
        <div
          key={item.label}
          className="flex min-w-0 flex-col justify-between gap-1 px-4 py-3"
          data-testid={item.testId}
        >
          <dt className="text-xs font-medium text-muted-foreground">{item.label}</dt>
          <dd
            className={cn(
              "break-words text-lg font-semibold leading-snug tracking-[-0.02em] tabular-nums text-foreground",
              item.valueClassName,
            )}
          >
            {typeof item.value === "number" ? groupNumber(item.value) : item.value}
          </dd>
          {/* Only dt and dd may sit inside a definition list group. */}
          {item.note ? <dd className="text-xs text-muted-foreground">{item.note}</dd> : null}
        </div>
      ))}
    </dl>
  );
}
