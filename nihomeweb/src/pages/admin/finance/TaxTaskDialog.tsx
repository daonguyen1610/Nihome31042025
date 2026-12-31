import { useRef, useState, type FormEvent } from "react";
import { useQuery } from "@tanstack/react-query";
import { X } from "lucide-react";

import { ListSkeleton, PageError } from "@/components/PageState";
import { TaskPriorityReasonField, TaskPrioritySelect } from "@/components/admin/TaskPriority";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { SearchableSelect } from "@/components/ui/searchable-select";
import { Textarea } from "@/components/ui/textarea";
import { useToast } from "@/hooks/use-toast";
import { useUiError } from "@/hooks/useUiError";
import { newIdempotencyKey } from "@/lib/api";
import { extractApiError } from "@/lib/apiError";
import { useI18n } from "@/lib/i18n";
import { DEFAULT_TASK_PRIORITY, type TaskPriority } from "@/lib/taskPriority";
import { taxTasksApi, type TaxTask, type TaxTaskPerson } from "@/services/admin/financeApi";

const TITLE_MIN = 2;
const TITLE_MAX = 300;
const DESCRIPTION_MAX = 4000;

const toOptions = (people: TaxTaskPerson[]) =>
  people.map((person) => ({ value: String(person.id), label: person.name }));

/** Creates a tax task or edits one (007 FR-073). Nobody is preselected. */
export function TaxTaskDialog({
  task,
  onClose,
  onSaved,
}: {
  task?: TaxTask;
  onClose: () => void;
  onSaved: () => void;
}) {
  const { t } = useI18n();
  const uiError = useUiError();
  const { toast } = useToast();
  const [title, setTitle] = useState(task?.title ?? "");
  const [description, setDescription] = useState(task?.description ?? "");
  const [assignee, setAssignee] = useState(task ? String(task.assigneeUserId) : "");
  const [approver, setApprover] = useState(task?.approverUserId ? String(task.approverUserId) : "");
  const [dueDate, setDueDate] = useState(task?.dueDate ?? "");
  const [priority, setPriority] = useState<TaskPriority>(task?.priority ?? DEFAULT_TASK_PRIORITY);
  const [priorityReason, setPriorityReason] = useState("");
  const [ccUserIds, setCcUserIds] = useState<number[]>(task?.ccUserIds ?? []);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  // The same content sent again after a lost answer must not add a second task.
  const sent = useRef({ body: "", key: "" });
  const people = useQuery({
    queryKey: ["tax-task-people"],
    queryFn: async () => (await taxTasksApi.people()).data,
    retry: false,
  });
  const originalPriority = task?.priority ?? priority;

  const submit = async (event: FormEvent) => {
    event.preventDefault();
    if (title.trim().length < TITLE_MIN) return setError(t("taxTasks.error.title"));
    if (!assignee) return setError(t("taxTasks.error.assignee"));
    if (!approver) return setError(t("taxTasks.error.approverRequired"));
    if (approver === assignee) return setError(t("taxTasks.error.samePerson"));
    if (!dueDate) return setError(t("taxTasks.error.dueDate"));
    if (priority !== originalPriority && !priorityReason.trim())
      return setError(t("taskPriority.reasonLabel"));
    const body = {
      title: title.trim(),
      description: description.trim() || undefined,
      assigneeUserId: Number(assignee),
      approverUserId: Number(approver),
      dueDate,
      priority,
      priorityReason: priorityReason.trim() || undefined,
      ccUserIds,
      rowVersion: task?.rowVersion,
    };
    setBusy(true);
    setError(null);
    try {
      if (task) await taxTasksApi.update(task.id, body);
      else {
        const content = JSON.stringify(body);
        if (sent.current.body !== content)
          sent.current = { body: content, key: newIdempotencyKey() };
        await taxTasksApi.create(body, sent.current.key);
      }
      toast({ title: t("taxTasks.saved") });
      onSaved();
      onClose();
    } catch (failure) {
      setError(extractApiError(failure, t("taxTasks.error.save"), t));
      setBusy(false);
    }
  };

  const viewers = people.data?.viewers ?? [];
  const nameOf = (id: number) => viewers.find((person) => person.id === id)?.name ?? `#${id}`;

  return (
    <Dialog open onOpenChange={(open) => !open && !busy && onClose()}>
      <DialogContent className="max-h-[90vh] overflow-y-auto sm:max-w-2xl">
        <DialogHeader>
          <DialogTitle>{t(task ? "taxTasks.edit" : "taxTasks.create")}</DialogTitle>
          <DialogDescription>{t("taxTasks.filesReminder")}</DialogDescription>
        </DialogHeader>
        {people.isLoading ? (
          <ListSkeleton rows={4} />
        ) : people.isError ? (
          <PageError message={uiError(people.error)} onRetry={() => void people.refetch()} />
        ) : (
          <form id="tax-task" className="space-y-4" onSubmit={submit} noValidate>
            <div className="space-y-1.5">
              <Label htmlFor="tax-task-title">{t("taxTasks.field.title")} *</Label>
              <Input
                id="tax-task-title"
                maxLength={TITLE_MAX}
                value={title}
                onChange={(event) => setTitle(event.target.value)}
              />
            </div>
            <div className="grid gap-4 sm:grid-cols-2">
              <div className="min-w-0 space-y-1.5">
                <Label htmlFor="tax-task-assignee">{t("taxTasks.field.assignee")} *</Label>
                <SearchableSelect
                  id="tax-task-assignee"
                  placeholder={t("taxTasks.choosePerson")}
                  value={assignee}
                  onChange={setAssignee}
                  options={toOptions(people.data?.assignees ?? [])}
                />
              </div>
              <div className="min-w-0 space-y-1.5">
                <Label htmlFor="tax-task-approver">{t("taxTasks.field.approver")} *</Label>
                <SearchableSelect
                  id="tax-task-approver"
                  placeholder={t("taxTasks.choosePerson")}
                  value={approver}
                  onChange={setApprover}
                  options={toOptions(
                    (people.data?.approvers ?? []).filter(
                      (person) => String(person.id) !== assignee,
                    ),
                  )}
                />
              </div>
              <div className="space-y-1.5">
                <Label htmlFor="tax-task-due">{t("taxTasks.field.dueDate")} *</Label>
                <Input
                  id="tax-task-due"
                  type="date"
                  value={dueDate}
                  onChange={(event) => setDueDate(event.target.value)}
                />
              </div>
              <div className="space-y-1.5">
                <Label htmlFor="tax-task-priority">{t("taskPriority.label")}</Label>
                <TaskPrioritySelect
                  id="tax-task-priority"
                  value={priority}
                  onChange={setPriority}
                />
              </div>
            </div>
            {task && (
              <TaskPriorityReasonField
                value={priority}
                original={originalPriority}
                reason={priorityReason}
                onReasonChange={setPriorityReason}
              />
            )}
            <div className="space-y-1.5">
              <Label htmlFor="tax-task-cc">{t("taxTasks.field.cc")}</Label>
              <SearchableSelect
                id="tax-task-cc"
                placeholder={t("taxTasks.choosePerson")}
                value=""
                onChange={(id) => setCcUserIds((current) => [...current, Number(id)])}
                options={toOptions(viewers.filter((person) => !ccUserIds.includes(person.id)))}
              />
              {ccUserIds.length > 0 && (
                <ul className="flex flex-wrap gap-1.5">
                  {ccUserIds.map((id) => (
                    <li key={id}>
                      <Badge variant="secondary" className="gap-1">
                        {nameOf(id)}
                        <button
                          type="button"
                          aria-label={`${t("common.delete")} ${nameOf(id)}`}
                          onClick={() =>
                            setCcUserIds((current) => current.filter((item) => item !== id))
                          }
                        >
                          <X className="size-3.5" aria-hidden />
                        </button>
                      </Badge>
                    </li>
                  ))}
                </ul>
              )}
            </div>
            <div className="space-y-1.5">
              <Label htmlFor="tax-task-description">{t("taxTasks.field.description")}</Label>
              <Textarea
                id="tax-task-description"
                maxLength={DESCRIPTION_MAX}
                value={description}
                onChange={(event) => setDescription(event.target.value)}
              />
            </div>
            {error && (
              <p role="alert" className="text-sm text-destructive">
                {error}
              </p>
            )}
          </form>
        )}
        <DialogFooter className="gap-2">
          <Button type="button" variant="outline" disabled={busy} onClick={onClose}>
            {t("common.cancel")}
          </Button>
          <Button type="submit" form="tax-task" disabled={busy || !people.data}>
            {t("taxTasks.save")}
          </Button>
        </DialogFooter>
      </DialogContent>
    </Dialog>
  );
}
