import { formatDate } from "@/lib/displaySettings";
import { useI18n } from "@/lib/i18n";
import type { ScheduleFrameWarning } from "@/services/admin/types/operationalProjects";

/**
 * Open tasks that sit outside their item in a schedule version. It is shown open before the version is
 * submitted or approved; a published version keeps the list as recorded and starts closed.
 */
export function ScheduleLinkedTaskWarnings({
  warnings,
  recorded,
}: {
  warnings: ScheduleFrameWarning[];
  recorded: boolean;
}) {
  const { t, lang } = useI18n();
  return (
    <details
      open={!recorded}
      className="rounded-md border border-warning/40 bg-warning-soft px-3 py-2 text-sm text-warning-strong"
    >
      <summary className="cursor-pointer font-medium">
        {t("scheduleOverrun.publishWarnings.title", { count: warnings.length })}
      </summary>
      {recorded && <p className="mt-1">{t("scheduleOverrun.publishWarnings.snapshot")}</p>}
      <ul className="mt-1 max-h-60 list-disc space-y-0.5 overflow-y-auto pl-5">
        {warnings.map((warning) => (
          <li key={`${warning.source}-${warning.taskId}`} className="break-words">
            {t("scheduleOverrun.publishWarnings.row", {
              wbs: warning.wbsCode,
              source: t(`scheduleFrame.source.${warning.source}`),
              task: warning.reference,
              start: formatDate(warning.taskStart, lang),
              end: formatDate(warning.taskEnd, lang),
            })}
          </li>
        ))}
      </ul>
    </details>
  );
}
