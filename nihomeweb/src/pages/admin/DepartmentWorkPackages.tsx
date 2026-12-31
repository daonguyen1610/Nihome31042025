import { useDepartmentWorkPackages } from "./work-packages/useDepartmentWorkPackages";
import { newPriceLine } from "./work-packages/workPackageFormatting";
import { money, taskStatusKey, verifyTaskTextKeys } from "./work-packages/workPackageFormatting";
import { approvalTone } from "@/lib/approvalTone";
import {
  Field,
  ChoiceGrid,
  ReviewCheck,
  PriceOfferDialog,
  Summary,
} from "./work-packages/WorkPackageControls";
import { useDebouncedValue } from "@/hooks/useDebouncedValue";
import { FieldScope } from "@/components/ui/field-scope";
import { useConfirm } from "@/components/ui/confirmation";
import { personOption } from "@/lib/people";
import { SearchableSelect } from "@/components/ui/searchable-select";
import { PeopleChecklist } from "@/components/admin/PeopleChecklist";
import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import { Link, useLocation, useNavigate, useParams, useSearchParams } from "react-router-dom";
import {
  AlertTriangle,
  ArrowLeft,
  ArrowRight,
  Check,
  BriefcaseBusiness,
  CalendarDays,
  Download,
  FileCheck2,
  Loader2,
  MoreHorizontal,
  Paperclip,
  Plus,
  RotateCcw,
  Trash2,
  Upload,
  Users,
} from "lucide-react";
import { DeletionImpactDialog } from "@/components/admin/DeletionImpactDialog";
import {
  PLAIN_TAG,
  StatusPill,
  type StatusTone,
  STATUS_TONE_CLASSES,
} from "@/components/admin/StatusPill";
import AdminFilePreview from "@/components/admin/AdminFilePreview";
import { ArchivedBadge } from "@/components/admin/RecordArchive";
import { WorkPackageBoqSection } from "@/components/admin/WorkPackageBoqSection";
import { DelegatedDecisionHistory, OnBehalfBadge } from "@/components/admin/DelegatedDecisions";
import { useOnBehalfDecisions } from "@/hooks/useOnBehalfDecisions";
import type { WorkPackageApprovalPreview, DeletionImpactResponse } from "@/services/adminApi";
import AdminLayout from "@/components/layout/AdminLayout";
import { PageError, PageLoading } from "@/components/PageState";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import {
  TaskPriorityBadge,
  TaskPriorityFilter,
  TaskPriorityReasonField,
  TaskPrioritySelect,
} from "@/components/admin/TaskPriority";
import { useTaskPriorityChange } from "@/components/admin/useTaskPriorityChange";
import { priorityMatchIds, type TaskPriorityFilterValue } from "@/lib/taskPriority";
import { TaskKpiField } from "@/pages/admin/work-packages/TaskKpiField";
import { taskPath } from "@/pages/admin/work-packages/taskPath";
import { WorkTaskDetail } from "@/pages/admin/work-packages/WorkTaskDetail";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import { Input } from "@/components/ui/input";
import {
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuItem,
  DropdownMenuSeparator,
  DropdownMenuTrigger,
} from "@/components/ui/dropdown-menu";
import { MoneyInput } from "@/components/ui/money-input";
import { MultiFilePicker } from "@/components/ui/multi-file-picker";
import { ReasonDialog } from "@/components/admin/ReasonDialog";
import { Label } from "@/components/ui/label";
import { Progress } from "@/components/ui/progress";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import { Textarea } from "@/components/ui/textarea";
import { usePermissions } from "@/hooks/usePermissions";
import { useAppSelector } from "@/store";
import { useToast } from "@/hooks/use-toast";
import { newIdempotencyKey } from "@/lib/api";
import { extractApiError } from "@/lib/apiError";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { formatDate, formatDateTime, numberFormatter } from "@/lib/displaySettings";
import { formatFileSize, groupNumber } from "@/lib/numberFormat";
import { publishedScheduleItems } from "@/lib/scheduleFrame";
import { translateError, useI18n } from "@/lib/i18n";
import { isValidEmail } from "@/lib/validation";
import { cn } from "@/lib/utils";
import {
  adminApi,
  type CreateDepartmentWorkPackageRequest,
  type DepartmentWorkPackageOptionsResponse,
  type DepartmentWorkPackageResponse,
  type DepartmentWorkTaskResponse,
  type DepartmentWorkTaskAttachmentResponse,
  type InputPriceOfferResponse,
  type UpsertFinanceReviewRequest,
  type UpsertInputPriceOfferRequest,
  type OperationalProjectListItemResponse,
  type ProjectScheduleResponse,
  type UpsertDepartmentWorkTaskRequest,
  type UpdateDepartmentWorkPackageRequest,
  type PermitChecklistItemResponse,
  type WorkPackageKind,
  type WorkPackagePurpose,
} from "@/services/adminApi";
import { WorkPackageList } from "./work-packages/WorkPackageList";
import { InfoTip } from "@/components/ui/info-tip";
import { ScheduleFrameBadge } from "@/components/admin/schedule/ScheduleFrameBadge";
import { WorkPackageGantt } from "./work-packages/WorkPackageGantt";

// Completed waits for the independent confirmation, so it reads as waiting (DESIGN.md status tones).
const WORK_TASK_STATUS_TONE: Record<string, StatusTone> = {
  Planned: "neutral",
  InProgress: "info",
  Completed: "warning",
  Verified: "success",
  Cancelled: "neutral",
  Disabled: "neutral",
};

type CompletionStepState = "done" | "current" | "blocked" | "pending";
type CompletionStep = { key: string; label: string; state: CompletionStepState };
type CompletionNext = {
  kind: "permit" | "complete" | "verify" | "close" | "none";
  title: string;
  detail: string;
  taskId?: number;
  permitId?: number;
};
type CompletionPath = {
  summary: string;
  steps: CompletionStep[];
  next: CompletionNext;
  disabledNote: string | null;
  readyToClose: boolean;
};

const permitIsReady = (permit?: PermitChecklistItemResponse) =>
  permit?.status === "Issued" && Boolean(permit.issuedAt) && Boolean(permit.issuedFilePath);

function buildCompletionPath(
  detail: DepartmentWorkPackageResponse,
  permits: Record<number, PermitChecklistItemResponse>,
  permitsLoaded: boolean,
  t: (key: string, params?: Record<string, string | number>) => string,
): CompletionPath {
  const active = detail.tasks.filter((task) => task.status !== "Disabled");
  const verified = active.filter((task) => task.status === "Verified");
  const inProgress = active.filter(
    (task) => task.status === "Planned" || task.status === "InProgress",
  );
  const awaiting = active.filter((task) => task.status === "Completed");
  const disabled = detail.tasks.filter((task) => task.status === "Disabled");
  const isLegal = detail.purpose === "LegalPermitting";
  const permitBlockedTask =
    isLegal && permitsLoaded
      ? active.find(
          (task) =>
            !task.hasSubtasks &&
            ["Planned", "InProgress"].includes(task.status) &&
            !permitIsReady(permits[task.id]),
        )
      : undefined;
  const readyToClose =
    detail.status === "Active" && active.length > 0 && verified.length === active.length;
  const summary = t("workPackages.path.summary", {
    verified: verified.length,
    total: active.length,
    inProgress: inProgress.length,
    disabled: disabled.length,
  });

  const steps: CompletionStep[] = [];
  if (isLegal)
    steps.push({
      key: "permit",
      label: t("workPackages.path.permitStep"),
      state: permitBlockedTask ? "blocked" : permitsLoaded ? "done" : "pending",
    });
  steps.push({
    key: "complete",
    label: t("workPackages.path.completeStep"),
    state:
      active.length === 0
        ? "blocked"
        : readyToClose
          ? "done"
          : permitBlockedTask
            ? "pending"
            : inProgress.length
              ? "current"
              : "done",
  });
  steps.push({
    key: "verify",
    label: t("workPackages.path.verifyStep"),
    state: readyToClose ? "done" : awaiting.length ? "current" : "pending",
  });
  steps.push({
    key: "close",
    label: t("workPackages.path.closeStep"),
    state: readyToClose ? "current" : "blocked",
  });

  let next: CompletionNext;
  if (permitBlockedTask) {
    const permit = permits[permitBlockedTask.id];
    const taskLabel = `${permitBlockedTask.wbsCode} · ${permitBlockedTask.title}`;
    const permitDetail = !permit
      ? t("workPackages.path.permitMissing")
      : permit.status !== "Issued"
        ? t("workPackages.path.permitNotIssued", {
            status: t(`permits.status.${permit.status}`),
          })
        : t("workPackages.path.permitIncomplete");
    next = {
      kind: "permit",
      title: t("workPackages.path.permitTitle", { task: taskLabel }),
      detail: permitDetail,
      taskId: permitBlockedTask.id,
      permitId: permit?.id,
    };
  } else if (inProgress.length > 0) {
    const task = inProgress[0];
    next = {
      kind: "complete",
      title: t("workPackages.path.completeTitle", { task: `${task.wbsCode} · ${task.title}` }),
      detail:
        isLegal && !permitsLoaded
          ? t("workPackages.path.completeDetailCheckPermit")
          : t("workPackages.path.completeDetail"),
      taskId: task.id,
    };
  } else if (awaiting.length > 0) {
    const task = awaiting[0];
    next = {
      kind: "verify",
      title: t("workPackages.path.verifyTitle", {
        name: task.approverName ?? detail.leadUserName,
        task: `${task.wbsCode} · ${task.title}`,
      }),
      detail: t("workPackages.path.verifyDetail"),
      taskId: task.id,
    };
  } else if (readyToClose) {
    next = {
      kind: "close",
      title: t("workPackages.path.readyTitle"),
      detail: t("workPackages.path.readyDetail"),
    };
  } else {
    next = {
      kind: "none",
      title: t("workPackages.path.noActiveTitle"),
      detail: t("workPackages.path.noActiveDetail"),
    };
  }

  const disabledList = disabled
    .slice(0, 3)
    .map((task) => `${task.wbsCode} · ${task.title}`)
    .join(", ");
  const disabledNote =
    disabled.length > 0
      ? t("workPackages.path.disabledNote", {
          tasks: `${disabledList}${disabled.length > 3 ? ` +${groupNumber(disabled.length - 3)}` : ""}`,
        })
      : null;

  return { summary, steps, next, disabledNote, readyToClose };
}

// Steps are numbered and neutral: a check for what is done, an ink ring for where the work is now,
// a grey ring for what is still ahead. The words and the notice below say what blocks the path.
const completionStepMarker = (state: CompletionStepState, position: number) => (
  <span
    className={cn(
      "flex h-6 w-6 shrink-0 items-center justify-center rounded-full border text-xs font-medium tabular-nums",
      state === "done" && "border-foreground bg-foreground text-background",
      state === "current" && "border-foreground text-foreground",
      state === "blocked" && "border-warning-strong text-warning-strong",
      state === "pending" && "border-border text-muted-foreground",
    )}
  >
    {state === "done" ? <Check className="h-3.5 w-3.5" aria-hidden="true" /> : position}
  </span>
);

const DepartmentWorkPackages = () => {
  const location = useLocation();
  const [, setSearchParams] = useSearchParams();
  const state = useDepartmentWorkPackages();
  const {
    canConfirm,
    id,
    params,
    navigate,
    t,
    has,
    packageId,
    kind,
    canManage,
    canAssign,
    canProgress,
    total,
    detail,
    detailBackTarget,
    options,
    projects,
    projectSchedule,
    page,
    loading,
    error,
    packageOpen,
    setPackageOpen,
    packageSaveError,
    packageEditOpen,
    setPackageEditOpen,
    packageEditForm,
    setPackageEditForm,
    taskOpen,
    setTaskOpen,
    taskFiles,
    attachmentsOpen,
    setAttachmentsOpen,
    attachmentTask,
    attachments,
    attachmentFiles,
    attachmentBusy,
    attachmentError,
    taskPermits,
    permitsLoaded,
    progressOpen,
    setProgressOpen,
    saving,
    deleteOpen,
    setDeleteOpen,
    approvalPreview,
    approvers,
    approverNamesWithoutEmail,
    emailContacts,
    approverId,
    chooseApprover,
    setApprovalPreview,
    approvalBusy,
    approvalCcIds,
    chooseCc,
    approvalError,
    setApprovalError,
    approvalFeedback,
    approvalDeliveries,
    approvalNoticeRef,
    deleteImpact,
    deleteLoading,
    deleteError,
    deleting,
    taskDeleteOpen,
    setTaskDeleteOpen,
    taskDeleteImpact,
    taskDeleteLoading,
    taskDeleteError,
    taskDeleting,
    taskEditing,
    progressTaskEditing,
    progressPercent,
    setProgressPercent,
    rejectTaskEditing,
    setRejectTaskEditing,
    rejectReason,
    setRejectReason,
    priceOpen,
    setPriceOpen,
    priceEditing,
    priceForm,
    setPriceForm,
    reviewForm,
    setReviewForm,
    packageForm,
    setPackageForm,
    sourceQuoteCode,
    taskForm,
    setTaskForm,
    taskKpi,
    kpiEnabled,
    kpiShown,
    approverRequired,
    setKpiEnabled,
    unavailablePredecessorIds,
    load,
    departmentUsers,
    taskUploadLimitMb,
    editAssigners,
    taskUsers,
    leadUser,
    approverCandidates,
    approversWithoutEmail,
    orderedTasks,
    changeTaskPriority,
    availableDepartments,
    packageFieldProps,
    packageControlProps,
    savePackage,
    openEditPackage,
    saveEditedPackage,
    openTask,
    selectTaskFiles,
    openAttachments,
    addAttachments,
    downloadAttachment,
    loadAttachmentBlob,
    deleteAttachment,
    previewDelete,
    confirmDelete,
    previewDeleteTask,
    confirmDeleteTask,
    disableTask,
    restoreTask,
    saveTask,
    overrunDialog,
    moveTask,
    transitionPackage,
    progressTask,
    cancelTask,
    openProgress,
    verifyTask,
    rejectTask,
    resetPriceForm,
    openPriceOffer,
    savePriceOffer,
    submitPriceOffer,
    confirmApproval,
    decidePriceOffer,
    submitBoq,
    decideBoq,
    saveFinanceReview,
    submitFinanceReview,
    decideFinanceReview,
    rejection,
    cancelRejection,
    confirmRejection,
    dateValue,
    suggestTaskWbsCode,
    apiDate,
    TASK_FILE_EXTENSIONS,
    statusTone,
  } = state;
  const onBehalfOf = useOnBehalfDecisions();
  const { lang } = useI18n();
  const taskWbsDuplicate = Boolean(
    taskForm.wbsCode.trim() &&
    detail?.tasks.some(
      (task) =>
        task.id !== taskEditing?.id &&
        task.wbsCode.trim().toLocaleLowerCase() === taskForm.wbsCode.trim().toLocaleLowerCase(),
    ),
  );
  const blockingPredecessorCodes = (task: DepartmentWorkTaskResponse) =>
    (task.blockingPredecessorTaskIds ?? [])
      .map((id) => detail?.tasks.find((item) => item.id === id)?.wbsCode ?? `#${id}`)
      .join(", ");
  // The tax package is never closed (007-finance FR-073), so it shows no path towards closing.
  const completionPath =
    detail && detail.purpose !== "Tax"
      ? buildCompletionPath(detail, taskPermits, permitsLoaded, t)
      : null;
  // An approval this person can give now takes the filled button of the pricing panel.
  const priceDecisionWaits = Boolean(
    detail?.inputPriceOffers.some(
      (offer) =>
        offer.canDecide ||
        (offer.status === "Submitted" && onBehalfOf("InputPriceOffer", offer.id)),
    ) ||
    (detail &&
      !["Completed", "Cancelled"].includes(detail.status) &&
      detail.boqWorkbooks?.some(
        (boq) =>
          boq.status === "Submitted" && (boq.canDecide || onBehalfOf("WorkPackageBoq", boq.id)),
      )),
  );
  const permitHref = (permitId?: number) => {
    const query = new URLSearchParams();
    if (detail?.operationalProjectId)
      query.set("operationalProjectId", String(detail.operationalProjectId));
    if (permitId) query.set("permitId", String(permitId));
    return `/admin/permits${query.toString() ? `?${query}` : ""}`;
  };
  const taskId = params.get("taskId");
  // Keep the page under an open task dialog, so an action in it does not close and reopen it.
  // The choice belongs to one work package; opening another starts unfiltered.
  const [priorityChoice, setPriorityChoice] = useState<{
    packageId: number;
    value: TaskPriorityFilterValue;
  }>({ packageId: 0, value: "all" });
  const [taskView, setTaskView] = useState<"list" | "gantt">("list");
  const priorityChange = useTaskPriorityChange<DepartmentWorkTaskResponse>(
    (task, priority, reason) => changeTaskPriority(task, priority, reason),
  );
  // A reload after a drag keeps the Gantt on screen, so its zoom and filter survive.
  const keepOnReload = Boolean(taskId) || taskView === "gantt";
  if (loading && packageId && !(keepOnReload && detail?.id === Number(packageId)))
    return (
      <AdminLayout>
        <PageLoading />
      </AdminLayout>
    );
  if (error)
    return (
      <AdminLayout>
        <PageError message={error} onRetry={() => void load()} />
      </AdminLayout>
    );

  const openedTask = detail?.tasks.find((task) => task.id === Number(taskId));
  const priorityFilter = priorityChoice.packageId === detail?.id ? priorityChoice.value : "all";
  const shownIds =
    priorityFilter === "all" ? null : priorityMatchIds(detail?.tasks ?? [], priorityFilter);
  const shownTasks = shownIds
    ? orderedTasks.filter(({ task }) => shownIds.has(task.id))
    : orderedTasks;
  const publishedItems = publishedScheduleItems(projectSchedule);
  // The server refuses every write while the source tender is archived.
  const sourceArchived = Boolean(detail?.sourceTenderArchived);
  const canChangeTasks = Boolean(
    !sourceArchived &&
    canAssign &&
    detail?.canAssignTasks &&
    !["Completed", "Cancelled"].includes(detail.status),
  );
  const openTaskDialog = (id: number) => {
    const next = new URLSearchParams(params);
    next.set("taskId", String(id));
    setSearchParams(next, { state: { ...location.state, taskOpened: true } });
  };
  const closeTask = () => {
    // Opened from this page: step back, so Back does not show the same page twice.
    if (location.state?.taskOpened) return navigate(-1);
    const next = new URLSearchParams(params);
    next.delete("taskId");
    setSearchParams(next, { replace: true, state: location.state });
  };
  const renderTask = (task: DepartmentWorkTaskResponse, depth: number, inDialog = false) => {
    if (!detail) return null;
    const canAddSubtask =
      !sourceArchived &&
      canAssign &&
      detail.canAssignTasks &&
      // Tax tasks are added on the tax page and never split.
      detail.purpose !== "Tax" &&
      !task.kpiDefinitionId &&
      ["Planned", "InProgress"].includes(task.status);
    const canEditTask =
      !sourceArchived &&
      canAssign &&
      detail.canAssignTasks &&
      ["Planned", "InProgress"].includes(task.status);
    const canCancelTask =
      detail.status === "Active" &&
      task.canCancel &&
      (task.hasSubtasks || ["Planned", "InProgress"].includes(task.status));
    const canReopenTask =
      detail.status === "Active" &&
      !task.hasSubtasks &&
      task.canUpdateProgress &&
      ["Completed", "Cancelled"].includes(task.status);
    const canProgressTask =
      detail.status === "Active" &&
      task.canUpdateProgress &&
      ["Planned", "InProgress"].includes(task.status);
    const canCompleteTask =
      detail.status === "Active" &&
      task.canComplete &&
      ["Planned", "InProgress"].includes(task.status);
    const hasMoreActions =
      canAddSubtask ||
      canEditTask ||
      canCancelTask ||
      task.canDisable ||
      task.canRestore ||
      task.canPermanentlyDelete;
    const permit =
      detail.purpose === "LegalPermitting" && !task.hasSubtasks ? taskPermits[task.id] : undefined;
    const permitReadyForTask = permitIsReady(permit);
    const permitBlocksTask =
      detail.purpose === "LegalPermitting" &&
      !task.hasSubtasks &&
      permitsLoaded &&
      !permitReadyForTask;
    return (
      <article
        key={task.id}
        id={inDialog ? undefined : `task-${task.id}`}
        data-testid={inDialog ? "work-task-summary" : "work-task-row"}
        className={cn(
          !inDialog && "p-4",
          depth > 0 && "border-l-2 border-l-primary/30",
          task.status === "Disabled" && "bg-muted",
        )}
        style={{ marginLeft: Math.min(depth, 3) * 12 }}
      >
        <div
          className={cn(
            "flex flex-col gap-3",
            !inDialog && "lg:flex-row lg:items-start lg:justify-between",
          )}
        >
          <div className="min-w-0 space-y-1 lg:flex-1">
            <div className="flex flex-wrap items-center gap-2">
              <Badge variant="outline">{task.wbsCode}</Badge>
              {inDialog ? (
                <DialogTitle className="[overflow-wrap:anywhere] text-lg">{task.title}</DialogTitle>
              ) : (
                <h3 className="font-medium">
                  <Link
                    to={taskPath(detail.id, task.id)}
                    state={{ ...location.state, taskOpened: true }}
                    className="underline-offset-4 hover:underline focus-visible:underline"
                  >
                    {task.title}
                  </Link>
                </h3>
              )}
              <ScheduleFrameBadge frame={task.scheduleFrame} />
              {!inDialog && <TaskPriorityBadge priority={task.priority} />}
              <span className="inline-flex items-center gap-2">
                <StatusPill tone={WORK_TASK_STATUS_TONE[task.status] ?? "neutral"}>
                  {t(taskStatusKey(task.status))}
                </StatusPill>
                <span className="text-sm font-medium tabular-nums text-muted-foreground">
                  {task.progressPercent}%
                </span>
              </span>
              {detail.purpose === "LegalPermitting" &&
                !task.hasSubtasks &&
                !["Cancelled", "Disabled"].includes(task.status) &&
                (permitsLoaded ? (
                  <Link
                    to={permitHref(permit?.id)}
                    className="rounded-md hover:opacity-80 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring"
                  >
                    <StatusPill tone={permitReadyForTask ? "success" : "warning"}>
                      {permitReadyForTask
                        ? t("workPackages.path.permitIssued")
                        : permit
                          ? t("workPackages.path.permitStatus", {
                              status: t(`permits.status.${permit.status}`),
                            })
                          : t("workPackages.path.permitMissingChip")}
                    </StatusPill>
                  </Link>
                ) : (
                  <Link
                    to={permitHref()}
                    className="rounded-md hover:opacity-80 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring"
                  >
                    <StatusPill tone="neutral">{t("workPackages.path.openPermit")}</StatusPill>
                  </Link>
                ))}
              {task.hasSubtasks && (
                <Badge variant="outline">{t("workPackages.task.aggregated")}</Badge>
              )}
              {task.kpiDefinitionCode && <Badge>{t("workPackages.tasks.kpi")}</Badge>}
              {task.isOverdue && (
                <Badge
                  className={STATUS_TONE_CLASSES.late}
                  variant="outline"
                  title={t("workPackages.overdue.help")}
                >
                  {(task.overdueDays ?? 0) === 1
                    ? t("workPackages.overdue.badgeOne")
                    : t("workPackages.overdue.badge", {
                        count: task.overdueDays ?? 0,
                      })}
                </Badge>
              )}
            </div>
            <p className="text-sm text-muted-foreground">
              {task.assigneeName} · {formatDate(task.plannedStart, lang, { timeZone: "UTC" })} →{" "}
              {formatDate(task.plannedEnd, lang, { timeZone: "UTC" })}
            </p>
            {task.status === "Disabled" && task.restoreUntil && (
              <p className="text-sm text-muted-foreground">
                {t("workPackages.task.restoreDeadline", {
                  date: formatDateTime(task.restoreUntil, lang),
                })}
              </p>
            )}
            {(task.blockingPredecessorTaskIds ?? []).length > 0 && (
              <p className="text-sm text-warning-strong">
                {t("workPackages.blockers.predecessors", {
                  tasks: blockingPredecessorCodes(task),
                })}
              </p>
            )}
          </div>
          <div
            className={cn(
              "flex flex-wrap items-center gap-2",
              !inDialog && "lg:max-w-[60%] lg:shrink-0 lg:justify-end",
            )}
          >
            {canProgressTask && (
              <Button variant="outline" size="sm" onClick={() => openProgress(task)}>
                {t("workPackages.action.progress")}
              </Button>
            )}
            {canReopenTask && (
              <Button variant="outline" size="sm" onClick={() => void progressTask(task)}>
                {t("workPackages.action.reopenTask")}
              </Button>
            )}
            {canCompleteTask && (
              <Button
                variant="outline"
                size="sm"
                onClick={() => void progressTask(task, true)}
                disabled={(task.blockingPredecessorTaskIds ?? []).length > 0 || permitBlocksTask}
                title={
                  permitBlocksTask
                    ? t("workPackages.path.completeBlockedByPermit")
                    : (task.blockingPredecessorTaskIds ?? []).length > 0
                      ? t("workPackages.blockers.completeTask")
                      : undefined
                }
              >
                {t("workPackages.action.completeTask")}
              </Button>
            )}
            {/* The task dialog lists the files in their own section. */}
            {!inDialog && (
              <Button variant="outline" size="sm" onClick={() => void openAttachments(task)}>
                <Paperclip className="mr-1.5 h-4 w-4" />
                {t("workPackages.attachments.title")}
              </Button>
            )}
            {detail.status === "Active" &&
              (task.canVerify || onBehalfOf("TaskConfirmation", task.id)) && (
                <>
                  <OnBehalfBadge name={onBehalfOf("TaskConfirmation", task.id)} />
                  <Button
                    size="sm"
                    variant="outline"
                    onClick={() => {
                      setRejectTaskEditing(task);
                      setRejectReason("");
                    }}
                  >
                    {t("workPackages.action.returnTask")}
                  </Button>
                  <Button size="sm" onClick={() => void verifyTask(task)}>
                    <Check className="mr-2 h-4 w-4" />
                    {t(verifyTaskTextKeys(task).action)}
                  </Button>
                </>
              )}
            {hasMoreActions && (
              <DropdownMenu>
                <DropdownMenuTrigger asChild>
                  <Button
                    variant="ghost"
                    size="sm"
                    className="h-11 w-11 p-0 sm:h-9 sm:w-9"
                    aria-label={t("common.actions")}
                  >
                    <MoreHorizontal className="h-4 w-4" />
                  </Button>
                </DropdownMenuTrigger>
                <DropdownMenuContent align="end" className="w-56">
                  {canAddSubtask && (
                    <DropdownMenuItem onSelect={() => openTask(undefined, task)}>
                      {t("workPackages.action.addSubtask")}
                    </DropdownMenuItem>
                  )}
                  {canEditTask && (
                    <DropdownMenuItem onSelect={() => openTask(task)}>
                      {t("common.edit")}
                    </DropdownMenuItem>
                  )}
                  {canCancelTask && (
                    <DropdownMenuItem onSelect={() => void cancelTask(task)}>
                      {t("workPackages.action.cancelTask")}
                    </DropdownMenuItem>
                  )}
                  {(task.canDisable || task.canRestore || task.canPermanentlyDelete) && (
                    <DropdownMenuSeparator />
                  )}
                  {task.canDisable && (
                    <DropdownMenuItem
                      className="text-destructive focus:text-destructive"
                      onSelect={() => void disableTask(task)}
                    >
                      {t("workPackages.action.disableTask")}
                    </DropdownMenuItem>
                  )}
                  {task.canRestore && (
                    <DropdownMenuItem onSelect={() => void restoreTask(task)}>
                      {t("workPackages.action.restoreTask")}
                    </DropdownMenuItem>
                  )}
                  {task.canPermanentlyDelete && (
                    <DropdownMenuItem
                      className="text-destructive focus:text-destructive"
                      onSelect={() => void previewDeleteTask(task)}
                    >
                      {t("workPackages.action.permanentlyDeleteTask")}
                    </DropdownMenuItem>
                  )}
                </DropdownMenuContent>
              </DropdownMenu>
            )}
          </div>
        </div>
      </article>
    );
  };

  return (
    <AdminLayout>
      <DeletionImpactDialog
        open={deleteOpen}
        impact={deleteImpact}
        loading={deleteLoading}
        deleting={deleting}
        error={deleteError}
        onOpenChange={setDeleteOpen}
        onConfirm={confirmDelete}
        onCompleted={() => {
          setDeleteOpen(false);
          navigate(detailBackTarget);
        }}
      />
      <DeletionImpactDialog
        open={taskDeleteOpen}
        impact={taskDeleteImpact}
        loading={taskDeleteLoading}
        deleting={taskDeleting}
        error={taskDeleteError}
        onOpenChange={setTaskDeleteOpen}
        onConfirm={confirmDeleteTask}
        onCompleted={() => {
          setTaskDeleteOpen(false);
          closeTask();
          void load();
        }}
      />
      <div className="space-y-6" data-testid="work-packages-page">
        {approvalFeedback && (
          <div
            ref={approvalNoticeRef}
            role={approvalFeedback.failed ? "alert" : "status"}
            data-testid="approval-email-feedback"
            className={`rounded-lg border p-4 text-sm ${approvalFeedback.failed ? "border-destructive text-destructive" : "border-success/40 bg-success-soft text-success-strong"}`}
          >
            {approvalFeedback.message}
          </div>
        )}
        {detail ? (
          <>
            <div
              className="min-w-0 space-y-4 overflow-hidden rounded-xl border border-border/80 border-t-[3px] border-t-info bg-card p-5 erp-surface"
              data-testid="work-package-detail-header"
            >
              <Button variant="ghost" size="sm" asChild className="-ml-2">
                <Link data-testid="work-package-back" to={detailBackTarget}>
                  <ArrowLeft className="mr-1.5 h-4 w-4" />
                  {t("workPackages.back")}
                </Link>
              </Button>
              <div className="flex min-w-0 flex-col gap-4 lg:flex-row lg:items-start lg:justify-between">
                <div className="min-w-0 space-y-2">
                  <div className="flex flex-wrap items-center gap-2">
                    <h1 className="text-xl font-semibold tracking-tight sm:text-2xl min-w-0 max-w-full [overflow-wrap:anywhere]">
                      <span className="mr-2 rounded-md border border-border bg-workspace px-2 py-0.5 font-mono text-sm font-medium text-foreground align-middle">
                        {detail.code}
                      </span>
                      {detail.name}
                    </h1>
                    <StatusPill tone={statusTone[detail.status]}>
                      {t(`workPackages.status.${detail.status}`)}
                    </StatusPill>
                    <Badge variant="outline" className={PLAIN_TAG}>
                      {t(`workPackages.purpose.${detail.purpose}`)}
                    </Badge>
                    {detail.isOverdue && (
                      <Badge
                        className={STATUS_TONE_CLASSES.late}
                        variant="outline"
                        title={t("workPackages.overdue.help")}
                      >
                        {(detail.overdueDays ?? 0) === 1
                          ? t("workPackages.overdue.badgeOne")
                          : t("workPackages.overdue.badge", { count: detail.overdueDays ?? 0 })}
                      </Badge>
                    )}
                  </div>
                  <p className="flex items-center gap-1.5 text-sm text-muted-foreground">
                    <CalendarDays className="h-4 w-4 shrink-0" aria-hidden />
                    <span>
                      {t("workPackages.field.timeline")}:{" "}
                      {detail.plannedStart || detail.plannedEnd ? (
                        <>
                          {detail.plannedStart
                            ? formatDate(detail.plannedStart, lang, { timeZone: "UTC" })
                            : "—"}{" "}
                          →{" "}
                          {detail.plannedEnd
                            ? formatDate(detail.plannedEnd, lang, { timeZone: "UTC" })
                            : "—"}
                        </>
                      ) : (
                        "—"
                      )}
                    </span>
                  </p>
                  <p className="text-sm text-muted-foreground">
                    {detail.description || t("workPackages.noDescription")}
                  </p>
                  {detail.sourceTenderId && (
                    <div className="flex flex-wrap items-center gap-1 text-sm text-muted-foreground">
                      {t("contracts.field.sourceTender")}:
                      {has(ADMIN_PERMS.tenders) ? (
                        <Link
                          className="text-primary hover:underline"
                          to={`/admin/tenders/${detail.sourceTenderId}`}
                        >
                          {detail.sourceTenderCode ?? t("common.view")}
                        </Link>
                      ) : (
                        detail.sourceTenderCode
                      )}
                      <ArchivedBadge archived={detail.sourceTenderArchived} />
                    </div>
                  )}
                  {sourceArchived && (
                    <p className="text-sm text-muted-foreground">
                      {t("workPackages.sourceTenderArchivedNote")}
                    </p>
                  )}
                  {detail.sourceQuoteId && (
                    <Link
                      className="inline-flex items-center gap-1 text-sm text-primary hover:underline"
                      to={`/admin/quotes/${detail.sourceQuoteId}`}
                    >
                      {t("workPackages.field.sourceQuote")}: {detail.sourceQuoteCode}
                      <ArchivedBadge archived={detail.sourceQuoteArchived} />
                    </Link>
                  )}
                </div>
                <div className="flex min-w-0 flex-wrap gap-2 lg:shrink-0 lg:justify-end [&_button]:h-auto [&_button]:min-h-10 [&_button]:whitespace-normal">
                  {!sourceArchived &&
                    canManage &&
                    detail.canManagePackage &&
                    detail.status !== "Cancelled" && (
                      <Button
                        data-testid="work-package-edit"
                        variant="outline"
                        onClick={() => void openEditPackage()}
                      >
                        {t("common.edit")}
                      </Button>
                    )}
                  {!sourceArchived &&
                    canManage &&
                    detail.canManagePackage &&
                    detail.status === "Completed" && (
                      <Button onClick={() => void transitionPackage("Active")}>
                        <RotateCcw className="mr-2 h-4 w-4" />
                        {t("workPackages.action.reopen")}
                      </Button>
                    )}
                  {canManage && detail.canManagePackage && (
                    <Button variant="destructiveOutline" onClick={() => void previewDelete()}>
                      <Trash2 className="mr-2 h-4 w-4" />
                      {t("common.delete")}
                    </Button>
                  )}
                  {!sourceArchived && detail.canManagePackage && detail.status === "Planned" && (
                    <Button onClick={() => void transitionPackage("Active")}>
                      {t("workPackages.action.start")}
                    </Button>
                  )}
                  {!sourceArchived && detail.canManagePackage && detail.status === "Active" && (
                    <Button
                      variant="outline"
                      onClick={() => void transitionPackage("Completed")}
                      disabled={detail.completionBlockers.length > 0}
                      aria-describedby={
                        detail.completionBlockers.length > 0
                          ? "work-package-completion-blockers"
                          : undefined
                      }
                    >
                      {t("workPackages.action.completePackage")}
                    </Button>
                  )}
                  {!sourceArchived &&
                    canAssign &&
                    detail.canAssignTasks &&
                    !["LegalPermitting", "Tax"].includes(detail.purpose) &&
                    !["Completed", "Cancelled"].includes(detail.status) && (
                      <Button
                        className="w-full sm:w-auto"
                        // One filled button: reviews and pricing keep it for their own step,
                        // and confirming or closing takes it once that is the next step.
                        variant={
                          detail.status === "Active" &&
                          ["General", "TenderPlanning"].includes(detail.purpose) &&
                          !["verify", "close"].includes(completionPath?.next.kind ?? "")
                            ? "default"
                            : "outline"
                        }
                        onClick={() => openTask()}
                      >
                        <Plus className="mr-2 h-4 w-4" />
                        {t("workPackages.action.addTask")}
                      </Button>
                    )}
                </div>
              </div>
              <dl className="grid gap-3 border-t border-border/80 pt-4 sm:grid-cols-3">
                <Summary
                  icon={<BriefcaseBusiness />}
                  label={t("workPackages.field.scope")}
                  value={
                    detail.kind !== "Internal"
                      ? `${detail.operationalProjectCode} · ${detail.operationalProjectName}`
                      : t("workPackages.kind.Internal")
                  }
                  href={
                    detail.operationalProjectId
                      ? `/admin/operational-projects/${detail.operationalProjectId}`
                      : undefined
                  }
                />
                <Summary
                  icon={<Users />}
                  label={t("workPackages.field.department")}
                  value={t(detail.departmentLabelKey)}
                />
                <Summary
                  icon={<Users />}
                  label={t("workPackages.field.assigner")}
                  value={detail.leadUserName}
                />
              </dl>
              {detail.status === "Active" && completionPath && (
                <section
                  data-testid="work-package-path"
                  aria-labelledby="work-package-path-title"
                  className="-mx-5 -mb-5 divide-y divide-border/80 border-t border-border/80"
                >
                  <div className="p-5">
                    <div className="flex flex-wrap items-start justify-between gap-2">
                      <div className="min-w-0">
                        <h2 id="work-package-path-title" className="font-semibold">
                          {t("workPackages.path.title")}
                        </h2>
                        <p className="text-sm text-muted-foreground">{completionPath.summary}</p>
                      </div>
                    </div>
                    <ol className="mt-3 space-y-2" aria-label={t("workPackages.path.aria")}>
                      {completionPath.steps.map((step, index) => (
                        <li
                          key={step.key}
                          aria-current={
                            step.state === "current" || step.state === "blocked"
                              ? "step"
                              : undefined
                          }
                          className="flex items-start gap-2.5 text-sm [overflow-wrap:anywhere]"
                        >
                          {completionStepMarker(step.state, index + 1)}
                          <span
                            className={cn(
                              step.state === "current" && "font-medium text-foreground",
                              step.state === "blocked" && "font-medium text-warning-strong",
                              (step.state === "done" || step.state === "pending") &&
                                "text-muted-foreground",
                            )}
                          >
                            {step.label}
                          </span>
                        </li>
                      ))}
                    </ol>
                  </div>
                  <div className="flex flex-col gap-3 p-5 sm:flex-row sm:items-start sm:justify-between">
                    <div className="flex min-w-0 gap-3">
                      <span className="mt-0.5 flex h-8 w-8 shrink-0 items-center justify-center rounded-lg bg-muted text-muted-foreground">
                        {completionPath.next.kind === "permit" ? (
                          <FileCheck2 className="h-4 w-4" aria-hidden="true" />
                        ) : completionPath.next.kind === "close" ? (
                          <Check className="h-4 w-4" aria-hidden="true" />
                        ) : (
                          <ArrowRight className="h-4 w-4" aria-hidden="true" />
                        )}
                      </span>
                      <div className="min-w-0">
                        <p className="font-medium">{completionPath.next.title}</p>
                        <p className="mt-0.5 text-sm text-muted-foreground">
                          {completionPath.next.detail}
                        </p>
                        {completionPath.disabledNote && (
                          <p className="mt-1 text-sm text-muted-foreground">
                            {completionPath.disabledNote}
                          </p>
                        )}
                      </div>
                    </div>
                    <div className="flex flex-wrap gap-2 sm:shrink-0">
                      {completionPath.next.kind === "close" && (
                        <Button onClick={() => void transitionPackage("Completed")}>
                          {t("workPackages.action.completePackage")}
                        </Button>
                      )}
                      {completionPath.next.kind === "permit" && (
                        <Button variant="outline" asChild>
                          <Link to={permitHref(completionPath.next.permitId)}>
                            <FileCheck2 className="mr-1.5 h-4 w-4" />
                            {t("workPackages.path.openPermit")}
                          </Link>
                        </Button>
                      )}
                      {completionPath.next.taskId != null && (
                        <Button variant="outline" asChild>
                          <a href={`#task-${completionPath.next.taskId}`}>
                            {t("workPackages.path.openTask")}
                          </a>
                        </Button>
                      )}
                    </div>
                  </div>
                  {detail.completionBlockers.length > 0 && (
                    <div
                      id="work-package-completion-blockers"
                      className="bg-warning-soft p-5 text-sm text-warning-strong"
                    >
                      <p className="flex items-center gap-2 font-medium">
                        <AlertTriangle className="h-4 w-4 shrink-0" aria-hidden="true" />
                        {t("workPackages.blockers.title")}
                      </p>
                      <ul className="mt-1 list-disc space-y-0.5 pl-6">
                        {detail.completionBlockers.map((code) => (
                          <li key={code}>{t(`workPackages.blockers.${code}`)}</li>
                        ))}
                      </ul>
                    </div>
                  )}
                </section>
              )}
            </div>

            {detail.purpose === "ProcurementInputPricing" && (
              // One panel for both input-price sources: the project BOQ workbook and the
              // per-supplier offers.
              <section
                className="overflow-hidden rounded-xl border bg-card"
                data-testid="work-package-input-pricing"
              >
                <div className="border-b p-4">
                  <h2 className="font-semibold flex items-center gap-2">
                    {t("workPackages.inputPricing.title")}
                    <InfoTip>{t("workPackages.inputPrice.help")}</InfoTip>
                  </h2>
                </div>
                <WorkPackageBoqSection
                  packageId={detail.id}
                  open={!["Completed", "Cancelled"].includes(detail.status)}
                  boqs={detail.boqWorkbooks ?? []}
                  canProgress={canProgress}
                  leadUserName={detail.leadUserName}
                  onChanged={() => void load()}
                  onSubmit={(boq) => void submitBoq(boq.id, boq.rowVersion)}
                  onDecide={(boq, approved) => void decideBoq(boq.id, approved, boq.rowVersion)}
                />
                <div className="flex flex-wrap items-center justify-between gap-3 border-y bg-muted/20 px-4 py-3">
                  <h3 className="text-sm font-semibold">{t("workPackages.inputPricing.offers")}</h3>
                  {canProgress && !["Completed", "Cancelled"].includes(detail.status) && (
                    <Button
                      size="sm"
                      variant={priceDecisionWaits ? "outline" : "default"}
                      onClick={() => openPriceOffer()}
                    >
                      <Plus className="mr-2 h-4 w-4" />
                      {t("workPackages.inputPrice.add")}
                    </Button>
                  )}
                </div>
                <div className="divide-y" data-testid="work-package-input-offers">
                  {detail.inputPriceOffers.map((offer) => (
                    <article
                      key={offer.id}
                      className="min-w-0 space-y-3 p-4 [overflow-wrap:anywhere]"
                    >
                      <div className="flex flex-wrap items-start justify-between gap-3">
                        <div>
                          <div className="flex flex-wrap items-center gap-2">
                            <strong>
                              {offer.vendorCode} · {offer.vendorName}
                            </strong>
                            <StatusPill tone={approvalTone(offer.status)}>
                              {t(`workPackages.businessStatus.${offer.status}`)}
                            </StatusPill>
                          </div>
                          <p className="text-sm text-muted-foreground">
                            {offer.supplierReference} · {t("workPackages.inputPrice.validUntil")}{" "}
                            {formatDate(offer.validUntil, lang)}
                          </p>
                        </div>
                        <strong>{money(offer.grandTotal, offer.currency)}</strong>
                      </div>
                      <div
                        className="@container max-w-full focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring"
                        role="region"
                        aria-label={offer.supplierReference}
                        tabIndex={0}
                      >
                        <table
                          role="table"
                          className="block w-full text-sm @[40rem]:table @[40rem]:table-fixed"
                        >
                          <thead
                            role="rowgroup"
                            className="sr-only @[40rem]:not-sr-only @[40rem]:table-header-group"
                          >
                            <tr role="row" className="text-left text-muted-foreground">
                              <th role="columnheader" scope="col" className="w-2/5 py-2">
                                {t("workPackages.inputPrice.item")}
                              </th>
                              <th role="columnheader" scope="col" className="text-right">
                                {t("workPackages.inputPrice.unit")}
                              </th>
                              <th role="columnheader" scope="col" className="text-right">
                                {t("workPackages.inputPrice.quantity")}
                              </th>
                              <th role="columnheader" scope="col" className="text-right">
                                {t("workPackages.inputPrice.unitPrice")}
                              </th>
                              <th role="columnheader" scope="col" className="text-right">
                                {t("workPackages.inputPrice.amount")}
                              </th>
                            </tr>
                          </thead>
                          <tbody
                            role="rowgroup"
                            className="block divide-y border-y @[40rem]:table-row-group @[40rem]:border-b-0"
                          >
                            {offer.lines.map((line) => (
                              <tr
                                role="row"
                                key={line.id}
                                className="block py-2 @[40rem]:table-row"
                              >
                                <td
                                  role="cell"
                                  className="mb-1 block font-medium @[40rem]:table-cell @[40rem]:py-2 @[40rem]:pr-2"
                                >
                                  {line.itemCode} · {line.description}
                                </td>
                                {(
                                  [
                                    ["unit", line.unit],
                                    ["quantity", numberFormatter().format(line.quantity)],
                                    ["unitPrice", money(line.unitPrice, offer.currency)],
                                    ["amount", money(line.amount, offer.currency)],
                                  ] as const
                                ).map(([label, value]) => (
                                  <td
                                    role="cell"
                                    key={label}
                                    className="grid grid-cols-[minmax(0,1fr)_minmax(0,1fr)] gap-x-3 py-0.5 @[40rem]:table-cell @[40rem]:pl-2"
                                  >
                                    <span
                                      aria-hidden
                                      className="text-muted-foreground @[40rem]:hidden"
                                    >
                                      {t(`workPackages.inputPrice.${label}`)}
                                    </span>
                                    <span className="block text-right tabular-nums">{value}</span>
                                  </td>
                                ))}
                              </tr>
                            ))}
                          </tbody>
                        </table>
                      </div>
                      <div className="flex flex-wrap justify-end gap-2">
                        {canProgress && ["Draft", "Rejected"].includes(offer.status) && (
                          <Button size="sm" variant="outline" onClick={() => openPriceOffer(offer)}>
                            {t("common.edit")}
                          </Button>
                        )}
                        {canProgress && ["Draft", "Rejected"].includes(offer.status) && (
                          <Button
                            size="sm"
                            variant="outline"
                            onClick={() => void submitPriceOffer(offer.id, offer.rowVersion)}
                          >
                            {t("workPackages.action.submit")}
                          </Button>
                        )}
                        {offer.status === "Submitted" &&
                          !offer.canDecide &&
                          !onBehalfOf("InputPriceOffer", offer.id) && (
                            <span className="text-xs text-muted-foreground">
                              {t("approvalEmail.awaiting", {
                                name: offer.approvalApproverName ?? detail.leadUserName,
                              })}
                            </span>
                          )}
                        {(offer.canDecide ||
                          (offer.status === "Submitted" &&
                            onBehalfOf("InputPriceOffer", offer.id))) && (
                          <>
                            <OnBehalfBadge name={onBehalfOf("InputPriceOffer", offer.id)} />
                            <Button
                              size="sm"
                              variant="outline"
                              onClick={() =>
                                void decidePriceOffer(offer.id, false, offer.rowVersion)
                              }
                            >
                              {t("common.reject")}
                            </Button>
                            <Button
                              size="sm"
                              onClick={() =>
                                void decidePriceOffer(offer.id, true, offer.rowVersion)
                              }
                            >
                              {t("common.approve")}
                            </Button>
                          </>
                        )}
                      </div>
                      <DelegatedDecisionHistory
                        source="InputPriceOffer"
                        recordId={offer.id}
                        version={offer.rowVersion}
                        className="mt-2"
                      />
                    </article>
                  ))}
                  {detail.inputPriceOffers.length === 0 && (
                    <p className="p-6 text-center text-sm text-muted-foreground">
                      {t("workPackages.inputPrice.empty")}
                    </p>
                  )}
                </div>
              </section>
            )}

            {(detail.purpose === "FinanceCommercialReview" ||
              detail.purpose === "FinanceTenderReview") && (
              <section className="rounded-xl border bg-card p-4">
                <div className="mb-4 flex flex-wrap items-center justify-between gap-2">
                  <div>
                    <h2 className="font-semibold flex items-center gap-2">
                      {t(`workPackages.review.title.${detail.purpose}`)}
                      <InfoTip>{t("workPackages.review.help")}</InfoTip>
                    </h2>
                  </div>
                  <StatusPill tone={approvalTone(detail.financeReview?.status ?? "Draft")}>
                    {t(`workPackages.businessStatus.${detail.financeReview?.status ?? "Draft"}`)}
                  </StatusPill>
                </div>
                <div className="grid gap-3 sm:grid-cols-2">
                  {detail.purpose === "FinanceCommercialReview" && (
                    <>
                      <ReviewCheck
                        label={t("workPackages.review.contractConditions")}
                        checked={reviewForm.contractConditionsReviewed}
                        disabled={
                          !canProgress ||
                          detail.financeReview?.status === "Submitted" ||
                          detail.financeReview?.status === "Approved"
                        }
                        onChange={(contractConditionsReviewed) =>
                          setReviewForm((current) => ({ ...current, contractConditionsReviewed }))
                        }
                      />
                      <ReviewCheck
                        label={t("workPackages.review.paymentTerms")}
                        checked={reviewForm.paymentTermsReviewed}
                        disabled={
                          !canProgress ||
                          detail.financeReview?.status === "Submitted" ||
                          detail.financeReview?.status === "Approved"
                        }
                        onChange={(paymentTermsReviewed) =>
                          setReviewForm((current) => ({ ...current, paymentTermsReviewed }))
                        }
                      />
                    </>
                  )}
                  <ReviewCheck
                    label={t("workPackages.review.guarantees")}
                    checked={reviewForm.guaranteesReviewed}
                    disabled={
                      !canProgress ||
                      detail.financeReview?.status === "Submitted" ||
                      detail.financeReview?.status === "Approved"
                    }
                    onChange={(guaranteesReviewed) =>
                      setReviewForm((current) => ({ ...current, guaranteesReviewed }))
                    }
                  />
                  {detail.purpose === "FinanceTenderReview" && (
                    <ReviewCheck
                      label={t("workPackages.review.financialDossier")}
                      checked={reviewForm.financialDossierReviewed}
                      disabled={
                        !canProgress ||
                        detail.financeReview?.status === "Submitted" ||
                        detail.financeReview?.status === "Approved"
                      }
                      onChange={(financialDossierReviewed) =>
                        setReviewForm((current) => ({ ...current, financialDossierReviewed }))
                      }
                    />
                  )}
                  <Field label={t("workPackages.review.findings")} className="sm:col-span-2">
                    <Textarea
                      maxLength={4000}
                      disabled={
                        !canProgress ||
                        detail.financeReview?.status === "Submitted" ||
                        detail.financeReview?.status === "Approved"
                      }
                      value={reviewForm.findings ?? ""}
                      onChange={(event) =>
                        setReviewForm((current) => ({ ...current, findings: event.target.value }))
                      }
                    />
                  </Field>
                </div>
                <div className="mt-4 flex flex-wrap justify-end gap-2">
                  {canProgress &&
                    (!detail.financeReview ||
                      ["Draft", "Rejected"].includes(detail.financeReview.status)) && (
                      <Button variant="outline" onClick={() => void saveFinanceReview()}>
                        {t("common.save")}
                      </Button>
                    )}
                  {canProgress && detail.financeReview?.status === "Draft" && (
                    <Button onClick={() => void submitFinanceReview()}>
                      {t("workPackages.action.submit")}
                    </Button>
                  )}
                  {detail.financeReview?.status === "Submitted" &&
                    !detail.financeReview.canDecide &&
                    !onBehalfOf("FinanceReview", detail.id) && (
                      <span className="text-xs text-muted-foreground">
                        {t("approvalEmail.awaiting", {
                          name: detail.financeReview.approvalApproverName ?? detail.leadUserName,
                        })}
                      </span>
                    )}
                  {(detail.financeReview?.canDecide ||
                    (detail.financeReview?.status === "Submitted" &&
                      onBehalfOf("FinanceReview", detail.id))) && (
                    <>
                      <OnBehalfBadge name={onBehalfOf("FinanceReview", detail.id)} />
                      <Button variant="outline" onClick={() => void decideFinanceReview(false)}>
                        {t("common.reject")}
                      </Button>
                      <Button onClick={() => void decideFinanceReview(true)}>
                        {t("common.approve")}
                      </Button>
                    </>
                  )}
                </div>
                <DelegatedDecisionHistory
                  source="FinanceReview"
                  recordId={detail.id}
                  version={detail.financeReview?.status}
                  className="px-4 pb-4"
                />
              </section>
            )}

            <section className="rounded-xl border bg-card">
              <div className="flex items-center justify-between border-b p-4">
                <div>
                  <h2 className="font-semibold flex items-center gap-2">
                    {t("workPackages.tasks.title")}
                    <InfoTip>{t("workPackages.tasks.helpCollaborators")}</InfoTip>
                  </h2>
                </div>
                <div className="flex items-center gap-3">
                  <div className="flex gap-1">
                    {(["list", "gantt"] as const).map((value) => (
                      <Button
                        key={value}
                        type="button"
                        size="sm"
                        variant={taskView === value ? "secondary" : "ghost"}
                        aria-pressed={taskView === value}
                        onClick={() => setTaskView(value)}
                      >
                        {t(`scheduleGantt.view.${value}`)}
                      </Button>
                    ))}
                  </div>
                  <span className="text-sm font-medium tabular-nums">
                    {detail.progressPercent}%
                  </span>
                </div>
              </div>
              <Progress
                value={detail.progressPercent}
                aria-label={t("workPackages.progress.percent")}
                className="h-1.5 rounded-none"
              />
              {detail.tasks.length > 0 && (
                <TaskPriorityFilter
                  id="work-task-priority-filter"
                  value={priorityFilter}
                  onChange={(value) => setPriorityChoice({ packageId: detail.id, value })}
                  className="justify-end border-t px-4 py-2"
                />
              )}
              {taskView === "gantt" && (
                <WorkPackageGantt
                  tasks={shownTasks.map(({ task }) => task)}
                  items={publishedItems}
                  scheduleHidden={Boolean(detail.operationalProjectId) && !projectSchedule}
                  canEdit={canChangeTasks}
                  onOpenTask={openTaskDialog}
                  onAddTask={
                    canChangeTasks && detail.purpose !== "LegalPermitting"
                      ? (item) => openTask(undefined, undefined, item)
                      : undefined
                  }
                  onMoveTask={moveTask}
                />
              )}
              {taskView === "list" && (
                <div className="divide-y">
                  {shownTasks.map(({ task, depth }) => renderTask(task, depth))}
                  {detail.tasks.length > 0 && shownTasks.length === 0 && (
                    <p className="p-6 text-center text-sm text-muted-foreground">
                      {t("taskPriority.noMatch")}
                    </p>
                  )}
                  {detail.tasks.length === 0 && (
                    <div className="p-10 text-center text-sm text-muted-foreground">
                      {t("workPackages.tasks.emptyAssigner")}
                    </div>
                  )}
                </div>
              )}
            </section>

            {approvalDeliveries.length > 0 && (
              <section
                data-testid="approval-email-history"
                className="min-w-0 overflow-hidden rounded-xl border bg-card"
              >
                <div className="flex flex-wrap items-center justify-between gap-3 border-b p-4">
                  <h2 className="font-semibold">{t("approvalEmail.delivery")}</h2>
                  <Button variant="outline" size="sm" onClick={() => void load()}>
                    {t("common.refresh")}
                  </Button>
                </div>
                <div className="divide-y">
                  {approvalDeliveries.map((email) => (
                    <div
                      key={email.id}
                      className="flex min-w-0 flex-col gap-2 p-4 text-sm sm:flex-row sm:items-start sm:justify-between sm:gap-4"
                    >
                      <div className="min-w-0 space-y-1">
                        <p className="break-words font-medium">
                          {email.recordType === "InputPriceOffer"
                            ? detail.inputPriceOffers.find((offer) => offer.id === email.recordId)
                                ?.supplierReference
                            : email.recordType === "ProjectBoqRevision"
                              ? `BOQ R${
                                  detail.boqWorkbooks?.find((boq) => boq.id === email.recordId)
                                    ?.revisionNumber ?? ""
                                }`
                              : t(`workPackages.purpose.${detail.purpose}`)}
                        </p>
                        <p className="break-all text-muted-foreground">{email.toEmail}</p>
                        {(email.ccEmails?.length ?? 0) > 0 && (
                          <p className="break-all text-muted-foreground">
                            CC: {email.ccEmails.join(", ")}
                          </p>
                        )}
                      </div>
                      <StatusPill
                        tone={
                          email.status === "NeedsAction"
                            ? "danger"
                            : email.status === "Sent"
                              ? "success"
                              : "info"
                        }
                        className="w-fit shrink-0"
                      >
                        {t(`approvalQueue.status.${email.status}`)}
                      </StatusPill>
                    </div>
                  ))}
                </div>
                {approvalDeliveries.some(
                  (email) => email.status === "Sending" || email.status === "NeedsAction",
                ) && (
                  <p className="border-t p-4 text-sm text-muted-foreground">
                    {t("approvalEmail.reviewHint")}
                  </p>
                )}
              </section>
            )}
          </>
        ) : (
          <WorkPackageList state={state} />
        )}
      </div>

      {priorityChange.reasonDialog}
      <ReasonDialog
        open={rejection !== null}
        title={t("workPackages.decision.reason")}
        confirmLabel={t("common.reject")}
        onCancel={cancelRejection}
        onConfirm={(reason) => void confirmRejection(reason)}
      />
      <Dialog open={Boolean(detail && taskId)} onOpenChange={(open) => !open && closeTask()}>
        <DialogContent
          aria-describedby={undefined}
          className="max-h-[90vh] overflow-y-auto sm:max-w-2xl"
        >
          {detail && taskId && (
            <WorkTaskDetail
              t={t}
              lang={lang}
              detail={detail}
              task={openedTask}
              summary={openedTask && renderTask(openedTask, 0, true)}
              onPriorityChange={(priority) =>
                openedTask && priorityChange.request(openedTask, priority)
              }
              onExplainOverrun={
                openedTask &&
                canChangeTasks &&
                ["Planned", "InProgress"].includes(openedTask.status)
                  ? (reason) =>
                      void moveTask(
                        openedTask,
                        {
                          start: openedTask.plannedStart.slice(0, 10),
                          end: openedTask.plannedEnd.slice(0, 10),
                        },
                        reason,
                      )
                  : undefined
              }
              attachmentsOpen={attachmentsOpen}
              onOpenAttachments={() => openedTask && void openAttachments(openedTask)}
            />
          )}
        </DialogContent>
      </Dialog>

      <Dialog open={packageOpen} onOpenChange={setPackageOpen}>
        <DialogContent className="max-h-[90vh] overflow-y-auto sm:max-w-2xl">
          <DialogHeader className="pr-6">
            <DialogTitle>
              {packageForm.sourceQuoteId && packageForm.purpose === "ProcurementInputPricing"
                ? t("workPackages.create.inputPriceForQuoteCode", {
                    quote: sourceQuoteCode ?? `#${packageForm.sourceQuoteId}`,
                  })
                : t("workPackages.create.title")}
            </DialogTitle>
            <DialogDescription>{t("workPackages.create.assignerHint")}</DialogDescription>
          </DialogHeader>
          {packageForm.sourceQuoteId && (
            <p
              className="rounded-lg border bg-muted p-3 text-sm"
              data-testid="work-package-source-quote"
            >
              {t("workPackages.field.sourceQuote")}:{" "}
              {sourceQuoteCode ?? `#${packageForm.sourceQuoteId}`}
            </p>
          )}
          <div className="grid gap-4 sm:grid-cols-2">
            <Field label={t("workPackages.field.type")} {...packageFieldProps("type")}>
              <Select
                value={packageForm.kind}
                onValueChange={(value: WorkPackageKind) =>
                  setPackageForm((current) => ({
                    ...current,
                    kind: value,
                    purpose: "General",
                    operationalProjectId: null,
                    sourceOpportunityId: null,
                    sourceQuoteId: null,
                    sourceTenderId: null,
                    departmentRoleGroupId: 0,
                    participantDepartmentRoleGroupIds: [],
                    leadUserId: 0,
                  }))
                }
              >
                <SelectTrigger {...packageControlProps("type")}>
                  <SelectValue />
                </SelectTrigger>
                <SelectContent>
                  <SelectItem value="Project">{t("workPackages.kind.Project")}</SelectItem>
                  {canAssign && (
                    <SelectItem value="Internal">{t("workPackages.kind.Internal")}</SelectItem>
                  )}
                </SelectContent>
              </Select>
            </Field>
            {packageForm.kind === "Project" && (
              <Field label={t("workPackages.field.purpose")} {...packageFieldProps("purpose")}>
                <Select
                  disabled={packageForm.sourceTenderId != null || packageForm.sourceQuoteId != null}
                  value={packageForm.purpose}
                  onValueChange={(purpose: WorkPackagePurpose) => {
                    const code =
                      purpose === "ProcurementInputPricing"
                        ? "PROCUREMENT"
                        : purpose.startsWith("Finance")
                          ? "FINANCE"
                          : "";
                    const department = options.departments.find((group) => group.code === code);
                    setPackageForm((current) => ({
                      ...current,
                      purpose,
                      departmentRoleGroupId: department?.id ?? 0,
                      leadUserId: 0,
                    }));
                  }}
                >
                  <SelectTrigger
                    {...packageControlProps("purpose")}
                    data-testid="work-package-purpose"
                  >
                    <SelectValue />
                  </SelectTrigger>
                  <SelectContent>
                    <SelectItem value="General">{t("workPackages.purpose.General")}</SelectItem>
                    <SelectItem value="ProcurementInputPricing">
                      {t("workPackages.purpose.ProcurementInputPricing")}
                    </SelectItem>
                    <SelectItem value="FinanceCommercialReview">
                      {t("workPackages.purpose.FinanceCommercialReview")}
                    </SelectItem>
                    <SelectItem value="FinanceTenderReview">
                      {t("workPackages.purpose.FinanceTenderReview")}
                    </SelectItem>
                    {packageForm.sourceTenderId != null && (
                      <SelectItem value="TenderPlanning">
                        {t("workPackages.purpose.TenderPlanning")}
                      </SelectItem>
                    )}
                  </SelectContent>
                </Select>
              </Field>
            )}
            {packageForm.kind !== "Internal" && (
              <Field
                label={t("workPackages.field.project")}
                {...packageFieldProps("project", true)}
              >
                <Select
                  disabled={packageForm.sourceTenderId != null || packageForm.sourceQuoteId != null}
                  value={packageForm.operationalProjectId?.toString() ?? ""}
                  onValueChange={(value) =>
                    setPackageForm((current) => ({
                      ...current,
                      operationalProjectId: Number(value),
                    }))
                  }
                >
                  <SelectTrigger
                    {...packageControlProps("project", true)}
                    data-testid="work-package-project"
                  >
                    <SelectValue placeholder={t("workPackages.placeholder.project")} />
                  </SelectTrigger>
                  <SelectContent>
                    {projects.map((project) => (
                      <SelectItem key={project.id} value={String(project.id)}>
                        {project.code} · {project.name}
                      </SelectItem>
                    ))}
                  </SelectContent>
                </Select>
              </Field>
            )}
            <Field
              label={t("workPackages.field.name")}
              {...packageFieldProps("name", true)}
              className="sm:col-span-2"
            >
              <Input
                {...packageControlProps("name", true)}
                data-testid="work-package-name"
                maxLength={300}
                value={packageForm.name}
                onChange={(event) =>
                  setPackageForm((current) => ({ ...current, name: event.target.value }))
                }
              />
            </Field>
            <Field
              label={t("workPackages.field.department")}
              {...packageFieldProps("department", true)}
            >
              <Select
                disabled={
                  packageForm.purpose !== "General" && packageForm.purpose !== "TenderPlanning"
                }
                value={
                  packageForm.departmentRoleGroupId ? String(packageForm.departmentRoleGroupId) : ""
                }
                onValueChange={(value) =>
                  setPackageForm((current) => ({
                    ...current,
                    departmentRoleGroupId: Number(value),
                    participantDepartmentRoleGroupIds:
                      current.participantDepartmentRoleGroupIds.filter(
                        (id) => id !== Number(value),
                      ),
                    leadUserId: 0,
                  }))
                }
              >
                <SelectTrigger
                  {...packageControlProps("department", true)}
                  data-testid="work-package-department"
                >
                  <SelectValue />
                </SelectTrigger>
                <SelectContent>
                  {availableDepartments.map((group) => (
                    <SelectItem key={group.id} value={String(group.id)}>
                      {t(group.labelKey)}
                    </SelectItem>
                  ))}
                </SelectContent>
              </Select>
            </Field>
            <Field label={t("workPackages.field.assigner")} {...packageFieldProps("lead", true)}>
              <div data-testid="work-package-lead">
                <SearchableSelect
                  {...packageControlProps("lead", true)}
                  required
                  value={packageForm.leadUserId ? String(packageForm.leadUserId) : ""}
                  onChange={(value) =>
                    setPackageForm((current) => ({ ...current, leadUserId: Number(value) }))
                  }
                  ariaLabel={t("workPackages.field.assigner")}
                  options={departmentUsers.map((user) => personOption(user, t))}
                />
              </div>
            </Field>
            {packageForm.kind === "Internal" && (
              <Field label={t("workPackages.field.participants")} className="sm:col-span-2">
                <ChoiceGrid
                  emptyLabel={t("workPackages.participants.none")}
                  items={options.departments
                    .filter((group) => group.id !== packageForm.departmentRoleGroupId)
                    .map((group) => ({ id: group.id, label: t(group.labelKey) }))}
                  selected={packageForm.participantDepartmentRoleGroupIds}
                  onChange={(participantDepartmentRoleGroupIds) =>
                    setPackageForm((current) => ({ ...current, participantDepartmentRoleGroupIds }))
                  }
                />
              </Field>
            )}
            <Field
              label={t("workPackages.field.start")}
              {...packageFieldProps("start", packageForm.purpose === "TenderPlanning")}
            >
              <Input
                {...packageControlProps("start", packageForm.purpose === "TenderPlanning")}
                data-testid="work-package-start"
                type="date"
                value={dateValue(packageForm.plannedStart)}
                onChange={(event) =>
                  setPackageForm((current) => ({
                    ...current,
                    plannedStart: event.target.value ? apiDate(event.target.value) : null,
                  }))
                }
              />
            </Field>
            <Field
              label={t("workPackages.field.end")}
              {...packageFieldProps("end", packageForm.purpose === "TenderPlanning")}
            >
              <Input
                {...packageControlProps("end", packageForm.purpose === "TenderPlanning")}
                data-testid="work-package-end"
                type="date"
                value={dateValue(packageForm.plannedEnd)}
                onChange={(event) =>
                  setPackageForm((current) => ({
                    ...current,
                    plannedEnd: event.target.value ? apiDate(event.target.value) : null,
                  }))
                }
              />
            </Field>
            <Field
              label={t("workPackages.field.description")}
              {...packageFieldProps("description")}
              className="sm:col-span-2"
            >
              <Textarea
                {...packageControlProps("description")}
                maxLength={4000}
                value={packageForm.description ?? ""}
                onChange={(event) =>
                  setPackageForm((current) => ({ ...current, description: event.target.value }))
                }
              />
            </Field>
          </div>
          {packageSaveError && (
            <p role="alert" className="text-sm text-destructive">
              {packageSaveError}
            </p>
          )}
          <DialogFooter>
            <Button variant="outline" onClick={() => setPackageOpen(false)}>
              {t("common.cancel")}
            </Button>
            <Button disabled={saving} onClick={() => void savePackage()}>
              {t("workPackages.action.create")}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>

      <Dialog open={packageEditOpen} onOpenChange={setPackageEditOpen}>
        <DialogContent className="max-h-[90vh] overflow-y-auto sm:max-w-xl">
          <DialogHeader>
            <DialogTitle>{t("workPackages.edit.title")}</DialogTitle>
            <DialogDescription>{t("workPackages.edit.help")}</DialogDescription>
          </DialogHeader>
          {detail && packageEditForm && (
            <div className="grid gap-4 sm:grid-cols-2">
              {detail.kind !== "Internal" && (
                <Field label={t("workPackages.field.assigner")} className="sm:col-span-2">
                  <div data-testid="work-package-edit-assigner">
                    <SearchableSelect
                      value={packageEditForm.leadUserId ? String(packageEditForm.leadUserId) : ""}
                      onChange={(value) =>
                        setPackageEditForm((current) =>
                          current ? { ...current, leadUserId: Number(value) } : current,
                        )
                      }
                      ariaLabel={t("workPackages.field.assigner")}
                      options={editAssigners.map((user) => personOption(user, t))}
                    />
                  </div>
                </Field>
              )}
              <Field label={t("workPackages.field.name")} className="sm:col-span-2">
                <Input
                  maxLength={300}
                  value={packageEditForm.name}
                  onChange={(event) =>
                    setPackageEditForm((current) =>
                      current ? { ...current, name: event.target.value } : current,
                    )
                  }
                />
              </Field>
              <Field label={t("workPackages.field.start")}>
                <Input
                  type="date"
                  value={dateValue(packageEditForm.plannedStart)}
                  onChange={(event) =>
                    setPackageEditForm((current) =>
                      current
                        ? {
                            ...current,
                            plannedStart: event.target.value ? apiDate(event.target.value) : null,
                          }
                        : current,
                    )
                  }
                />
              </Field>
              <Field label={t("workPackages.field.end")}>
                <Input
                  type="date"
                  value={dateValue(packageEditForm.plannedEnd)}
                  onChange={(event) =>
                    setPackageEditForm((current) =>
                      current
                        ? {
                            ...current,
                            plannedEnd: event.target.value ? apiDate(event.target.value) : null,
                          }
                        : current,
                    )
                  }
                />
              </Field>
              <Field label={t("workPackages.field.description")} className="sm:col-span-2">
                <Textarea
                  maxLength={4000}
                  value={packageEditForm.description ?? ""}
                  onChange={(event) =>
                    setPackageEditForm((current) =>
                      current ? { ...current, description: event.target.value } : current,
                    )
                  }
                />
              </Field>
            </div>
          )}
          <DialogFooter>
            <Button variant="outline" onClick={() => setPackageEditOpen(false)}>
              {t("common.cancel")}
            </Button>
            <Button disabled={saving || !packageEditForm} onClick={() => void saveEditedPackage()}>
              {t("common.save")}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>

      <Dialog
        open={!!approvalPreview}
        onOpenChange={(open) => {
          if (!open && !approvalBusy) setApprovalPreview(null);
        }}
      >
        <DialogContent className="flex max-h-[92dvh] w-[calc(100%_-_2rem)] max-w-4xl flex-col overflow-hidden">
          <DialogHeader>
            <DialogTitle>{t("approvalEmail.preview")}</DialogTitle>
            <DialogDescription>{t("approvalEmail.confirmHint")}</DialogDescription>
          </DialogHeader>
          {approvalPreview && (
            <div className="min-h-0 space-y-3 overflow-y-auto p-1.5">
              <div className="space-y-2">
                <Label htmlFor="approval-approver">{t("approvalEmail.approver")}</Label>
                <SearchableSelect
                  id="approval-approver"
                  value={approverId?.toString() ?? ""}
                  onChange={(value) => void chooseApprover(Number(value))}
                  options={approvers.map((option) => ({
                    value: String(option.userId),
                    label: option.name,
                    hint: [personOption(option, t).hint, option.email].filter(Boolean).join(" · "),
                    keywords: `${option.email} ${option.roleName ?? ""}`,
                  }))}
                  placeholder={t("approvalEmail.approverPlaceholder")}
                  searchPlaceholder={t("approvalEmail.approverSearch")}
                  emptyText={t("approvalEmail.approverEmpty")}
                  ariaLabel={t("approvalEmail.approver")}
                  disabled={approvalBusy}
                />
                <p className="text-xs text-muted-foreground">{t("approvalEmail.approverHint")}</p>
                {approverNamesWithoutEmail.length > 0 && (
                  <p role="alert" className="text-sm text-destructive">
                    {t("contracts.review.noEmailHidden", {
                      names: approverNamesWithoutEmail.join(", "),
                    })}
                  </p>
                )}
              </div>
              <div className="space-y-2">
                <p className="text-sm font-medium">{t("approvalEmail.cc")}</p>
                <PeopleChecklist
                  people={emailContacts.filter((contact) => contact.userId !== approverId)}
                  selected={approvalCcIds}
                  onChange={chooseCc}
                />
                <p className="text-xs text-muted-foreground">
                  {t("approvalEmail.ccPickHintViewers")}
                </p>
                {approvalError && (
                  <p role="alert" className="text-sm text-destructive">
                    {approvalError}
                  </p>
                )}
              </div>
              {approverId === null ? (
                <p role="status" className="rounded-md border bg-muted/40 p-3 text-sm">
                  {t("approvalEmail.pickToPreview")}
                </p>
              ) : approvalPreview.emailEnabled ? (
                <>
                  <p className="break-words text-sm">
                    <strong>{t("contractReminder.subject")}: </strong>
                    {approvalPreview.subject}
                  </p>
                  <iframe
                    title={t("approvalEmail.preview")}
                    srcDoc={approvalPreview.body}
                    sandbox=""
                    className="h-96 w-full rounded border bg-card"
                  />
                </>
              ) : (
                <p role="status" className="rounded-md border bg-muted/40 p-3 text-sm">
                  {t("approvalEmail.disabledNotice")}
                </p>
              )}
            </div>
          )}
          <DialogFooter>
            <Button
              variant="outline"
              disabled={approvalBusy}
              onClick={() => setApprovalPreview(null)}
            >
              {t("common.cancel")}
            </Button>
            <Button
              disabled={approvalBusy || approverId === null}
              onClick={() => void confirmApproval()}
            >
              {t("approvalEmail.confirm")}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>
      <PriceOfferDialog
        open={priceOpen}
        onOpenChange={(value) => {
          setPriceOpen(value);
          if (!value) resetPriceForm();
        }}
        editing={priceEditing !== null}
        form={priceForm}
        setForm={setPriceForm}
        vendors={options.vendors}
        saving={saving}
        onSave={() => void savePriceOffer()}
        t={t}
      />

      <Dialog open={taskOpen} onOpenChange={setTaskOpen}>
        <DialogContent className="max-h-[90vh] overflow-y-auto sm:max-w-2xl">
          <DialogHeader>
            <DialogTitle>
              {t(taskEditing ? "workPackages.task.edit" : "workPackages.task.create")}
            </DialogTitle>
            <DialogDescription>
              {t(
                taskEditing?.meetingSource
                  ? "workPackages.task.meetingHelp"
                  : "workPackages.task.help",
              )}
            </DialogDescription>
          </DialogHeader>
          <div className="grid gap-4 sm:grid-cols-2">
            {taskEditing?.parentTaskId && (
              <p className="text-sm text-muted-foreground sm:col-span-2">
                {t("workPackages.field.parentTask")}:{" "}
                {detail?.tasks.find((task) => task.id === taskEditing.parentTaskId)?.title}
              </p>
            )}
            {!taskEditing && (detail?.tasks.length ?? 0) > 0 && (
              <Field label={t("workPackages.field.parentTask")} className="sm:col-span-2">
                <Select
                  value={taskForm.parentTaskId?.toString() ?? "none"}
                  onValueChange={(value) =>
                    setTaskForm((current) => ({
                      ...current,
                      parentTaskId: value === "none" ? null : Number(value),
                      wbsCode: suggestTaskWbsCode(
                        detail?.tasks ?? [],
                        value === "none" ? null : Number(value),
                      ),
                    }))
                  }
                >
                  <SelectTrigger>
                    <SelectValue />
                  </SelectTrigger>
                  <SelectContent>
                    <SelectItem value="none">{t("workPackages.parent.none")}</SelectItem>
                    {detail?.tasks
                      .filter(
                        (task) =>
                          !task.kpiDefinitionId && ["Planned", "InProgress"].includes(task.status),
                      )
                      .map((task) => (
                        <SelectItem key={task.id} value={String(task.id)}>
                          {task.wbsCode} · {task.title}
                        </SelectItem>
                      ))}
                  </SelectContent>
                </Select>
              </Field>
            )}
            <Field label={t("workPackages.field.wbs")}>
              <Input
                required
                maxLength={120}
                value={taskForm.wbsCode}
                aria-invalid={taskWbsDuplicate}
                aria-describedby="work-task-wbs-help"
                onChange={(event) =>
                  setTaskForm((current) => ({ ...current, wbsCode: event.target.value }))
                }
              />
              <p
                id="work-task-wbs-help"
                className={cn(
                  "text-xs",
                  taskWbsDuplicate ? "text-destructive" : "text-muted-foreground",
                )}
              >
                {t(
                  taskWbsDuplicate
                    ? "workPackages.validation.wbsDuplicate"
                    : "workPackages.field.wbsHelp",
                )}
              </p>
            </Field>
            <Field label={t("workPackages.field.taskName")}>
              <Input
                maxLength={300}
                value={taskForm.title}
                onChange={(event) =>
                  setTaskForm((current) => ({ ...current, title: event.target.value }))
                }
              />
            </Field>
            {projectSchedule?.publishedRevisionId && (
              <Field
                label={t("operationalProjects.schedule.milestone")}
                className="sm:col-span-2"
                required
              >
                <Select
                  value={taskForm.projectScheduleNodeId ?? ""}
                  onValueChange={(value) =>
                    setTaskForm((current) => ({ ...current, projectScheduleNodeId: value }))
                  }
                >
                  <SelectTrigger>
                    <SelectValue placeholder={t("operationalProjects.schedule.chooseMilestone")} />
                  </SelectTrigger>
                  <SelectContent>
                    {publishedItems.map((item) => (
                      <SelectItem key={item.nodeId} value={item.nodeId}>
                        {item.wbsCode} · {item.title} ({item.plannedStart} – {item.plannedEnd})
                      </SelectItem>
                    ))}
                  </SelectContent>
                </Select>
                {!taskForm.projectScheduleNodeId && (
                  <p className="text-xs text-muted-foreground">
                    {t("operationalProjects.schedule.milestoneRequired")}
                  </p>
                )}
              </Field>
            )}
            {detail?.kind === "Internal" && (
              <Field label={t("workPackages.field.department")}>
                <Select
                  value={taskForm.departmentRoleGroupId?.toString() ?? ""}
                  onValueChange={(value) =>
                    setTaskForm((current) => ({
                      ...current,
                      departmentRoleGroupId: Number(value),
                      assigneeUserId: 0,
                      approverUserId: null,
                      ccUserIds: [],
                    }))
                  }
                >
                  <SelectTrigger>
                    <SelectValue />
                  </SelectTrigger>
                  <SelectContent>
                    {detail.participantDepartments.map((group) => (
                      <SelectItem key={group.id} value={String(group.id)}>
                        {t(group.labelKey)}
                      </SelectItem>
                    ))}
                  </SelectContent>
                </Select>
              </Field>
            )}
            <Field label={t("workPackages.field.assignee")}>
              <SearchableSelect
                value={taskForm.assigneeUserId ? String(taskForm.assigneeUserId) : ""}
                onChange={(value) =>
                  setTaskForm((current) => ({
                    ...current,
                    assigneeUserId: Number(value),
                    ccUserIds: current.ccUserIds.filter((id) => id !== Number(value)),
                    approverUserId:
                      current.approverUserId === Number(value) ? null : current.approverUserId,
                  }))
                }
                ariaLabel={t("workPackages.field.assignee")}
                options={taskUsers.map((user) => personOption(user, t))}
              />
            </Field>
            <Field
              label={t(
                detail?.purpose === "TenderPlanning"
                  ? "workPackages.field.independentApprover"
                  : kpiShown
                    ? "workPackages.field.approver"
                    : "workPackages.taskDetail.confirmer",
              )}
              required={approverRequired}
            >
              <SearchableSelect
                value={taskForm.approverUserId?.toString() ?? ""}
                onChange={(value) =>
                  setTaskForm((current) => ({ ...current, approverUserId: Number(value) }))
                }
                ariaLabel={t(
                  kpiShown ? "workPackages.field.approver" : "workPackages.taskDetail.confirmer",
                )}
                placeholder={t("people.select")}
                // The saved confirmer stays selectable; the server accepts an unchanged one.
                options={approverCandidates
                  .filter((user) => user.userId === taskEditing?.approverUserId || canConfirm(user))
                  .map((user) => personOption(user, t))}
              />
              {/* The approver gets the confirmation request by email (FR-042). */}
              {approversWithoutEmail.length > 0 && (
                <p role="alert" className="text-xs text-destructive">
                  {t("contracts.review.noEmailHidden", {
                    names: approversWithoutEmail.map((user) => user.name).join(", "),
                  })}
                </p>
              )}
            </Field>
            <Field label={t("workPackages.field.start")}>
              <Input
                type="date"
                value={taskForm.plannedStart}
                onChange={(event) =>
                  setTaskForm((current) => ({ ...current, plannedStart: event.target.value }))
                }
              />
            </Field>
            <Field label={t("workPackages.field.end")}>
              <Input
                type="date"
                value={taskForm.plannedEnd}
                onChange={(event) =>
                  setTaskForm((current) => ({ ...current, plannedEnd: event.target.value }))
                }
              />
            </Field>
            {detail?.kind !== "Internal" && (
              <TaskKpiField
                t={t}
                kpi={taskKpi}
                enabled={kpiEnabled}
                onEnabledChange={setKpiEnabled}
                onChange={(kpiDefinitionId) =>
                  setTaskForm((current) => ({ ...current, kpiDefinitionId }))
                }
              />
            )}
            <Field label={t("taskPriority.label")}>
              <TaskPrioritySelect
                value={taskForm.priority}
                onChange={(priority) => setTaskForm((current) => ({ ...current, priority }))}
              />
            </Field>
            {taskEditing && (
              <TaskPriorityReasonField
                value={taskForm.priority}
                original={taskEditing.priority}
                reason={taskForm.priorityReason ?? ""}
                onReasonChange={(priorityReason) =>
                  setTaskForm((current) => ({ ...current, priorityReason }))
                }
              />
            )}
            <Field label={t("workPackages.field.predecessors")} className="sm:col-span-2">
              <ChoiceGrid
                emptyLabel={
                  taskEditing
                    ? t("workPackages.predecessors.noneEligible")
                    : t("workPackages.predecessors.none")
                }
                items={(detail?.tasks ?? [])
                  .filter(
                    (task) => task.status !== "Disabled" && !unavailablePredecessorIds.has(task.id),
                  )
                  .map((task) => ({ id: task.id, label: `${task.wbsCode} · ${task.title}` }))}
                selected={taskForm.predecessorTaskIds}
                onChange={(predecessorTaskIds) =>
                  setTaskForm((current) => ({ ...current, predecessorTaskIds }))
                }
              />
              {taskEditing && (
                <p className="text-sm text-muted-foreground">
                  {t("workPackages.predecessors.cycleHelp")}
                </p>
              )}
            </Field>
            <Field label={t("workPackages.field.cc")} className="sm:col-span-2">
              <PeopleChecklist
                people={taskUsers.filter((user) => user.userId !== taskForm.assigneeUserId)}
                selected={taskForm.ccUserIds}
                onChange={(ccUserIds) => setTaskForm((current) => ({ ...current, ccUserIds }))}
              />
            </Field>
            <Field label={t("workPackages.field.description")} className="sm:col-span-2">
              <Textarea
                maxLength={4000}
                value={taskForm.description ?? ""}
                onChange={(event) =>
                  setTaskForm((current) => ({ ...current, description: event.target.value }))
                }
              />
            </Field>
            {has(ADMIN_PERMS.workPackagesProgress) && (
              <Field
                label={t("workPackages.attachments.addFiles")}
                htmlFor="work-task-files"
                className="sm:col-span-2"
              >
                <MultiFilePicker
                  id="work-task-files"
                  files={taskFiles}
                  onChange={(files) => selectTaskFiles(files, "form")}
                  accept={TASK_FILE_EXTENSIONS.join(",")}
                  maxFiles={10}
                  maxSizeMb={taskUploadLimitMb}
                  hint={t("workPackages.attachments.fileTypes")}
                  disabled={saving}
                  testId="work-task-files"
                />
              </Field>
            )}
          </div>
          <DialogFooter>
            <Button variant="outline" onClick={() => setTaskOpen(false)}>
              {t("common.cancel")}
            </Button>
            <Button disabled={saving} onClick={() => void saveTask()}>
              {t("common.save")}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>

      {overrunDialog}

      <Dialog open={attachmentsOpen} onOpenChange={setAttachmentsOpen}>
        <DialogContent className="max-h-[90vh] overflow-y-auto sm:max-w-xl">
          <DialogHeader>
            <DialogTitle>{t("workPackages.attachments.title")}</DialogTitle>
            <DialogDescription>
              {attachmentTask?.wbsCode} · {attachmentTask?.title}
            </DialogDescription>
          </DialogHeader>
          {attachmentError && (
            <p role="alert" className="break-words text-sm text-destructive">
              {attachmentError}
            </p>
          )}
          {attachmentBusy && attachments.length === 0 ? (
            <p className="flex items-center gap-2 text-sm text-muted-foreground">
              <Loader2 className="h-4 w-4 animate-spin" />
              {t("common.loading")}
            </p>
          ) : attachments.length === 0 ? (
            <p className="text-sm text-muted-foreground">{t("workPackages.attachments.empty")}</p>
          ) : (
            <ul className="divide-y rounded-md border">
              {attachments.map((attachment) => (
                <li
                  key={attachment.id}
                  className="flex flex-col gap-3 p-3 sm:flex-row sm:items-center sm:justify-between"
                >
                  <div className="min-w-0">
                    <p className="break-words text-sm font-medium">{attachment.originalFileName}</p>
                    <p className="mt-0.5 text-xs text-muted-foreground">
                      {formatFileSize(attachment.fileSize)} ·{" "}
                      {formatDate(attachment.createdAt, lang)}
                    </p>
                  </div>
                  <div className="flex flex-wrap items-center gap-2 sm:shrink-0">
                    <AdminFilePreview
                      fetchFile={() => loadAttachmentBlob(attachment)}
                      fileName={attachment.originalFileName}
                      label={t("common.previewFile")}
                      showLabel
                      testId={`work-task-attachment-preview-${attachment.id}`}
                    />
                    <Button
                      variant="outline"
                      size="sm"
                      disabled={attachmentBusy}
                      onClick={() => void downloadAttachment(attachment)}
                    >
                      <Download className="mr-1.5 h-4 w-4" />
                      {t("workPackages.attachments.download")}
                    </Button>
                    {detail &&
                      attachmentTask &&
                      has(ADMIN_PERMS.workPackagesProgress) &&
                      (detail.canAssignTasks ||
                        attachmentTask.canDeleteAttachments ||
                        (detail.status !== "Completed" &&
                          detail.status !== "Cancelled" &&
                          attachmentTask.status !== "Cancelled" &&
                          attachmentTask.status !== "Disabled" &&
                          attachmentTask.canUpdateProgress)) && (
                        <Button
                          variant="outline"
                          size="sm"
                          className="text-destructive hover:text-destructive"
                          disabled={attachmentBusy}
                          onClick={() => void deleteAttachment(attachment)}
                        >
                          <Trash2 className="mr-1.5 h-4 w-4" />
                          {t("common.delete")}
                        </Button>
                      )}
                  </div>
                </li>
              ))}
            </ul>
          )}
          {detail &&
            attachmentTask &&
            detail.status !== "Completed" &&
            detail.status !== "Cancelled" &&
            attachmentTask.status !== "Cancelled" &&
            attachmentTask.status !== "Disabled" &&
            has(ADMIN_PERMS.workPackagesProgress) &&
            (detail.canAssignTasks || attachmentTask.canUpdateProgress) && (
              <div className="space-y-2">
                <Label htmlFor="work-task-attachments">
                  {t("workPackages.attachments.addFiles")}
                </Label>
                <MultiFilePicker
                  id="work-task-attachments"
                  files={attachmentFiles}
                  onChange={(files) => selectTaskFiles(files, "attachments")}
                  accept={TASK_FILE_EXTENSIONS.join(",")}
                  maxFiles={10}
                  maxSizeMb={taskUploadLimitMb}
                  hint={t("workPackages.attachments.fileTypes")}
                  disabled={attachmentBusy}
                  testId="work-task-attachments"
                />
                <Button
                  disabled={attachmentBusy || attachmentFiles.length === 0}
                  onClick={() => void addAttachments()}
                >
                  <Upload className="mr-1.5 h-4 w-4" />
                  {t("workPackages.attachments.upload")}
                </Button>
              </div>
            )}
        </DialogContent>
      </Dialog>

      <Dialog open={progressOpen} onOpenChange={setProgressOpen}>
        <DialogContent className="sm:max-w-md">
          <DialogHeader>
            <DialogTitle>{t("workPackages.progress.title")}</DialogTitle>
            <DialogDescription>
              {progressTaskEditing?.wbsCode} · {progressTaskEditing?.title}
            </DialogDescription>
          </DialogHeader>
          <Field label={t("workPackages.progress.percent")}>
            <Input
              type="number"
              inputMode="numeric"
              min={1}
              max={99}
              value={progressPercent}
              onChange={(event) => setProgressPercent(Number(event.target.value))}
            />
            <p className="text-xs text-muted-foreground">{t("workPackages.progress.help")}</p>
          </Field>
          <DialogFooter>
            <Button variant="outline" onClick={() => setProgressOpen(false)}>
              {t("common.cancel")}
            </Button>
            <Button
              disabled={!progressTaskEditing || progressPercent < 1 || progressPercent > 99}
              onClick={() =>
                progressTaskEditing &&
                void progressTask(progressTaskEditing, false, progressPercent)
              }
            >
              {t("common.save")}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>

      <Dialog
        open={rejectTaskEditing !== null}
        onOpenChange={(open) => {
          if (!open) {
            setRejectTaskEditing(null);
            setRejectReason("");
          }
        }}
      >
        <DialogContent className="sm:max-w-md">
          <DialogHeader>
            <DialogTitle>{t("workPackages.reject.taskTitle")}</DialogTitle>
            <DialogDescription>
              {rejectTaskEditing?.wbsCode} · {rejectTaskEditing?.title}
            </DialogDescription>
          </DialogHeader>
          <Field label={t("workPackages.reject.reason")}>
            <Textarea
              maxLength={2000}
              value={rejectReason}
              onChange={(event) => setRejectReason(event.target.value)}
            />
          </Field>
          <DialogFooter>
            <Button variant="outline" onClick={() => setRejectTaskEditing(null)}>
              {t("common.cancel")}
            </Button>
            <Button
              variant="destructive"
              disabled={!rejectReason.trim()}
              onClick={() => void rejectTask()}
            >
              {t("workPackages.action.returnTask")}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>
    </AdminLayout>
  );
};

export default DepartmentWorkPackages;
