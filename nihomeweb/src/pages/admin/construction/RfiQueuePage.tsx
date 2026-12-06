import { useCallback, useEffect, useState } from "react";
import AdminLayout from "@/components/layout/AdminLayout";
import { Button } from "@/components/ui/button";
import { Label } from "@/components/ui/label";
import { PageEmpty, PageError, PageLoading } from "@/components/PageState";
import { useToast } from "@/hooks/use-toast";
import { useUiError } from "@/hooks/useUiError";
import { formatDate } from "@/lib/displaySettings";
import { useI18n } from "@/lib/i18n";
import {
  rfisApi,
  type PermitDesignQueueItem,
  type RfiQueueItem,
  type RfiResponder,
} from "@/services/rfisApi";

const selectClass =
  "flex h-10 w-full rounded-md border border-input bg-background px-3 py-2 text-sm ring-offset-background focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring";

/**
 * Góp ý v2 §7 câu 3: an RFI sent to Thiết kế without a named person waits here until the design
 * department head assigns someone. The head may be outside the project team. Design tasks that
 * Pháp lý raised for an authority request (QT-04 bước 4) wait here the same way.
 */
export function RfiQueuePage() {
  const { t, lang } = useI18n();
  const uiError = useUiError();
  const { toast } = useToast();
  const [items, setItems] = useState<RfiQueueItem[]>([]);
  const [designers, setDesigners] = useState<RfiResponder[]>([]);
  const [choice, setChoice] = useState<Record<number, number>>({});
  const [tasks, setTasks] = useState<PermitDesignQueueItem[]>([]);
  const [taskChoice, setTaskChoice] = useState<Record<number, number>>({});
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [actionError, setActionError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  const load = useCallback(async () => {
    setLoading(true);
    setError(null);
    try {
      const [queue, people, permitTasks] = await Promise.all([
        rfisApi.queue(),
        rfisApi.designers(),
        rfisApi.permitDesignQueue(),
      ]);
      setItems(queue.data);
      setDesigners(people.data);
      setTasks(permitTasks.data);
    } catch (cause) {
      setError(uiError(cause));
    } finally {
      setLoading(false);
    }
  }, [uiError]);
  useEffect(() => {
    void load();
  }, [load]);

  async function assign(item: RfiQueueItem) {
    const userId = choice[item.id];
    if (!userId) return;
    setBusy(true);
    setActionError(null);
    try {
      await rfisApi.assign(item.id, userId, item.rowVersion);
      setItems((rows) => rows.filter((x) => x.id !== item.id));
      toast({ title: t("rfis.queue.assigned") });
    } catch (cause) {
      setActionError(uiError(cause));
    } finally {
      setBusy(false);
    }
  }

  async function assignTask(item: PermitDesignQueueItem) {
    const userId = taskChoice[item.taskId];
    if (!userId) return;
    setBusy(true);
    setActionError(null);
    try {
      await rfisApi.assignPermitDesign(item.taskId, userId, item.rowVersion);
      setTasks((rows) => rows.filter((x) => x.taskId !== item.taskId));
      toast({ title: t("rfis.queue.taskAssigned") });
    } catch (cause) {
      setActionError(uiError(cause));
    } finally {
      setBusy(false);
    }
  }

  return (
    <AdminLayout>
      <div className="space-y-4" data-testid="rfi-queue-page">
        <header>
          <h1 className="text-2xl font-semibold">{t("rfis.queue.pageTitle")}</h1>
        </header>
        {actionError ? (
          <p role="alert" className="text-sm text-danger-strong">
            {actionError}
          </p>
        ) : null}
        {loading ? (
          <PageLoading />
        ) : error ? (
          <PageError message={error} onRetry={() => void load()} />
        ) : (
          <>
            <section className="space-y-3">
              <h2 className="text-lg font-semibold">{t("rfis.queue.title")}</h2>
              <p className="text-sm text-muted-foreground">{t("rfis.queue.description")}</p>
              {items.length === 0 ? (
                <PageEmpty message={t("rfis.queue.empty")} />
              ) : (
                <ul className="space-y-3">
                  {items.map((item) => (
                    <li key={item.id} className="space-y-3 rounded-lg border p-4">
                      <div>
                        <p className="font-medium">
                          {item.projectCode} · {item.code} · {item.subject}
                        </p>
                        <p className="text-sm text-muted-foreground">
                          {t("rfis.queue.meta", {
                            workItem: item.workItem,
                            requester: item.requestedByName,
                            date: formatDate(item.requiredBy, lang, { timeZone: "UTC" }),
                          })}
                        </p>
                      </div>
                      <div className="flex flex-col gap-2 sm:flex-row sm:items-end">
                        <div className="space-y-1.5 sm:w-80">
                          <Label htmlFor={`rfi-queue-${item.id}`}>{t("rfis.queue.assignTo")}</Label>
                          <select
                            id={`rfi-queue-${item.id}`}
                            className={selectClass}
                            value={choice[item.id] ?? ""}
                            onChange={(e) =>
                              setChoice((x) => ({ ...x, [item.id]: Number(e.target.value) }))
                            }
                          >
                            <option value="">{t("rfis.choose")}</option>
                            {designers.map((person) => (
                              <option key={person.userId} value={person.userId}>
                                {person.position
                                  ? `${person.name} · ${person.position}`
                                  : person.name}
                              </option>
                            ))}
                          </select>
                        </div>
                        <Button
                          disabled={busy || !choice[item.id]}
                          onClick={() => void assign(item)}
                        >
                          {t("rfis.queue.assign")}
                        </Button>
                      </div>
                    </li>
                  ))}
                </ul>
              )}
            </section>
            <section className="space-y-3">
              <h2 className="text-lg font-semibold">{t("rfis.queue.taskTitle")}</h2>
              <p className="text-sm text-muted-foreground">{t("rfis.queue.taskDescription")}</p>
              {tasks.length === 0 ? (
                <PageEmpty message={t("rfis.queue.taskEmpty")} />
              ) : (
                <ul className="space-y-3">
                  {tasks.map((item) => (
                    <li key={item.taskId} className="space-y-3 rounded-lg border p-4">
                      <div>
                        <p className="font-medium">
                          {item.projectCode} · {item.title}
                        </p>
                        <p className="whitespace-pre-line text-sm text-muted-foreground">
                          {item.request}
                        </p>
                        <p className="text-sm text-muted-foreground">
                          {t("rfis.queue.taskDue", {
                            date: formatDate(item.dueDate, lang, { timeZone: "UTC" }),
                          })}
                        </p>
                      </div>
                      <div className="flex flex-col gap-2 sm:flex-row sm:items-end">
                        <div className="space-y-1.5 sm:w-80">
                          <Label htmlFor={`permit-task-${item.taskId}`}>
                            {t("rfis.queue.assignTo")}
                          </Label>
                          <select
                            id={`permit-task-${item.taskId}`}
                            className={selectClass}
                            value={taskChoice[item.taskId] ?? ""}
                            onChange={(e) =>
                              setTaskChoice((x) => ({
                                ...x,
                                [item.taskId]: Number(e.target.value),
                              }))
                            }
                          >
                            <option value="">{t("rfis.choose")}</option>
                            {designers.map((person) => (
                              <option key={person.userId} value={person.userId}>
                                {person.position
                                  ? `${person.name} · ${person.position}`
                                  : person.name}
                              </option>
                            ))}
                          </select>
                        </div>
                        <Button
                          disabled={busy || !taskChoice[item.taskId]}
                          onClick={() => void assignTask(item)}
                        >
                          {t("rfis.queue.assign")}
                        </Button>
                      </div>
                    </li>
                  ))}
                </ul>
              )}
            </section>
          </>
        )}
      </div>
    </AdminLayout>
  );
}
