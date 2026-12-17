import { useI18n } from "@/lib/i18n";
import { groupNumber } from "@/lib/numberFormat";
import { cn } from "@/lib/utils";
import type { DepartmentWorkPackageResponse, WorkPackageStatus } from "@/services/adminApi";
import { WorkPackageCard } from "./WorkPackageCard";
import { StatusPill } from "@/components/admin/StatusPill";
import { statusTone } from "./useDepartmentWorkPackages";

const COLUMNS: readonly WorkPackageStatus[] = ["Planned", "Active", "Completed", "Cancelled"];

/** Late packages first, then the earliest planned end; a package without an end goes last. */
function byUrgency(a: DepartmentWorkPackageResponse, b: DepartmentWorkPackageResponse) {
  return (
    Number(b.isOverdue) - Number(a.isOverdue) ||
    (b.overdueDays ?? 0) - (a.overdueDays ?? 0) ||
    (a.plannedEnd ?? "9999").localeCompare(b.plannedEnd ?? "9999")
  );
}

/**
 * The work packages of the page, one column per status. Moving a package between
 * columns is a business step with its own checks, so the board only shows where
 * each one stands and opens it.
 */
export function WorkPackageBoard({
  rows,
  statusFilter,
}: {
  rows: DepartmentWorkPackageResponse[];
  statusFilter: string;
}) {
  const { t } = useI18n();
  // A status filter leaves one column. A cancelled package is history: its column
  // appears only when there is one to show.
  const columns = COLUMNS.map((status) => ({
    status,
    items: rows.filter((row) => row.status === status).sort(byUrgency),
  })).filter(({ status, items }) =>
    statusFilter ? status === statusFilter : status !== "Cancelled" || items.length > 0,
  );
  // `relative` keeps the cards' absolute sr-only text inside the scroll area, not widening the page.
  return (
    <div
      role="region"
      tabIndex={0}
      aria-label={t("workPackages.board.label")}
      className="relative flex snap-x snap-mandatory gap-3.5 overflow-x-auto p-3.5 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-inset focus-visible:ring-ring sm:snap-none"
    >
      {columns.map(({ status, items }) => {
        return (
          <section
            key={status}
            aria-labelledby={`wp-board-${status}`}
            className={cn(
              "min-w-0 shrink-0 basis-[85%] snap-start rounded-xl border border-border/75 bg-muted/30 p-3 sm:min-w-72 sm:flex-1 sm:basis-0",
              // A lone column would stretch its cards across the whole panel.
              columns.length === 1 && "sm:max-w-md",
            )}
          >
            <h2 id={`wp-board-${status}`} className="flex items-center justify-between gap-2 px-1">
              <StatusPill tone={statusTone[status]}>
                {t(`workPackages.status.${status}`)}
              </StatusPill>
              <span className="font-mono text-xs font-medium tabular-nums text-muted-foreground">
                {groupNumber(items.length)}
              </span>
            </h2>
            {items.length === 0 ? (
              <p className="mt-3 rounded-lg border border-dashed border-border/75 bg-card/60 px-3 py-5 text-center text-xs text-muted-foreground">
                {t("workPackages.board.emptyColumn")}
              </p>
            ) : (
              <ul className="mt-3 space-y-2.5">
                {items.map((item) => (
                  <li key={item.id}>
                    <WorkPackageCard item={item} showStatus={false} />
                  </li>
                ))}
              </ul>
            )}
          </section>
        );
      })}
    </div>
  );
}
