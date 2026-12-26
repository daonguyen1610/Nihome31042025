import { AdminFormFooter } from "@/components/admin/AdminFormFooter";
import { useEffect, useState } from "react";
import { Link } from "react-router-dom";
import { Pencil } from "lucide-react";
import { useUiError } from "@/hooks/useUiError";
import { useI18n } from "@/lib/i18n";
import { useToast } from "@/hooks/use-toast";
import { useConfirm } from "@/components/ui/confirmation";
import { usePermissions } from "@/hooks/usePermissions";
import { PageError } from "@/components/PageState";
import { newIdempotencyKey } from "@/lib/api";
import { StatusPill } from "@/components/admin/StatusPill";
import { Button } from "@/components/ui/button";
import { FieldScope } from "@/components/ui/field-scope";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { Textarea } from "@/components/ui/textarea";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogHeader,
  DialogTitle,
  DialogTrigger,
} from "@/components/ui/dialog";
import {
  adminApi,
  PERMIT_STATUSES,
  type DepartmentWorkTaskResponse,
  type PermitChecklistHistoryResponse,
  type PermitChecklistItemResponse,
  type PermitStatus,
} from "@/services/adminApi";
import { verifyTaskTextKeys } from "../work-packages/workPackageFormatting";
import PermitDocumentField from "./PermitDocumentField";
import PermitExemptionSection from "./PermitExemptionSection";
import { LEGAL_REASON_LIMIT } from "@/components/admin/legalChecklistDefaults";
import {
  formatDate,
  permitNextStep,
  PermitExemptionBadge,
  PermitStatusBadge,
  riskLabels,
  taskStatusLabel,
} from "./permitDisplay";

const HISTORY_ACTIONS = [
  "Updated",
  "StatusChanged",
  "SubmittedPackageUploaded",
  "IssuedPermitUploaded",
  "SeededLegalScenario",
  "ExemptionRequested",
  "ExemptionApproved",
  "ExemptionRejected",
  "ExemptionRevoked",
  "ExemptionWithdrawn",
  "ExemptionSuperseded",
];

const Fact = ({ label, value, wide }: { label: string; value?: string | null; wide?: boolean }) =>
  value && value !== "—" ? (
    <div className={wide ? "min-w-0 sm:col-span-2" : "min-w-0"}>
      <dt className="text-xs text-muted-foreground">{label}</dt>
      <dd className="mt-1 whitespace-pre-wrap text-sm font-medium text-foreground">{value}</dd>
    </div>
  ) : null;

export default function PermitDetailDialog({
  permit,
  canManage,
  onClose,
  onEdit,
  onChanged,
  onRemoved,
}: {
  permit: PermitChecklistItemResponse | null;
  canManage: boolean;
  onClose: () => void;
  onEdit: (row: PermitChecklistItemResponse) => void;
  /** Called with the refreshed permit after a detail action. */
  onChanged: (row: PermitChecklistItemResponse) => Promise<void>;
  onRemoved: (id: number) => Promise<void>;
}) {
  const { t, lang } = useI18n();
  const uiError = useUiError();
  const { toast } = useToast();
  const confirmAction = useConfirm();
  const { has } = usePermissions();
  const canMarkIssued = has("permit.checklists.mark-issued");
  /** `null` until loaded, so a slow or failed load never reads as "no history". */
  const [history, setHistory] = useState<PermitChecklistHistoryResponse[] | null>(null);
  const [loadError, setLoadError] = useState("");
  const [attempt, setAttempt] = useState(0);
  const [task, setTask] = useState<DepartmentWorkTaskResponse | null>(null);
  const [progress, setProgress] = useState(1);
  const [rejectReason, setRejectReason] = useState("");
  const [saving, setSaving] = useState(false);
  const [removing, setRemoving] = useState(false);
  const [removalReason, setRemovalReason] = useState("");
  const [removalError, setRemovalError] = useState("");

  const loadTask = async (row: PermitChecklistItemResponse) => {
    if (!row.workPackageId || !row.workTaskId) return null;
    const { data } = await adminApi.getWorkPackage(row.workPackageId);
    return data.tasks.find((item) => item.id === row.workTaskId) ?? null;
  };
  const showTask = (next: DepartmentWorkTaskResponse | null) => {
    setTask(next);
    setProgress(Math.max(1, Math.min(99, next?.progressPercent || 1)));
  };

  useEffect(() => {
    setHistory(null);
    setLoadError("");
    setTask(null);
    setRejectReason("");
    if (!permit) return;
    let cancelled = false;
    void Promise.all([
      adminApi.getPermitHistory(permit.id).then(({ data }) => data),
      loadTask(permit),
    ])
      .then(([entries, nextTask]) => {
        if (cancelled) return;
        setHistory(entries);
        showTask(nextTask);
      })
      .catch((cause) => {
        if (!cancelled) setLoadError(uiError(cause));
      });
    return () => {
      cancelled = true;
    };
  }, [permit, attempt, uiError]);

  const runTaskAction = async (action: () => Promise<unknown>) => {
    if (!permit) return;
    setSaving(true);
    try {
      await action();
      const { data } = await adminApi.getPermit(permit.id);
      await onChanged(data);
    } catch (cause) {
      toast({ title: t("common.error"), description: uiError(cause), variant: "destructive" });
    } finally {
      setSaving(false);
    }
  };

  const saveProgress = async (complete: boolean) => {
    if (!permit?.workPackageId || !task) return;
    if (
      complete &&
      task.hasSubtasks &&
      !(await confirmAction(t("workPackages.confirm.completeParent"), {
        destructive: false,
        confirmLabel: t("workPackages.action.completeTask"),
      }))
    )
      return;
    await runTaskAction(() =>
      adminApi.updateWorkTaskProgress(
        permit.workPackageId!,
        task.id,
        {
          progressPercent: complete ? 100 : progress,
          status: complete ? "Completed" : "InProgress",
          confirmSubtasksCompletion: complete && task.hasSubtasks,
          rowVersion: task.rowVersion,
        },
        newIdempotencyKey(),
      ),
    );
  };

  const decide = async (approve: boolean) => {
    if (!permit?.workPackageId || !task || (!approve && !rejectReason.trim())) return;
    // Same question as the task card: confirming ends the work, so ask before it.
    if (
      approve &&
      !(await confirmAction(t("workPackages.confirmTask.message", { title: task.title }), {
        destructive: false,
        confirmLabel: t(verifyTaskTextKeys(task).action),
      }))
    )
      return;
    await runTaskAction(async () => {
      if (approve) {
        await adminApi.verifyWorkTask(
          permit.workPackageId!,
          task.id,
          task.rowVersion,
          newIdempotencyKey(),
        );
        toast({ title: t(verifyTaskTextKeys(task).toast) });
        return;
      }
      await adminApi.rejectWorkTask(
        permit.workPackageId!,
        task.id,
        task.rowVersion,
        rejectReason.trim(),
        newIdempotencyKey(),
      );
      toast({ title: t("workPackages.toast.returned") });
    });
  };

  const uploaded = async () => {
    if (!permit) return;
    const { data } = await adminApi.getPermit(permit.id);
    await onChanged(data);
    toast({ title: t("permits.document.uploaded") });
  };

  const remove = async () => {
    if (!permit?.canRemove || !canManage || saving || !removalReason.trim()) return;
    setSaving(true);
    setRemovalError("");
    try {
      await adminApi.removePermit(permit.id, removalReason.trim());
    } catch (cause) {
      setRemovalError(uiError(cause));
      setSaving(false);
      return;
    }
    setRemoving(false);
    toast({ title: t("permits.removal.done") });
    try {
      await onRemoved(permit.id);
    } finally {
      setSaving(false);
    }
  };

  const statusLabel = (status?: string | null) =>
    status && PERMIT_STATUSES.includes(status as PermitStatus)
      ? t(`permits.status.${status}`)
      : (status ?? "—");
  const ready =
    permit?.status === "Issued" && Boolean(permit.issuedAt) && Boolean(permit.issuedFilePath);
  const open = task && ["Planned", "InProgress"].includes(task.status);

  const exemptionSection = permit && (
    <PermitExemptionSection
      key={`${permit.id}:${permit.updatedAt}`}
      permitId={permit.id}
      canManage={canManage}
      saving={saving}
      onSavingChange={setSaving}
      onChanged={async () => {
        const { data } = await adminApi.getPermit(permit.id);
        await onChanged(data);
      }}
    />
  );

  return (
    <Dialog
      open={permit !== null}
      onOpenChange={(next) => (!next && !saving ? onClose() : undefined)}
    >
      <DialogContent
        className="flex max-h-[calc(100dvh-2rem)] max-w-2xl flex-col overflow-hidden"
        data-testid="permit-detail-dialog"
      >
        {permit ? (
          <>
            <DialogHeader className="shrink-0 break-words pr-6">
              <DialogTitle>{permit.permitTypeLabel || t("permits.field.permitType")}</DialogTitle>
              <DialogDescription>
                {permit.operationalProjectCode} · {permit.operationalProjectName}
              </DialogDescription>
            </DialogHeader>
            <div
              className="min-h-0 min-w-0 overflow-y-auto overflow-x-hidden overscroll-contain -mx-1 p-1 [overflow-wrap:anywhere]"
              data-testid="permit-detail-body"
            >
              <div className="min-w-0 divide-y divide-border/80">
                <div className="space-y-2 pb-4">
                  <div className="flex flex-wrap items-center gap-2">
                    <PermitStatusBadge status={permit.status} />
                    <PermitExemptionBadge status={permit.exemptionStatus} />
                    {riskLabels(permit, t).map((label) => (
                      <span key={label} className="text-sm font-medium text-danger-strong">
                        {label}
                      </span>
                    ))}
                    {permit.returnCount > 0 ? (
                      <span className="text-sm text-muted-foreground">
                        {t("permits.returnCount", { count: permit.returnCount })}
                      </span>
                    ) : null}
                  </div>
                  <p className="text-sm">{permitNextStep(permit, t, lang)}</p>
                </div>

                {/* A pending request is what the approver opened this dialog for. */}
                {permit.exemptionStatus === "Pending" && exemptionSection}

                <dl className="grid gap-x-6 gap-y-4 py-4 empty:hidden sm:grid-cols-2">
                  <Fact label={t("permits.field.agency")} value={permit.issuingAgency} />
                  <Fact label={t("permits.field.owner")} value={permit.ownerName} />
                  <Fact label={t("permits.field.approver")} value={permit.approverName} />
                  <Fact
                    label={t("permits.field.targetDeadlineShort")}
                    value={formatDate(permit.targetDeadline, lang)}
                  />
                  <Fact
                    label={t("permits.field.submittedAt")}
                    value={formatDate(permit.submittedAt, lang)}
                  />
                  <Fact
                    label={t("permits.field.issuedAt")}
                    value={formatDate(permit.issuedAt, lang)}
                  />
                  <Fact
                    label={t("permits.field.expiresAt")}
                    value={formatDate(permit.expiresAt, lang)}
                  />
                  <Fact label={t("permits.field.note")} value={permit.note} wide />
                </dl>

                {permit.exemptionStatus !== "Pending" && exemptionSection}

                <div className="divide-y divide-border/80">
                  <PermitDocumentField
                    permitId={permit.id}
                    operationalProjectId={permit.operationalProjectId}
                    kind="SubmittedPackage"
                    label={t("permits.document.submittedPackage")}
                    path={permit.submittedFilePath}
                    onUploaded={canManage ? uploaded : undefined}
                    testId="permit-detail-submitted-package-upload"
                  />
                  <PermitDocumentField
                    permitId={permit.id}
                    operationalProjectId={permit.operationalProjectId}
                    kind="IssuedPermit"
                    label={t("permits.document.issuedPermit")}
                    path={permit.issuedFilePath}
                    onUploaded={canManage && canMarkIssued ? uploaded : undefined}
                    testId="permit-detail-issued-file-upload"
                  />
                </div>

                {task ? (
                  <section className="space-y-3 py-4" aria-label={t("workPackages.tasks.title")}>
                    <div className="flex flex-wrap items-start justify-between gap-2">
                      <div className="min-w-0">
                        <h3 className="text-sm font-semibold">{t("workPackages.tasks.title")}</h3>
                        <p className="break-words text-sm text-muted-foreground">
                          {task.wbsCode} · {task.title}
                        </p>
                      </div>
                      <div className="flex flex-wrap items-center gap-2">
                        <StatusPill
                          tone={
                            task.status === "Verified" || task.status === "Completed"
                              ? "success"
                              : task.status === "InProgress"
                                ? "info"
                                : "neutral"
                          }
                        >
                          {taskStatusLabel(t, task.status) === task.status
                            ? "—"
                            : taskStatusLabel(t, task.status)}
                        </StatusPill>
                        <span className="text-sm tabular-nums">{task.progressPercent}%</span>
                      </div>
                    </div>
                    {task.canUpdateProgress && open ? (
                      <div className="flex flex-col gap-2 sm:flex-row sm:items-end">
                        <div className="min-w-0 flex-1 space-y-1">
                          <Label htmlFor="permit-task-progress">
                            {t("workPackages.action.progress")}
                          </Label>
                          <Input
                            id="permit-task-progress"
                            type="number"
                            min={1}
                            max={99}
                            value={progress}
                            onChange={(event) =>
                              setProgress(
                                Math.max(1, Math.min(99, Number(event.target.value) || 1)),
                              )
                            }
                          />
                        </div>
                        <Button
                          variant="outline"
                          disabled={saving}
                          onClick={() => void saveProgress(false)}
                        >
                          {t("workPackages.action.progress")}
                        </Button>
                        <Button
                          variant="outline"
                          disabled={saving || !ready}
                          onClick={() => void saveProgress(true)}
                        >
                          {t("workPackages.action.completeTask")}
                        </Button>
                      </div>
                    ) : null}
                    {task.canComplete && task.hasSubtasks && open ? (
                      <Button
                        variant="outline"
                        disabled={saving || !ready}
                        onClick={() => void saveProgress(true)}
                      >
                        {t("workPackages.action.completeTask")}
                      </Button>
                    ) : null}
                    {open && !ready && (task.canUpdateProgress || task.canComplete) ? (
                      <p className="text-xs text-muted-foreground">
                        {t("permits.next.needIssued")}
                      </p>
                    ) : null}
                    {task.canVerify && task.status === "Completed" ? (
                      <div className="space-y-2">
                        <Label htmlFor="permit-task-reject-reason">
                          {t("workPackages.reject.reason")}
                        </Label>
                        <Textarea
                          id="permit-task-reject-reason"
                          maxLength={2000}
                          value={rejectReason}
                          onChange={(event) => setRejectReason(event.target.value)}
                        />
                        <div className="flex flex-wrap justify-end gap-2">
                          <Button
                            variant="destructiveOutline"
                            disabled={saving || !rejectReason.trim()}
                            onClick={() => void decide(false)}
                          >
                            {t("workPackages.action.returnTask")}
                          </Button>
                          <Button
                            variant="outline"
                            disabled={saving}
                            onClick={() => void decide(true)}
                          >
                            {t(verifyTaskTextKeys(task).action)}
                          </Button>
                        </div>
                      </div>
                    ) : null}
                    {permit.workPackageId ? (
                      <Button asChild variant="link" size="sm" className="h-auto px-0">
                        <Link to={`/admin/work-packages/${permit.workPackageId}`}>
                          {t("permits.openTask")}
                        </Link>
                      </Button>
                    ) : null}
                  </section>
                ) : null}

                <div className="space-y-2 pt-4">
                  <h3 className="text-sm font-semibold text-foreground">{t("permits.history")}</h3>
                  {loadError ? (
                    <PageError message={loadError} onRetry={() => setAttempt((n) => n + 1)} />
                  ) : history === null ? null : history.length === 0 ? (
                    <p className="text-sm text-muted-foreground">{t("permits.historyEmpty")}</p>
                  ) : (
                    <ol className="divide-y">
                      {history.map((entry) => (
                        <li key={entry.id} className="flex justify-between gap-3 py-2 text-sm">
                          <div className="min-w-0">
                            <p className="break-words">
                              {t(
                                `permits.historyAction.${HISTORY_ACTIONS.includes(entry.action) ? entry.action : "Other"}`,
                              )}
                              {entry.fromStatus && entry.fromStatus !== entry.toStatus
                                ? `: ${statusLabel(entry.fromStatus)} → ${statusLabel(entry.toStatus)}`
                                : ""}
                            </p>
                            <p className="break-words text-xs text-muted-foreground">
                              {entry.changedByName}
                            </p>
                          </div>
                          <span className="shrink-0 text-xs tabular-nums text-muted-foreground">
                            {formatDate(entry.changedAt, lang)}
                          </span>
                        </li>
                      ))}
                    </ol>
                  )}
                </div>
              </div>
            </div>
            <AdminFormFooter className="shrink-0 gap-2">
              <Button variant="outline" disabled={saving} onClick={onClose}>
                {t("common.close")}
              </Button>
              {canManage && permit.canRemove ? (
                <Dialog
                  open={removing}
                  onOpenChange={(open) => {
                    if (saving) return;
                    setRemoving(open);
                    if (open) {
                      setRemovalReason("");
                      setRemovalError("");
                    }
                  }}
                >
                  <DialogTrigger asChild>
                    <Button
                      className="h-auto whitespace-normal"
                      variant="destructiveOutline"
                      disabled={saving}
                    >
                      {t("permits.removal.action")}
                    </Button>
                  </DialogTrigger>
                  <DialogContent className="flex max-h-[calc(100dvh-2rem)] w-[calc(100%-2rem)] flex-col overflow-hidden">
                    <form
                      className="flex min-h-0 flex-col gap-4"
                      onSubmit={(event) => {
                        event.preventDefault();
                        void remove();
                      }}
                    >
                      <DialogHeader className="shrink-0 break-words pr-6">
                        <DialogTitle>{t("permits.removal.action")}</DialogTitle>
                        <DialogDescription>
                          {t("permits.removal.description", {
                            name: permit.permitTypeLabel || t("permits.field.permitType"),
                          })}
                        </DialogDescription>
                      </DialogHeader>
                      <div className="min-h-0 space-y-3 overflow-y-auto overscroll-contain p-1">
                        <FieldScope className="space-y-1">
                          <Label>{t("permits.removal.reason")}</Label>
                          <Textarea
                            required
                            maxLength={LEGAL_REASON_LIMIT}
                            value={removalReason}
                            disabled={saving}
                            onChange={(event) => setRemovalReason(event.target.value)}
                          />
                        </FieldScope>
                        {removalError ? (
                          <p role="alert" className="text-sm text-destructive">
                            {removalError}
                          </p>
                        ) : null}
                      </div>
                      <AdminFormFooter className="shrink-0">
                        <Button
                          type="button"
                          variant="outline"
                          disabled={saving}
                          onClick={() => setRemoving(false)}
                        >
                          {t("common.cancel")}
                        </Button>
                        <Button
                          type="submit"
                          variant="destructive"
                          disabled={saving || !removalReason.trim()}
                        >
                          {t("permits.removal.confirm")}
                        </Button>
                      </AdminFormFooter>
                    </form>
                  </DialogContent>
                </Dialog>
              ) : null}
              {canManage ? (
                <Button data-testid="permit-edit" disabled={saving} onClick={() => onEdit(permit)}>
                  <Pencil className="mr-1 h-4 w-4" />
                  {t("permits.action.update")}
                </Button>
              ) : null}
            </AdminFormFooter>
          </>
        ) : null}
      </DialogContent>
    </Dialog>
  );
}
