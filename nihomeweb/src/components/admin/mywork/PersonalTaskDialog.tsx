import { useRef, useState, type FormEvent } from "react";
import { TaskPrioritySelect } from "@/components/admin/TaskPriority";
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
import { Textarea } from "@/components/ui/textarea";
import { useToast } from "@/hooks/use-toast";
import { newIdempotencyKey } from "@/lib/api";
import { extractApiError } from "@/lib/apiError";
import { todayIsoDate } from "@/lib/displaySettings";
import { useI18n } from "@/lib/i18n";
import { DEFAULT_TASK_PRIORITY, type TaskPriority } from "@/lib/taskPriority";
import { myWorkApi, type MyWorkItem } from "@/services/admin/myWorkApi";
import { operationalProjectsApi } from "@/services/admin/operationalProjectsApi";

const NAME_MIN = 2;
const NAME_MAX = 300;
const NOTE_MAX = 4000;

type Outcome = "saved" | "done" | "cancelled";

const OUTCOME_KEYS: Record<Outcome, string> = {
  saved: "myWork.personal.saved",
  done: "myWork.personal.doneToast",
  cancelled: "myWork.personal.cancelled",
};

/** Adds a task for the caller, or edits one they added (009 FR-032). Mounted while open. */
export function PersonalTaskDialog({
  task,
  onClose,
  onChanged,
}: {
  task?: MyWorkItem;
  onClose: () => void;
  onChanged: () => void;
}) {
  const { t } = useI18n();
  const { toast } = useToast();
  const day = (value?: string | null) => value?.slice(0, 10) ?? todayIsoDate();
  const [name, setName] = useState(task?.title ?? "");
  const [start, setStart] = useState(day(task?.plannedStart));
  const [end, setEnd] = useState(day(task?.plannedEnd));
  const [priority, setPriority] = useState<TaskPriority>(task?.priority ?? DEFAULT_TASK_PRIORITY);
  const [note, setNote] = useState(task?.note ?? "");
  const [percent, setPercent] = useState(String(task?.progressPercent ?? 0));
  const [confirmingCancel, setConfirmingCancel] = useState(false);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  // A save that wrote the details and then failed on progress retries with the new version.
  const version = useRef(task?.rowVersion ?? "");
  // The same content sent again after a lost answer must not add a second task.
  const sent = useRef({ body: "", key: "" });

  const report = (status: "InProgress" | "Completed" | "Cancelled", progressPercent: number) =>
    operationalProjectsApi.updateWorkTaskProgress(
      task!.containerId!,
      task!.id,
      { status, progressPercent, rowVersion: version.current },
      newIdempotencyKey(),
    );

  const save = async (done: boolean) => {
    const body = {
      name: name.trim(),
      plannedStart: start,
      plannedEnd: end,
      priority,
      note: note.trim() || undefined,
    };
    if (!task) {
      const content = JSON.stringify(body);
      if (sent.current.body !== content) sent.current = { body: content, key: newIdempotencyKey() };
      await myWorkApi.addTask(body, sent.current.key);
      return;
    }
    const saved = await myWorkApi.updateTask(task.id, { ...body, rowVersion: version.current });
    version.current = saved.data.rowVersion;
    const next = done ? 100 : Number(percent);
    if (next >= 100) await report("Completed", 100);
    else if (next !== task.progressPercent) await report("InProgress", next);
  };

  const run = async (action: () => Promise<unknown>, outcome: Outcome) => {
    setBusy(true);
    setError(null);
    try {
      await action();
      toast({ title: t(OUTCOME_KEYS[outcome]) });
      onChanged();
      onClose();
    } catch (failure) {
      setError(extractApiError(failure, t("myWork.loadError"), t));
      setBusy(false);
      // The details were saved before the progress step failed: show them.
      if (task && version.current !== task.rowVersion) onChanged();
    }
  };

  const submit = (done: boolean) => {
    if (name.trim().length < NAME_MIN) return setError(t("myWork.error.personalName"));
    if (!start || !end || end < start) return setError(t("myWork.error.personalDates"));
    // 400 typed for 40 would otherwise finish the task.
    // Number("") is 0, so an emptied box would reset the progress.
    const typed = percent.trim() ? Number(percent) : NaN;
    if (task && (!Number.isInteger(typed) || typed < 0 || typed > 100))
      return setError(t("myWork.error.personalPercent"));
    void run(() => save(done), done ? "done" : "saved");
  };

  const onSubmit = (event: FormEvent) => {
    event.preventDefault();
    submit(false);
  };

  return (
    <Dialog open onOpenChange={(open) => !open && !busy && onClose()}>
      <DialogContent className="max-h-[90vh] overflow-y-auto">
        <DialogHeader>
          <DialogTitle>{t(task ? "myWork.personal.editTitle" : "myWork.personal.add")}</DialogTitle>
          <DialogDescription>{t("myWork.personal.visibility")}</DialogDescription>
        </DialogHeader>
        <form id="personal-task" className="space-y-4" onSubmit={onSubmit} noValidate>
          <div className="space-y-1.5">
            <Label htmlFor="personal-task-name">{t("myWork.personal.name")} *</Label>
            <Input
              id="personal-task-name"
              required
              maxLength={NAME_MAX}
              value={name}
              onChange={(event) => setName(event.target.value)}
            />
          </div>
          <div className="grid gap-4 sm:grid-cols-2">
            <div className="space-y-1.5">
              <Label htmlFor="personal-task-start">{t("myWork.personal.start")} *</Label>
              <Input
                id="personal-task-start"
                type="date"
                required
                value={start}
                onChange={(event) => setStart(event.target.value)}
              />
            </div>
            <div className="space-y-1.5">
              <Label htmlFor="personal-task-end">{t("myWork.personal.end")} *</Label>
              <Input
                id="personal-task-end"
                type="date"
                required
                min={start}
                value={end}
                onChange={(event) => setEnd(event.target.value)}
              />
            </div>
            <div className="space-y-1.5">
              <Label htmlFor="personal-task-priority">{t("taskPriority.label")}</Label>
              <TaskPrioritySelect
                id="personal-task-priority"
                value={priority}
                onChange={setPriority}
              />
            </div>
            {task && (
              <div className="space-y-1.5">
                <Label htmlFor="personal-task-percent">{t("myWork.personal.percent")}</Label>
                <Input
                  id="personal-task-percent"
                  type="number"
                  min={0}
                  max={100}
                  value={percent}
                  onChange={(event) => setPercent(event.target.value)}
                />
              </div>
            )}
          </div>
          <div className="space-y-1.5">
            <Label htmlFor="personal-task-note">{t("myWork.personal.note")}</Label>
            <Textarea
              id="personal-task-note"
              maxLength={NOTE_MAX}
              value={note}
              onChange={(event) => setNote(event.target.value)}
            />
          </div>
          {error && (
            <p role="alert" className="text-sm text-destructive">
              {error}
            </p>
          )}
        </form>
        <DialogFooter className="gap-2 sm:flex-wrap">
          {task && (
            <Button
              type="button"
              variant={confirmingCancel ? "destructive" : "ghost"}
              className={confirmingCancel ? "sm:mr-auto" : "text-destructive sm:mr-auto"}
              disabled={busy}
              onClick={() =>
                confirmingCancel
                  ? void run(() => report("Cancelled", task.progressPercent), "cancelled")
                  : setConfirmingCancel(true)
              }
            >
              {t(confirmingCancel ? "myWork.personal.cancelConfirm" : "myWork.personal.cancelTask")}
            </Button>
          )}
          {task && (
            <Button type="button" variant="outline" disabled={busy} onClick={() => submit(true)}>
              {t("myWork.personal.done")}
            </Button>
          )}
          <Button type="submit" form="personal-task" disabled={busy}>
            {t("myWork.personal.save")}
          </Button>
        </DialogFooter>
      </DialogContent>
    </Dialog>
  );
}
