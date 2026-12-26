import { Link, useLocation } from "react-router-dom";
import { AlertTriangle, CalendarDays } from "lucide-react";
import { PersonChip } from "@/components/admin/PersonChip";
import { Progress } from "@/components/ui/progress";
import { formatDate } from "@/lib/displaySettings";
import { useI18n } from "@/lib/i18n";
import { groupNumber } from "@/lib/numberFormat";
import type { DepartmentWorkPackageResponse } from "@/services/adminApi";
import { StatusPill } from "@/components/admin/StatusPill";
import { statusTone } from "./useDepartmentWorkPackages";

/**
 * One work package on the list. On the board the column already names the status,
 * so the card leaves its status badge out.
 */
export function WorkPackageCard({
  item,
  showStatus = true,
}: {
  item: DepartmentWorkPackageResponse;
  showStatus?: boolean;
}) {
  const { t, lang } = useI18n();
  const location = useLocation();
  const tasks = item.tasks.filter((task) => task.status !== "Disabled");
  const overdueTasks = tasks.filter((task) => task.isOverdue).length;
  // On the board the column title is the h2.
  const Heading = showStatus ? "h2" : "h3";
  return (
    <Link
      data-testid="work-package-card"
      to={`/admin/work-packages/${item.id}${location.search}`}
      state={{ workPackageListPath: location.pathname }}
      className="flex h-full min-w-0 flex-col gap-2 rounded-lg border border-border/80 bg-card p-3 text-left transition-colors hover:border-info/50 hover:bg-workspace/60 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring focus-visible:ring-offset-2"
    >
      <div>
        <Heading className="text-sm font-semibold leading-5 [overflow-wrap:anywhere]">
          {item.name}
        </Heading>
        <p className="mt-1 text-xs text-muted-foreground [overflow-wrap:anywhere]">
          <span className="font-mono text-foreground/80" data-testid="work-package-code">
            {item.code}
          </span>
          {" · "}
          {item.kind === "Internal"
            ? t("workPackages.kind.Internal")
            : `${item.operationalProjectCode} · ${item.operationalProjectName}`}
        </p>
      </div>
      {(showStatus || item.isOverdue) && (
        <div className="flex flex-wrap items-center gap-x-3 gap-y-1">
          {showStatus && (
            <StatusPill tone={statusTone[item.status]}>
              {t(`workPackages.status.${item.status}`)}
            </StatusPill>
          )}
          {item.isOverdue && (
            <StatusPill tone="late">
              <span title={t("workPackages.overdue.help")}>
                {(item.overdueDays ?? 0) === 1
                  ? t("workPackages.overdue.badgeOne")
                  : t("workPackages.overdue.badge", { count: item.overdueDays ?? 0 })}
              </span>
            </StatusPill>
          )}
        </div>
      )}
      <div className="flex flex-wrap items-center gap-x-3 gap-y-1.5 text-xs text-muted-foreground">
        <span className="min-w-0 break-words">{t(item.departmentLabelKey)}</span>
        <span className="inline-flex min-w-0 items-center" title={t("workPackages.field.assigner")}>
          <span className="sr-only">{t("workPackages.field.assigner")}: </span>
          <PersonChip name={item.leadUserName} size="xs" />
        </span>
        {item.plannedEnd && (
          <span
            className="inline-flex items-center gap-1 font-mono tabular-nums"
            title={t("workPackages.field.end")}
          >
            <CalendarDays className="h-3.5 w-3.5 shrink-0" aria-hidden="true" />
            <span className="sr-only">{t("workPackages.field.end")}: </span>
            <span>{formatDate(item.plannedEnd, lang, { timeZone: "UTC" })}</span>
          </span>
        )}
      </div>
      <div className="mt-auto pt-1">
        <div className="flex flex-wrap items-center justify-between gap-x-3 gap-y-1 text-xs text-muted-foreground">
          <span>
            {groupNumber(tasks.length)}{" "}
            {t(tasks.length === 1 ? "workPackages.card.task" : "workPackages.card.tasks")}
          </span>
          {overdueTasks > 0 && (
            <span className="inline-flex items-center gap-1 font-semibold text-danger-strong">
              <AlertTriangle className="h-3.5 w-3.5 shrink-0" aria-hidden="true" />
              {groupNumber(overdueTasks)} {t("workPackages.card.overdue")}
            </span>
          )}
          <strong className="ml-auto font-mono tabular-nums text-foreground">
            {item.progressPercent}%
          </strong>
        </div>
        <Progress
          value={item.progressPercent}
          aria-label={t("workPackages.progress.percent")}
          className="mt-1.5 h-1.5"
        />
      </div>
    </Link>
  );
}
