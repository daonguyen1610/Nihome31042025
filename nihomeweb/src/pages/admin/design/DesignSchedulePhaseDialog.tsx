import { focusFormField } from "@/lib/formFocus";
import { AdminFieldError } from "@/components/admin/AdminFieldError";
import { AdminFormFooter } from "@/components/admin/AdminFormFooter";
import { useUiError } from "@/hooks/useUiError";
import { getUiError } from "@/lib/apiError";
import { FieldScope } from "@/components/ui/field-scope";
import { useEffect, useRef, useState } from "react";
import { Loader2, RefreshCw } from "lucide-react";
import { Button } from "@/components/ui/button";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import { newIdempotencyKey } from "@/lib/api";
import { extractApiError } from "@/lib/apiError";
import { useI18n } from "@/lib/i18n";
import {
  adminApi,
  type DesignSchedulePhaseResponse,
  type DesignScheduleStatus,
  type UpsertDesignSchedulePhaseRequest,
} from "@/services/adminApi";

interface Props {
  operationalProjectId: number;
  phase: DesignSchedulePhaseResponse | null;
  open: boolean;
  onOpenChange: (open: boolean) => void;
  onSaved: () => Promise<void> | void;
  onReload: () => Promise<DesignSchedulePhaseResponse | undefined>;
}

const transitions: Record<DesignScheduleStatus, DesignScheduleStatus[]> = {
  NotStarted: ["NotStarted", "InProgress", "OnHold", "WaitingForDepartment"],
  InProgress: ["InProgress", "Completed", "OnHold", "WaitingForDepartment"],
  OnHold: ["OnHold", "InProgress", "WaitingForDepartment"],
  WaitingForDepartment: ["WaitingForDepartment", "InProgress", "OnHold"],
  Completed: ["Completed"],
};

const toForm = (phase: DesignSchedulePhaseResponse): UpsertDesignSchedulePhaseRequest => ({
  plannedStart: phase.plannedStart.slice(0, 10),
  plannedEnd: phase.plannedEnd.slice(0, 10),
  actualStart: phase.actualStart?.slice(0, 10) ?? null,
  actualEnd: phase.actualEnd?.slice(0, 10) ?? null,
  status: phase.status,
  progressPercent: phase.progressPercent,
  weight: phase.weight,
  rowVersion: phase.rowVersion,
});

export const DesignSchedulePhaseDialog = ({
  operationalProjectId,
  phase,
  open,
  onOpenChange,
  onSaved,
  onReload,
}: Props) => {
  const uiError = useUiError();
  const { t } = useI18n();
  const [form, setForm] = useState<UpsertDesignSchedulePhaseRequest | null>(null);
  const [attempted, setAttempted] = useState(false);
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [conflict, setConflict] = useState(false);
  const [baseStatus, setBaseStatus] = useState<DesignScheduleStatus>("NotStarted");
  const idempotencyKey = useRef("");

  useEffect(() => {
    if (open && phase) {
      setForm(toForm(phase));
      setAttempted(false);
      setError(null);
      setConflict(false);
      setBaseStatus(phase.status);
      idempotencyKey.current = newIdempotencyKey();
    }
  }, [open, phase]);

  const validate = () => {
    const invalid = (field: string, reason: string) => ({
      field,
      message: t(`designProjects.schedule.validation.${reason}`),
    });
    if (!form?.plannedStart || !form.plannedEnd)
      return invalid(form?.plannedStart ? "planned-end" : "planned-start", "plannedRequired");
    if (form.plannedEnd < form.plannedStart) return invalid("planned-end", "plannedOrder");
    if (form.actualEnd && !form.actualStart) return invalid("actual-start", "actualStartRequired");
    if (form.actualStart && form.actualEnd && form.actualEnd < form.actualStart)
      return invalid("actual-end", "actualOrder");
    if (form.progressPercent < 0 || form.progressPercent > 100)
      return invalid("progress", "progressRange");
    if (form.weight < 1 || form.weight > 100) return invalid("weight", "weightRange");
    if (
      form.status === "NotStarted" &&
      (form.actualStart || form.actualEnd || form.progressPercent !== 0)
    )
      return invalid("status", "notStarted");
    if (form.status === "InProgress" && !form.actualStart)
      return invalid("actual-start", "inProgress");
    if (
      form.status === "Completed" &&
      (!form.actualStart || !form.actualEnd || form.progressPercent !== 100)
    )
      return invalid("status", "completed");
    if (form.status !== "Completed" && form.actualEnd)
      return invalid("actual-end", "actualEndCompleted");
    return null;
  };

  const save = async () => {
    if (!phase || !form || saving) return;
    setAttempted(true);
    setError(null);
    const issue = validate();
    if (issue) {
      focusFormField(`phase-${issue.field}`);
      return;
    }
    setSaving(true);
    setConflict(false);
    try {
      await adminApi.updateDesignSchedulePhase(
        operationalProjectId,
        phase.id,
        form,
        idempotencyKey.current,
      );
      idempotencyKey.current = newIdempotencyKey();
      onOpenChange(false);
      await onSaved();
    } catch (saveError) {
      const status = (saveError as { response?: { status?: number } }).response?.status;
      if (status === 409) {
        setConflict(true);
        setError(t("designProjects.schedule.conflict"));
      } else setError(uiError(saveError));
    } finally {
      setSaving(false);
    }
  };

  const reloadVersion = async () => {
    const latest = await onReload();
    if (latest) {
      setForm(toForm(latest));
      setBaseStatus(latest.status);
      setConflict(false);
      setError(t("designProjects.schedule.conflictReloaded"));
    }
  };

  if (!form || !phase) return null;

  const issue = attempted ? validate() : null;
  const fieldError = (field: string) =>
    issue?.field === field
      ? { "aria-invalid": true as const, "aria-describedby": `phase-${field}-error` }
      : {};
  const fieldMessage = (field: string) =>
    issue?.field === field ? (
      <AdminFieldError id={`phase-${field}-error`} message={issue.message} />
    ) : null;

  return (
    <Dialog open={open} onOpenChange={onOpenChange}>
      <DialogContent className="flex flex-col overflow-hidden sm:max-w-2xl">
        <DialogHeader className="shrink-0 pr-8 text-left">
          <DialogTitle>
            {t("designProjects.schedule.phaseDialog.title", {
              phase: t(`designProjects.stage.${phase.code}`),
            })}
          </DialogTitle>
          <DialogDescription>
            {t("designProjects.schedule.phaseDialog.description")}
          </DialogDescription>
        </DialogHeader>
        <div className="-mx-1 min-h-0 min-w-0 space-y-4 overflow-y-auto overflow-x-hidden overscroll-contain p-1 [overflow-wrap:anywhere]">
          <div className="grid gap-4 sm:grid-cols-2">
            <div data-form-field="phase-planned-start">
              <Label htmlFor="phase-planned-start">
                {t("designProjects.schedule.field.plannedStart")} *
              </Label>
              <Input
                {...fieldError("planned-start")}
                id="phase-planned-start"
                className="mt-1 min-h-11"
                type="date"
                value={form.plannedStart}
                onChange={(event) => setForm({ ...form, plannedStart: event.target.value })}
              />
              {fieldMessage("planned-start")}
            </div>
            <div data-form-field="phase-planned-end">
              <Label htmlFor="phase-planned-end">
                {t("designProjects.schedule.field.plannedEnd")} *
              </Label>
              <Input
                {...fieldError("planned-end")}
                id="phase-planned-end"
                className="mt-1 min-h-11"
                type="date"
                min={form.plannedStart}
                value={form.plannedEnd}
                onChange={(event) => setForm({ ...form, plannedEnd: event.target.value })}
              />
              {fieldMessage("planned-end")}
            </div>
            <div data-form-field="phase-actual-start">
              <Label htmlFor="phase-actual-start">
                {t("designProjects.schedule.field.actualStart")}
              </Label>
              <Input
                {...fieldError("actual-start")}
                id="phase-actual-start"
                className="mt-1 min-h-11"
                type="date"
                value={form.actualStart ?? ""}
                onChange={(event) => setForm({ ...form, actualStart: event.target.value || null })}
              />
              {fieldMessage("actual-start")}
            </div>
            <div data-form-field="phase-actual-end">
              <Label htmlFor="phase-actual-end">
                {t("designProjects.schedule.field.actualEnd")}
              </Label>
              <Input
                {...fieldError("actual-end")}
                id="phase-actual-end"
                className="mt-1 min-h-11"
                type="date"
                min={form.actualStart ?? undefined}
                value={form.actualEnd ?? ""}
                onChange={(event) => setForm({ ...form, actualEnd: event.target.value || null })}
              />
              {fieldMessage("actual-end")}
            </div>
            <FieldScope data-form-field="phase-status">
              <Label>{t("designProjects.schedule.field.status")}</Label>
              <Select
                value={form.status}
                onValueChange={(value) =>
                  setForm({ ...form, status: value as DesignScheduleStatus })
                }
              >
                <SelectTrigger className="mt-1 min-h-11" {...fieldError("status")}>
                  <SelectValue />
                </SelectTrigger>
                <SelectContent>
                  {transitions[baseStatus].map((status) => (
                    <SelectItem key={status} value={status}>
                      {t(`designProjects.schedule.status.${status}`)}
                    </SelectItem>
                  ))}
                </SelectContent>
              </Select>
              {fieldMessage("status")}
            </FieldScope>
            <div data-form-field="phase-progress">
              <Label htmlFor="phase-progress">{t("designProjects.schedule.field.progress")}</Label>
              <Input
                {...fieldError("progress")}
                id="phase-progress"
                className="mt-1 min-h-11"
                type="number"
                min={0}
                max={100}
                value={form.progressPercent}
                onChange={(event) =>
                  setForm({ ...form, progressPercent: Number(event.target.value) })
                }
              />
              {fieldMessage("progress")}
            </div>
            <div data-form-field="phase-weight">
              <Label htmlFor="phase-weight">{t("designProjects.schedule.field.weight")}</Label>
              <Input
                {...fieldError("weight")}
                id="phase-weight"
                className="mt-1 min-h-11"
                type="number"
                value={form.weight}
                readOnly
                aria-describedby="phase-weight-help"
              />
              <p id="phase-weight-help" className="mt-1 text-xs text-muted-foreground">
                {t("designProjects.schedule.phaseDialog.weightReadOnly")}
              </p>
              {fieldMessage("weight")}
            </div>
          </div>
        </div>
        {error ? (
          <div
            className="rounded-md border border-destructive/20 bg-destructive/10 p-3 text-sm text-destructive"
            role="alert"
          >
            <p>{error}</p>
            {conflict ? (
              <Button
                className="mt-2 min-h-10"
                type="button"
                size="sm"
                variant="outline"
                onClick={() => void reloadVersion()}
              >
                <RefreshCw className="mr-1.5 h-4 w-4" />
                {t("designProjects.schedule.action.reload")}
              </Button>
            ) : null}
          </div>
        ) : null}
        <AdminFormFooter>
          <Button
            className="min-h-11"
            variant="outline"
            disabled={saving}
            onClick={() => onOpenChange(false)}
          >
            {t("common.cancel")}
          </Button>
          <Button className="min-h-11" disabled={saving} onClick={() => void save()}>
            {saving ? <Loader2 className="mr-1.5 h-4 w-4 animate-spin" /> : null}
            {t("common.save")}
          </Button>
        </AdminFormFooter>
      </DialogContent>
    </Dialog>
  );
};
