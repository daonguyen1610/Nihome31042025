import { ListPagination } from "@/components/admin/ListPagination";
import { constructionProjectPageSize } from "./useConstructionProjectPage";
import { useCallback, useEffect, useState } from "react";
import AdminLayout from "@/components/layout/AdminLayout";
import { Button } from "@/components/ui/button";
import { Label } from "@/components/ui/label";
import { PageHeader } from "@/components/admin/ListLayout";
import { ListSkeleton, PageEmpty, PageError } from "@/components/PageState";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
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
  const [rfiPage, setRfiPage] = useState(1);
  const [taskPage, setTaskPage] = useState(1);
  const [rfiTotal, setRfiTotal] = useState(0);
  const [taskTotal, setTaskTotal] = useState(0);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [actionError, setActionError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  const load = useCallback(async () => {
    setLoading(true);
    setError(null);
    try {
      const [queue, people, permitTasks] = await Promise.all([
        rfisApi.queue(rfiPage),
        rfisApi.designers(),
        rfisApi.permitDesignQueue(taskPage),
      ]);
      setRfiTotal(Number(queue.headers["x-total-count"]) || 0);
      setTaskTotal(Number(permitTasks.headers["x-total-count"]) || 0);
      setItems(queue.data);
      setDesigners(people.data);
      setTasks(permitTasks.data);
    } catch (cause) {
      setError(uiError(cause));
    } finally {
      setLoading(false);
    }
  }, [rfiPage, taskPage, uiError]);
  useEffect(() => {
    void load();
  }, [load]);

  async function assign(item: RfiQueueItem) {
    const userId = choice[item.id];
    if (!userId || busy) return;
    setBusy(true);
    setActionError(null);
    try {
      await rfisApi.assign(item.id, userId, item.rowVersion);
      await load();
      toast({ title: t("rfis.queue.assigned") });
    } catch (cause) {
      setActionError(uiError(cause));
    } finally {
      setBusy(false);
    }
  }

  async function assignTask(item: PermitDesignQueueItem) {
    const userId = taskChoice[item.taskId];
    if (!userId || busy) return;
    setBusy(true);
    setActionError(null);
    try {
      await rfisApi.assignPermitDesign(item.taskId, userId, item.rowVersion);
      await load();
      toast({ title: t("rfis.queue.taskAssigned") });
    } catch (cause) {
      setActionError(uiError(cause));
    } finally {
      setBusy(false);
    }
  }

  return (
    <AdminLayout>
      <div className="space-y-5" data-testid="rfi-queue-page">
        <PageHeader title={t("rfis.queue.pageTitle")} />
        {actionError ? (
          <p role="alert" className="text-sm text-danger-strong">
            {actionError}
          </p>
        ) : null}
        {loading ? (
          <ListSkeleton rows={4} />
        ) : error ? (
          <PageError message={error} onRetry={() => void load()} />
        ) : (
          <>
            <section className="space-y-3">
              <h2 className="text-base font-semibold">{t("rfis.queue.title")}</h2>
              <p className="text-sm text-muted-foreground">{t("rfis.queue.description")}</p>
              {items.length === 0 ? (
                <PageEmpty message={t("rfis.queue.empty")} />
              ) : (
                <ul className="divide-y rounded-xl border bg-card">
                  {items.map((item) => (
                    <li
                      key={item.id}
                      className="min-w-0 space-y-3 px-4 py-3 [overflow-wrap:anywhere]"
                    >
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
                        <div className="min-w-0 space-y-1.5 sm:w-80">
                          <Label htmlFor={`rfi-queue-${item.id}`}>{t("rfis.queue.assignTo")}</Label>
                          <Select
                            value={choice[item.id] ? String(choice[item.id]) : undefined}
                            onValueChange={(value) =>
                              setChoice((x) => ({ ...x, [item.id]: Number(value) }))
                            }
                          >
                            <SelectTrigger id={`rfi-queue-${item.id}`}>
                              <SelectValue placeholder={t("rfis.choose")} />
                            </SelectTrigger>
                            <SelectContent>
                              {designers.map((person) => (
                                <SelectItem key={person.userId} value={String(person.userId)}>
                                  {person.position
                                    ? `${person.name} · ${person.position}`
                                    : person.name}
                                </SelectItem>
                              ))}
                            </SelectContent>
                          </Select>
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
              <ListPagination
                page={rfiPage}
                pageSize={constructionProjectPageSize}
                total={rfiTotal}
                onPageChange={setRfiPage}
              />
            </section>
            <section className="space-y-3">
              <h2 className="text-base font-semibold">{t("rfis.queue.taskTitle")}</h2>
              <p className="text-sm text-muted-foreground">{t("rfis.queue.taskDescription")}</p>
              {tasks.length === 0 ? (
                <PageEmpty message={t("rfis.queue.taskEmpty")} />
              ) : (
                <ul className="divide-y rounded-xl border bg-card">
                  {tasks.map((item) => (
                    <li
                      key={item.taskId}
                      className="min-w-0 space-y-3 px-4 py-3 [overflow-wrap:anywhere]"
                    >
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
                        <div className="min-w-0 space-y-1.5 sm:w-80">
                          <Label htmlFor={`permit-task-${item.taskId}`}>
                            {t("rfis.queue.assignTo")}
                          </Label>
                          <Select
                            value={
                              taskChoice[item.taskId] ? String(taskChoice[item.taskId]) : undefined
                            }
                            onValueChange={(value) =>
                              setTaskChoice((x) => ({
                                ...x,
                                [item.taskId]: Number(value),
                              }))
                            }
                          >
                            <SelectTrigger id={`permit-task-${item.taskId}`}>
                              <SelectValue placeholder={t("rfis.choose")} />
                            </SelectTrigger>
                            <SelectContent>
                              {designers.map((person) => (
                                <SelectItem key={person.userId} value={String(person.userId)}>
                                  {person.position
                                    ? `${person.name} · ${person.position}`
                                    : person.name}
                                </SelectItem>
                              ))}
                            </SelectContent>
                          </Select>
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
              <ListPagination
                page={taskPage}
                pageSize={constructionProjectPageSize}
                total={taskTotal}
                onPageChange={setTaskPage}
              />
            </section>
          </>
        )}
      </div>
    </AdminLayout>
  );
}
