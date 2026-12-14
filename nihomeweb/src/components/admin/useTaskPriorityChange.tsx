import { useState } from "react";
import { ReasonDialog } from "@/components/admin/ReasonDialog";
import { useI18n } from "@/lib/i18n";
import { TASK_PRIORITY_KEYS, type TaskPriority } from "@/lib/taskPriority";

/**
 * Changing a priority needs a reason but no approval. This asks for the reason in a dialog,
 * then hands the item, the new level and the reason to `save`.
 */
export function useTaskPriorityChange<T extends { priority: TaskPriority }>(
  save: (item: T, priority: TaskPriority, reason: string) => Promise<void>,
) {
  const { t } = useI18n();
  const [pending, setPending] = useState<{ item: T; priority: TaskPriority } | null>(null);

  const request = (item: T, priority: TaskPriority) => {
    if (priority !== item.priority) setPending({ item, priority });
  };

  const reasonDialog = (
    <ReasonDialog
      open={pending !== null}
      title={t("taskPriority.reasonTitle", {
        level: pending ? t(TASK_PRIORITY_KEYS[pending.priority]) : "",
      })}
      confirmLabel={t("taskPriority.reasonConfirm")}
      placeholder={t("taskPriority.reasonHelp")}
      onCancel={() => setPending(null)}
      onConfirm={(reason) => {
        const change = pending;
        setPending(null);
        if (change) void save(change.item, change.priority, reason.trim());
      }}
    />
  );

  return { request, reasonDialog };
}
