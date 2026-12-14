import { useEffect, useState } from "react";
import { useUiError } from "@/hooks/useUiError";
import { formatDateTime } from "@/lib/displaySettings";
import { useI18n } from "@/lib/i18n";
import { TASK_PRIORITY_KEYS, type TaskPriority } from "@/lib/taskPriority";
import type { TaskPriorityChangeResponse } from "@/services/admin/types/taskPriority";

/** Who changed the priority, from what to what, when and why. Reloads when `version` changes. */
export function TaskPriorityHistory({
  load,
  version,
}: {
  load: () => Promise<TaskPriorityChangeResponse[]>;
  version: string;
}) {
  const { t } = useI18n();
  const uiError = useUiError();
  const [changes, setChanges] = useState<TaskPriorityChangeResponse[] | null>(null);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    let current = true;
    load().then(
      (items) => current && (setChanges(items), setError(null)),
      (cause) => current && setError(uiError(cause)),
    );
    return () => {
      current = false;
    };
    // `load` is rebuilt on every render; `version` says when the data changed.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [version]);

  const level = (priority: string) => t(TASK_PRIORITY_KEYS[priority as TaskPriority]);

  return (
    <section aria-label={t("taskPriority.history.title")} className="space-y-2">
      <h3 className="text-sm font-semibold">{t("taskPriority.history.title")}</h3>
      {error && <p className="text-sm text-destructive">{error}</p>}
      {!error && changes?.length === 0 && (
        <p className="text-sm text-muted-foreground">{t("taskPriority.history.empty")}</p>
      )}
      <ul className="space-y-2">
        {changes?.map((change) => (
          <li key={change.id} className="rounded-md border border-border px-3 py-2 text-sm">
            <p className="font-medium text-foreground">
              {t("taskPriority.history.change", {
                from: level(change.fromPriority),
                to: level(change.toPriority),
              })}
            </p>
            <p className="text-muted-foreground">
              {change.changedByName} · {formatDateTime(change.changedAt)}
            </p>
            <p className="mt-1 whitespace-pre-wrap text-foreground">{change.reason}</p>
          </li>
        ))}
      </ul>
    </section>
  );
}
