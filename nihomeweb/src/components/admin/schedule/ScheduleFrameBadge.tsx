import { useI18n } from "@/lib/i18n";
import { needsScheduleAction } from "@/lib/scheduleFrame";
import { cn } from "@/lib/utils";
import type { ScheduleFrameResponse } from "@/services/admin/types/operationalProjects";

/** Says in words how a task sits against its master-schedule item; nothing when it is inside. */
export function ScheduleFrameBadge({
  frame,
  className,
}: {
  frame: ScheduleFrameResponse | null | undefined;
  className?: string;
}) {
  const { t } = useI18n();
  if (!frame) return null;
  const labels = [
    frame.overrunState !== "Inside" &&
      t(`scheduleFrame.state.${frame.overrunState}`, { days: frame.daysOver }),
    frame.startsBeforeItem && t("scheduleFrame.startsBeforeItem"),
  ].filter(Boolean);
  if (labels.length === 0) return null;
  return (
    <span
      className={cn(
        "inline-block text-xs font-medium",
        needsScheduleAction(frame) ? "text-destructive" : "text-amber-700 dark:text-amber-400",
        className,
      )}
    >
      {labels.join(" · ")}
    </span>
  );
}
