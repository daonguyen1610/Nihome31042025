import { useI18n } from "@/lib/i18n";
import { groupNumber } from "@/lib/numberFormat";
import { cn } from "@/lib/utils";
import type { DepartmentWorkPackageResponse, WorkPackageStatus } from "@/services/adminApi";
import { WorkPackageCard } from "./WorkPackageCard";
import { PACKAGE_STATUS_ICON } from "./useDepartmentWorkPackages";

const COLUMNS: readonly WorkPackageStatus[] = ["Planned", "Active", "Completed", "Cancelled"];

const COLUMN_STYLES: Record<WorkPackageStatus, { surface: string; icon: string; badge: string }> = {
  Planned: {
    surface: "border-t-[3px] border-t-amber-500 border-border/75 bg-amber-50/35",
    icon: "text-amber-600",
    badge: "bg-amber-100/80 text-amber-800",
  },
  Active: {
    surface: "border-t-[3px] border-t-blue-600 border-border/75 bg-blue-50/35",
    icon: "text-blue-600",
    badge: "bg-blue-100/80 text-blue-800",
  },
  Completed: {
    surface: "border-t-[3px] border-t-emerald-600 border-border/75 bg-emerald-50/35",
    icon: "text-emerald-600",
    badge: "bg-emerald-100/80 text-emerald-800",
  },
  Cancelled: {
    surface: "border-t-[3px] border-t-slate-400 border-border/75 bg-slate-100/50",
    icon: "text-slate-500",
    badge: "bg-slate-200/80 text-slate-700",
  },
};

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
        const StatusIcon = PACKAGE_STATUS_ICON[status];
        const colStyle = COLUMN_STYLES[status];
        return (
          <section
            key={status}
            aria-labelledby={`wp-board-${status}`}
            className={cn(
              "min-w-0 shrink-0 basis-[85%] snap-start rounded-xl border p-3 sm:min-w-72 sm:flex-1 sm:basis-0",
              colStyle.surface,
              // A lone column would stretch its cards across the whole panel.
              columns.length === 1 && "sm:max-w-md",
            )}
          >
            <h2
              id={`wp-board-${status}`}
              className="flex items-center justify-between gap-2 px-1 text-[13.5px] font-semibold tracking-tight text-foreground"
            >
              <span className="flex items-center gap-2">
                <StatusIcon className={cn("h-4 w-4", colStyle.icon)} aria-hidden="true" />
                {t(`workPackages.status.${status}`)}
              </span>
              <span
                className={cn(
                  "rounded-full px-2 py-0.5 font-mono text-[11px] font-semibold tabular-nums",
                  colStyle.badge,
                )}
              >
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
