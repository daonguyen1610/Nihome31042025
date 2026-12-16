import { Link, useLocation } from "react-router-dom";
import {
  AlertTriangle,
  BriefcaseBusiness,
  Building2,
  CalendarDays,
  ChevronRight,
  ListChecks,
  Users,
} from "lucide-react";
import { PersonChip } from "@/components/admin/PersonChip";
import { Badge } from "@/components/ui/badge";
import { Progress } from "@/components/ui/progress";
import { formatDate } from "@/lib/displaySettings";
import { useI18n } from "@/lib/i18n";
import { groupNumber } from "@/lib/numberFormat";
import { cn } from "@/lib/utils";
import type { DepartmentWorkPackageResponse } from "@/services/adminApi";
import { PACKAGE_STATUS_ICON, statusTone } from "./useDepartmentWorkPackages";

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
  const PackageStatusIcon = PACKAGE_STATUS_ICON[item.status];
  // On the board the column title is the h2.
  const Heading = showStatus ? "h2" : "h3";
  return (
    <Link
      data-testid="work-package-card"
      to={`/admin/work-packages/${item.id}${location.search}`}
      state={{ workPackageListPath: location.pathname }}
      className="group flex h-full min-w-0 flex-col rounded-xl border border-border/80 bg-card p-4 text-left shadow-[0_1px_4px_rgba(15,23,42,0.05)] transition-all hover:border-blue-300 hover:shadow-[0_4px_12px_-2px_rgba(37,99,235,0.14)] focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring focus-visible:ring-offset-2"
    >
      <div className="flex items-start justify-between gap-2">
        <div className="flex min-w-0 flex-wrap items-center gap-2">
          <Badge
            variant="outline"
            className="whitespace-nowrap border-blue-200/80 bg-blue-50/70 font-mono text-[11.5px] font-medium tabular-nums text-blue-700"
            data-testid="work-package-code"
          >
            {item.code}
          </Badge>
          {showStatus && (
            <Badge className={cn("whitespace-nowrap", statusTone[item.status])} variant="outline">
              <PackageStatusIcon className="mr-1 h-3.5 w-3.5" aria-hidden="true" />
              {t(`workPackages.status.${item.status}`)}
            </Badge>
          )}
          {item.isOverdue && (
            <Badge
              className="border-destructive/20 bg-destructive/10 text-destructive"
              variant="outline"
              title={t("workPackages.overdue.help")}
            >
              <AlertTriangle className="mr-1 h-3.5 w-3.5" aria-hidden="true" />
              {(item.overdueDays ?? 0) === 1
                ? t("workPackages.overdue.badgeOne")
                : t("workPackages.overdue.badge", { count: item.overdueDays ?? 0 })}
            </Badge>
          )}
        </div>
        <ChevronRight
          className="mt-0.5 h-4 w-4 shrink-0 text-muted-foreground transition-transform group-hover:translate-x-0.5"
          aria-hidden="true"
        />
      </div>
      <Heading className="mt-3 text-base font-semibold leading-6 [overflow-wrap:anywhere]">
        {item.name}
      </Heading>
      <p className="mt-1 flex items-start gap-1.5 text-sm text-muted-foreground">
        {item.kind === "Internal" ? (
          <BriefcaseBusiness className="mt-0.5 h-4 w-4 shrink-0" aria-hidden="true" />
        ) : (
          <Building2 className="mt-0.5 h-4 w-4 shrink-0" aria-hidden="true" />
        )}
        <span className="line-clamp-2">
          {item.kind === "Internal"
            ? t("workPackages.kind.Internal")
            : `${item.operationalProjectCode} · ${item.operationalProjectName}`}
        </span>
      </p>
      <div className="mt-3 flex flex-wrap items-center gap-x-3 gap-y-1.5 text-xs text-muted-foreground">
        <span className="inline-flex min-w-0 items-center gap-1">
          <Users className="h-3.5 w-3.5 shrink-0" aria-hidden="true" />
          <span className="truncate">{t(item.departmentLabelKey)}</span>
        </span>
        <span className="inline-flex min-w-0 items-center" title={t("workPackages.field.assigner")}>
          <span className="sr-only">{t("workPackages.field.assigner")}: </span>
          <PersonChip name={item.leadUserName} size="xs" />
        </span>
        {item.plannedEnd && (
          <span
            className="inline-flex items-center gap-1 font-mono"
            title={t("workPackages.field.end")}
          >
            <CalendarDays className="h-3.5 w-3.5 shrink-0" aria-hidden="true" />
            <span className="sr-only">{t("workPackages.field.end")}: </span>
            <span>{formatDate(item.plannedEnd, lang, { timeZone: "UTC" })}</span>
          </span>
        )}
      </div>
      <div className="mt-auto border-t border-border/70 pt-3">
        <div className="flex flex-wrap items-center justify-between gap-x-3 gap-y-1">
          <div className="flex flex-wrap items-center gap-x-3 gap-y-1 text-xs text-muted-foreground">
            <span className="inline-flex items-center gap-1">
              <ListChecks className="h-3.5 w-3.5 shrink-0" aria-hidden="true" />
              {groupNumber(tasks.length)}{" "}
              {t(tasks.length === 1 ? "workPackages.card.task" : "workPackages.card.tasks")}
            </span>
            {overdueTasks > 0 && (
              <span className="inline-flex items-center gap-1 font-medium text-destructive">
                <AlertTriangle className="h-3.5 w-3.5 shrink-0" aria-hidden="true" />
                {groupNumber(overdueTasks)} {t("workPackages.card.overdue")}
              </span>
            )}
          </div>
          <strong className="font-mono text-sm tabular-nums text-blue-700">
            {item.progressPercent}%
          </strong>
        </div>
        <Progress value={item.progressPercent} className="mt-2 h-1.5" />
      </div>
    </Link>
  );
}
