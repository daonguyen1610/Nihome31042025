import { useEffect, useState } from "react";
import { ReasonDialog } from "@/components/admin/ReasonDialog";
import { Button } from "@/components/ui/button";
import { useUiError } from "@/hooks/useUiError";
import { formatDate, formatDateTime } from "@/lib/displaySettings";
import { useI18n } from "@/lib/i18n";
import { needsScheduleAction, OVERRUN_REASON_MAX_LENGTH } from "@/lib/scheduleFrame";
import type {
  ScheduleFrameResponse,
  ScheduleOverrunResponse,
} from "@/services/admin/types/operationalProjects";

/**
 * What a task needs when it sits outside its master-schedule item, then who explained earlier
 * overruns and why. Reloads when `version` changes and shows nothing when there is nothing to say.
 */
export function ScheduleOverrunHistory({
  frame,
  source,
  load,
  version,
  onExplain,
}: {
  frame: ScheduleFrameResponse | null | undefined;
  source: "workTask" | "designTask";
  load: () => Promise<ScheduleOverrunResponse[]>;
  version: string;
  /** Saves a reason without moving a date; absent for someone who may not edit the task. */
  onExplain?: (reason: string) => void;
}) {
  const { t, lang } = useI18n();
  const uiError = useUiError();
  const [rows, setRows] = useState<ScheduleOverrunResponse[]>([]);
  const [error, setError] = useState<string | null>(null);
  const [explaining, setExplaining] = useState(false);

  useEffect(() => {
    let current = true;
    load().then(
      (items) => current && (setRows(items), setError(null)),
      (cause) => current && setError(uiError(cause, t("scheduleOverrun.history.loadFailed"))),
    );
    return () => {
      current = false;
    };
    // `load` is rebuilt on every render; `version` says when the data changed.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [version]);

  const action = needsScheduleAction(frame);
  if (!action && !error && rows.length === 0) return null;
  const day = (value: string) => formatDate(value, lang);

  return (
    <section aria-label={t("scheduleOverrun.history.title")} className="space-y-2">
      {action && frame && (
        <p role="alert" className="text-sm text-destructive">
          {t("scheduleFrame.window", {
            wbs: frame.wbsCode,
            start: day(frame.itemStart),
            end: day(frame.itemEnd),
          })}
          . {t(`scheduleFrame.nextStep.${source}`)}
        </p>
      )}
      {onExplain && frame?.overrunState === "OverrunUnexplained" && (
        <>
          <Button
            type="button"
            variant="outline"
            className="min-h-11"
            onClick={() => setExplaining(true)}
          >
            {t("scheduleOverrun.dialogTitle")}
          </Button>
          <ReasonDialog
            open={explaining}
            title={t("scheduleOverrun.dialogTitle")}
            label={t("scheduleOverrun.reasonLabel")}
            placeholder={t("scheduleOverrun.reasonPlaceholder")}
            confirmLabel={t("scheduleOverrun.confirm")}
            maxLength={OVERRUN_REASON_MAX_LENGTH}
            onCancel={() => setExplaining(false)}
            onConfirm={(reason) => {
              setExplaining(false);
              onExplain(reason);
            }}
          />
        </>
      )}
      <h3 className="text-sm font-semibold">{t("scheduleOverrun.history.title")}</h3>
      {error && <p className="text-sm text-destructive">{error}</p>}
      <ul className="space-y-2">
        {rows.map((row) => (
          <li key={row.id} className="rounded-md border border-border px-3 py-2 text-sm">
            <p className="font-medium text-foreground">
              {t("scheduleOverrun.history.row", {
                wbs: row.wbsCode,
                itemEnd: day(row.itemEnd),
                taskEnd: day(row.taskEnd),
                days: row.daysOver,
              })}
            </p>
            <p className="text-muted-foreground">
              {row.recordedByName} · {formatDateTime(row.recordedAt)}
            </p>
            <p className="mt-1 whitespace-pre-wrap break-words text-foreground">{row.reason}</p>
          </li>
        ))}
      </ul>
    </section>
  );
}
