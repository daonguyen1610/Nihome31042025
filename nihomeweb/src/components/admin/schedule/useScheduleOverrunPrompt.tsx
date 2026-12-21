import { useState } from "react";
import { ReasonDialog } from "@/components/admin/ReasonDialog";
import { formatDate } from "@/lib/displaySettings";
import { useI18n } from "@/lib/i18n";
import { OVERRUN_REASON_MAX_LENGTH, overrunParams, type OverrunParams } from "@/lib/scheduleFrame";

interface Pending {
  params: OverrunParams;
  answer: (reason: string | null) => void;
}

/**
 * Saves a task and, when the server asks for an overrun explanation, asks for it and saves again.
 * `withReason` resolves null when the user cancels; other failures are thrown as usual.
 */
export function useScheduleOverrunPrompt() {
  const { t, lang } = useI18n();
  const [pending, setPending] = useState<Pending | null>(null);

  const withReason = async <T,>(save: (reason?: string) => Promise<T>): Promise<T | null> => {
    try {
      return await save();
    } catch (cause) {
      const params = overrunParams(cause);
      if (!params) throw cause;
      const reason = await new Promise<string | null>((answer) => setPending({ params, answer }));
      return reason === null ? null : save(reason);
    }
  };

  const close = (reason: string | null) => {
    pending?.answer(reason);
    setPending(null);
  };
  const params = pending?.params;
  const dialog = (
    <ReasonDialog
      open={Boolean(pending)}
      title={t("scheduleOverrun.dialogTitle")}
      label={t("scheduleOverrun.reasonLabel")}
      placeholder={t("scheduleOverrun.reasonPlaceholder")}
      confirmLabel={t("scheduleOverrun.confirm")}
      maxLength={OVERRUN_REASON_MAX_LENGTH}
      description={
        params && (
          <div className="space-y-1 text-sm text-muted-foreground">
            <p>
              {t("scheduleOverrun.details", {
                wbs: params.wbsCode,
                itemEnd: formatDate(params.itemEnd, lang),
                taskEnd: formatDate(params.taskEnd, lang),
                days: params.daysOver,
              })}
            </p>
            {params.contractDaysOver > 0 && (
              <p className="text-destructive">
                {t("scheduleOverrun.contractWarning", { days: params.contractDaysOver })}
              </p>
            )}
          </div>
        )
      }
      onCancel={() => close(null)}
      onConfirm={close}
    />
  );
  return { withReason, dialog };
}
