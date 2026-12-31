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
import { MultiFilePicker } from "@/components/ui/multi-file-picker";
import { SearchableSelect } from "@/components/ui/searchable-select";
import { Textarea } from "@/components/ui/textarea";
import { useToast } from "@/hooks/use-toast";
import { useUiError } from "@/hooks/useUiError";
import { useUploadLimit } from "@/hooks/useUploadLimit";
import { newIdempotencyKey } from "@/lib/api";
import { extractApiError } from "@/lib/apiError";
import {
  BUSINESS_FILE_ACCEPT,
  BUSINESS_FILE_MAX_MB,
  businessFileProblem,
} from "@/lib/businessFileRules";
import { useI18n } from "@/lib/i18n";
import { DEFAULT_TASK_PRIORITY, type TaskPriority } from "@/lib/taskPriority";
import { taxTasksApi, type TaxTask, type TaxTaskPerson } from "@/services/admin/financeApi";
import { operationalProjectsApi } from "@/services/admin/operationalProjectsApi";

const TITLE_MIN = 2;
const TITLE_MAX = 300;
const DESCRIPTION_MAX = 4000;
const MAX_FILES = 10;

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
  const [files, setFiles] = useState<File[]>([]);
  const [savedTask, setSavedTask] = useState<TaxTask | null>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const fileKeys = useRef(new WeakMap<File, string>());
  const uploadLimitMb = useUploadLimit("workTasks");
  // The same content sent again after a lost answer must not add a second task.
  const sent = useRef({ body: "", key: "" });
  const people = useQuery({
    queryKey: ["tax-task-people"],
    queryFn: async () => (await taxTasksApi.people()).data,
    retry: false,
  });
  const originalPriority = task?.priority ?? priority;

  const validateTask = () => {
    if (title.trim().length < TITLE_MIN) return t("taxTasks.error.title");
    if (!assignee) return t("taxTasks.error.assignee");
    if (!approver) return t("taxTasks.error.approverRequired");
    if (approver === assignee) return t("taxTasks.error.samePerson");
    if (!dueDate) return t("taxTasks.error.dueDate");
    if (priority !== originalPriority && !priorityReason.trim())
      return t("taskPriority.reasonLabel");
    return null;
  };

  const saveTask = async () => {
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
    if (task) return (await taxTasksApi.update(task.id, body)).data;
    const content = JSON.stringify(body);
    if (sent.current.body !== content) sent.current = { body: content, key: newIdempotencyKey() };
    return (await taxTasksApi.create(body, sent.current.key)).data;
  };

  const submit = async (event: FormEvent) => {
    event.preventDefault();
    if (busy) return;
    const validation = savedTask ? null : validateTask();
    if (validation) return setError(validation);
    if (files.some((file) => file.name.length > 255 || businessFileProblem(file, uploadLimitMb)))
      return setError(
        t("workPackages.attachments.validationLimit", {
          max: uploadLimitMb ?? BUSINESS_FILE_MAX_MB,
        }),
      );

    setBusy(true);
    setError(null);
    let saved = savedTask;
    try {
      if (!saved) {
        saved = await saveTask();
        setSavedTask(saved);
        onSaved();
      }
      const failed: File[] = [];
      let uploadError: string | null = null;
      for (const file of files) {
        const key = fileKeys.current.get(file) ?? newIdempotencyKey();
        fileKeys.current.set(file, key);
        try {
          await operationalProjectsApi.uploadWorkTaskAttachment(
            saved.workPackageId,
            saved.id,
            file,
            key,
          );
          fileKeys.current.delete(file);
        } catch (failure) {
          failed.push(file);
          uploadError ??= `${file.name}: ${uiError(failure)}`;
        }
      }
      if (uploadError) {
        setFiles(failed);
        setError(t("taxTasks.error.upload", { error: uploadError }));
        return;
      }
      toast({ title: t(savedTask ? "workPackages.attachments.uploaded" : "taxTasks.saved") });
      onClose();
    } catch (failure) {
      setError(extractApiError(failure, t("taxTasks.error.save"), t));
    } finally {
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
          <DialogDescription>
            {t(savedTask ? "taxTasks.saved" : "taxTasks.filesReminder")}
          </DialogDescription>
        </DialogHeader>
        {people.isLoading ? (
          <ListSkeleton rows={4} />
        ) : people.isError ? (
          <PageError message={uiError(people.error)} onRetry={() => void people.refetch()} />
        ) : (
          <form id="tax-task" className="space-y-4" onSubmit={submit} noValidate>
            <fieldset className="min-w-0 space-y-4" disabled={busy || !!savedTask}>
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
            </fieldset>
            <div className="space-y-1.5">
              <Label htmlFor="tax-task-files">{t("workPackages.attachments.addFiles")}</Label>
              <MultiFilePicker
                id="tax-task-files"
                files={files}
                onChange={setFiles}
                accept={BUSINESS_FILE_ACCEPT}
                maxFiles={MAX_FILES}
                maxSizeMb={uploadLimitMb}
                hint={t("workPackages.attachments.fileTypes")}
                disabled={busy}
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
            {t(savedTask ? "common.close" : "common.cancel")}
          </Button>
          <Button
            type="submit"
            form="tax-task"
            disabled={busy || !people.data || (!!savedTask && !files.length)}
          >
            {t(savedTask ? "workPackages.attachments.upload" : "taxTasks.save")}
          </Button>
        </DialogFooter>
      </DialogContent>
    </Dialog>
  );
}
