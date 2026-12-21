import {
  TaskPriorityBadge,
  TaskPriorityOptions,
  TaskPrioritySelect,
} from "@/components/admin/TaskPriority";
import { TaskPriorityHistory } from "@/components/admin/TaskPriorityHistory";
import { useTaskPriorityChange } from "@/components/admin/useTaskPriorityChange";
import { Dialog, DialogContent, DialogHeader, DialogTitle } from "@/components/ui/dialog";
import type { TaskPriority } from "@/lib/taskPriority";
import { useUiError } from "@/hooks/useUiError";
import { usePermissions } from "@/hooks/usePermissions";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { getUiError } from "@/lib/apiError";
import { FieldScope } from "@/components/ui/field-scope";
import { projectMemberOption } from "@/lib/people";
import { SearchableSelect } from "@/components/ui/searchable-select";
import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import { Link, useSearchParams } from "react-router-dom";
import {
  ArrowLeft,
  CalendarClock,
  Check,
  CheckCircle2,
  ChevronLeft,
  ChevronRight,
  Diamond,
  Filter,
  History,
  Loader2,
  Pencil,
  Play,
  Plus,
  RefreshCw,
  Send,
  X,
} from "lucide-react";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Checkbox } from "@/components/ui/checkbox";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { Progress } from "@/components/ui/progress";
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
import { PHASE_TASK_WEIGHT_TOTAL, taskWeightTotals } from "@/lib/designScheduleWeights";
import { useAppSelector } from "@/store";
import { useOnBehalfDecisions } from "@/hooks/useOnBehalfDecisions";
import { OnBehalfBadge } from "@/components/admin/DelegatedDecisions";
import { useToast } from "@/hooks/use-toast";
import { useConfirm } from "@/components/ui/confirmation";
import {
  adminApi,
  DESIGN_SCHEDULE_PHASE_CODES,
  DESIGN_SCHEDULE_STATUSES,
  type DesignProjectResponse,
  type DesignScheduleDepartmentResponse,
  type DesignSchedulePhaseResponse,
  type DesignScheduleQuery,
  type DesignScheduleResponse,
  type DesignScheduleTaskResponse,
  type MasterDataOption,
  type OperationalProjectTeamResponse,
  type ProjectScheduleItemResponse,
} from "@/services/adminApi";
import { DesignSchedulePhaseDialog } from "./DesignSchedulePhaseDialog";
import { DesignScheduleTaskDialog } from "./DesignScheduleTaskDialog";
import { DesignScheduleGantt } from "./DesignScheduleGantt";
import { formatDate as formatDateInZone, DATE_2DIGIT } from "@/lib/displaySettings";
import { InfoTip } from "@/components/ui/info-tip";
import { ScheduleFrameBadge } from "@/components/admin/schedule/ScheduleFrameBadge";
import { ScheduleOverrunHistory } from "@/components/admin/schedule/ScheduleOverrunHistory";

interface Props {
  project: DesignProjectResponse;
}

const PAGE_SIZE = 10;
const DEPENDENCY_PAGE_SIZE = 100;

const loadAllScheduleTasks = async (projectId: number, designProjectId: number) => {
  const first = await adminApi.getDesignSchedule(projectId, {
    page: 1,
    pageSize: DEPENDENCY_PAGE_SIZE,
    designProjectId,
  });
  const pageCount = Math.ceil(first.data.tasks.totalCount / DEPENDENCY_PAGE_SIZE);
  if (pageCount <= 1) return first.data.tasks.items;
  const remaining = await Promise.all(
    Array.from({ length: pageCount - 1 }, (_, index) =>
      adminApi.getDesignSchedule(projectId, {
        page: index + 2,
        pageSize: DEPENDENCY_PAGE_SIZE,
        designProjectId,
      }),
    ),
  );
  return [first.data.tasks.items, ...remaining.map((response) => response.data.tasks.items)].flat();
};

const statusClass: Record<string, string> = {
  NotStarted: "border-border bg-muted/30 text-foreground",
  InProgress: "border-info/30 bg-info-soft text-info-strong",
  Completed: "border-success/30 bg-success-soft text-success-strong",
  OnHold: "border-warning/40 bg-warning-soft text-warning-strong",
  WaitingForDepartment: "border-warning/40 bg-warning-soft text-warning-strong",
};

const isValidProgress = (value: string) =>
  /^\d{1,2}$/.test(value.trim()) && Number(value) >= 0 && Number(value) <= 99;

export const DesignScheduleTab = ({ project }: Props) => {
  const uiError = useUiError();
  const { t, lang } = useI18n();
  const { has } = usePermissions();
  const canViewDisciplines = has(ADMIN_PERMS.masterData);
  const { toast } = useToast();
  const confirm = useConfirm();
  const currentUserId = useAppSelector((state) => state.auth.user?.userId ?? null);
  const onBehalfOf = useOnBehalfDecisions();
  const operationalProjectId = project.operationalProjectId;
  const [searchParams, setSearchParams] = useSearchParams();
  const taskIdParam = Number(searchParams.get("taskId"));
  const taskId = Number.isSafeInteger(taskIdParam) && taskIdParam > 0 ? taskIdParam : undefined;
  const taskSection = useRef<HTMLElement>(null);
  const [schedule, setSchedule] = useState<DesignScheduleResponse | null>(null);
  const [dependencyTasks, setDependencyTasks] = useState<DesignScheduleTaskResponse[]>([]);
  const [team, setTeam] = useState<OperationalProjectTeamResponse | null>(null);
  const [departments, setDepartments] = useState<DesignScheduleDepartmentResponse[]>([]);
  const [disciplines, setDisciplines] = useState<MasterDataOption[]>([]);
  const [masterScheduleItems, setMasterScheduleItems] = useState<ProjectScheduleItemResponse[]>([]);
  const [query, setQuery] = useState<DesignScheduleQuery>({ page: 1, pageSize: PAGE_SIZE });
  const [loading, setLoading] = useState(Boolean(operationalProjectId));
  const [error, setError] = useState<string | null>(null);
  const [initializing, setInitializing] = useState(false);
  const [editingPhase, setEditingPhase] = useState<DesignSchedulePhaseResponse | null>(null);
  const [editingTask, setEditingTask] = useState<DesignScheduleTaskResponse | null>(null);
  const [taskDialogOpen, setTaskDialogOpen] = useState(false);
  const [initialPhaseId, setInitialPhaseId] = useState<number | undefined>();
  const [initialNodeId, setInitialNodeId] = useState<string | undefined>();
  const [busyTaskId, setBusyTaskId] = useState<number | null>(null);
  // The assignee has no Edit dialog, so the card opens the priority history on its own.
  const [historyTask, setHistoryTask] = useState<DesignScheduleTaskResponse | null>(null);
  const [reviewReasons, setReviewReasons] = useState<Record<number, string>>({});
  const [progressDrafts, setProgressDrafts] = useState<Record<number, string>>({});
  const initializeKey = useRef(newIdempotencyKey());

  const load = useCallback(async () => {
    if (!operationalProjectId) {
      setLoading(false);
      return;
    }
    setLoading(true);
    setError(null);
    setMasterScheduleItems([]);
    try {
      const [scheduleResponse, allTasks, teamResponse, disciplineResponse] = await Promise.all([
        adminApi.getDesignSchedule(operationalProjectId, {
          ...(taskId ? { taskId } : query),
          designProjectId: project.id,
        }),
        loadAllScheduleTasks(operationalProjectId, project.id),
        adminApi.getOperationalProjectTeam(operationalProjectId, project.id),
        canViewDisciplines ? adminApi.getMasterDataOptions("design_discipline", lang) : null,
      ]);
      setSchedule(scheduleResponse.data);
      setDependencyTasks(allTasks);
      setTeam(teamResponse.data);
      setDepartments(scheduleResponse.data.departments ?? []);
      setDisciplines(disciplineResponse?.data ?? []);
      // The master schedule only powers the optional WBS link picker; a
      // failure or missing schedule must not blank the design schedule.
      try {
        const masterScheduleResponse = await adminApi.getProjectSchedule(operationalProjectId);
        const published = masterScheduleResponse.data.revisions.find(
          (item) => item.id === masterScheduleResponse.data.publishedRevisionId,
        );
        setMasterScheduleItems(published?.items ?? []);
      } catch {
        setMasterScheduleItems([]);
      }
    } catch (loadError) {
      setError(uiError(loadError));
    } finally {
      setLoading(false);
    }
  }, [operationalProjectId, query, project.id, lang, uiError, taskId, canViewDisciplines]);

  useEffect(() => {
    void load();
  }, [load]);

  useEffect(() => {
    if (!taskId || loading || !schedule) return;
    taskSection.current?.focus({ preventScroll: true });
    taskSection.current?.scrollIntoView({ block: "start" });
  }, [taskId, loading, schedule]);

  const formatDate = (value?: string | null) => {
    if (!value) return t("designProjects.schedule.value.none");
    return formatDateInZone(value, lang, { ...DATE_2DIGIT, timeZone: "UTC" });
  };
  const departmentLabel = (code: string) => {
    const option = departments.find((item) => item.code.toLowerCase() === code.toLowerCase());
    return option?.labelKey ? t(option.labelKey) : code;
  };
  const disciplineLabel = (code?: string | null) => {
    if (!code) return t("designProjects.schedule.value.none");
    const option = disciplines.find((item) => item.code === code);
    return option?.labelKey ? t(option.labelKey) : (option?.name ?? code);
  };
  const memberLabel = (id: number) =>
    team?.members.find((member) => member.id === id)?.userName ??
    t("designProjects.schedule.value.unknown");
  const memberUserId = (id: number) => team?.members.find((member) => member.id === id)?.userId;
  const totalPages = Math.max(1, Math.ceil((schedule?.tasks.totalCount ?? 0) / PAGE_SIZE));
  const hasFilters = Boolean(
    query.phase ||
    query.assigneeMemberId ||
    query.departmentCode ||
    query.disciplineCode ||
    query.status ||
    query.priority ||
    query.plannedFrom ||
    query.plannedTo ||
    query.overdueOnly,
  );
  const activeMembers = useMemo(
    () => team?.members.filter((member) => member.isActive) ?? [],
    [team],
  );
  // Task weights per phase across the whole schedule, not just the current page.
  const weightTotals = useMemo(
    () => taskWeightTotals(schedule?.rollupSources ?? []),
    [schedule?.rollupSources],
  );

  const initialize = async () => {
    if (!operationalProjectId) return;
    setInitializing(true);
    setError(null);
    try {
      await adminApi.initializeDesignSchedule(
        operationalProjectId,
        {
          designProjectId: project.id,
          phases: [
            { code: "Concept", weight: 34 },
            { code: "BasicDesign", weight: 33 },
            { code: "ShopDrawing", weight: 33 },
          ],
        },
        initializeKey.current,
      );
      initializeKey.current = newIdempotencyKey();
      await load();
    } catch (initializeError) {
      setError(uiError(initializeError));
    } finally {
      setInitializing(false);
    }
  };

  const updateQuery = (patch: Partial<DesignScheduleQuery>) =>
    setQuery((current) => ({ ...current, ...patch, page: patch.page ?? 1, pageSize: PAGE_SIZE }));
  const clearFilters = () => setQuery({ page: 1, pageSize: PAGE_SIZE });
  const openCreateTask = (phaseId?: number, itemNodeId?: string) => {
    setEditingTask(null);
    setInitialPhaseId(phaseId);
    setInitialNodeId(itemNodeId);
    setTaskDialogOpen(true);
  };
  const openEditTask = (task: DesignScheduleTaskResponse) => {
    setEditingTask(task);
    setInitialNodeId(undefined);
    setInitialPhaseId(task.phaseId);
    setTaskDialogOpen(true);
  };
  /** A bar opens the edit dialog, or the single-task view when the task cannot be edited. */
  const openGanttTask = (task: DesignScheduleTaskResponse) => {
    if (schedule?.canManage && !["Pending", "Approved"].includes(task.approvalStatus))
      return openEditTask(task);
    const next = new URLSearchParams(searchParams);
    next.set("taskId", String(task.id));
    setSearchParams(next);
  };
  const reloadPhaseVersion = async () => {
    if (!editingPhase) return undefined;
    const response = await adminApi.getDesignSchedule(operationalProjectId, {
      designProjectId: project.id,
      page: 1,
      pageSize: 1,
    });
    return response.data.phases.find((phase) => phase.id === editingPhase.id);
  };
  const reloadTaskVersion = async () => {
    if (!editingTask) return undefined;
    const tasks = await loadAllScheduleTasks(operationalProjectId, project.id);
    setDependencyTasks(tasks);
    return tasks.find((task) => task.id === editingTask.id);
  };
  const mutateTask = async (
    task: DesignScheduleTaskResponse,
    action: "complete" | "approve" | "reject",
  ) => {
    // Submitting and approving lock the task, so ask first; returning it is reversible.
    if (
      action !== "reject" &&
      !(await confirm(t(`designProjects.schedule.confirm.${action}`, { name: task.name }), {
        destructive: false,
        confirmLabel: t(`designProjects.schedule.action.${action}`),
      }))
    )
      return;
    setBusyTaskId(task.id);
    setError(null);
    try {
      const key = newIdempotencyKey();
      if (action === "complete")
        await adminApi.completeDesignScheduleTask(
          operationalProjectId,
          task.id,
          task.rowVersion,
          key,
        );
      else
        await adminApi.reviewDesignScheduleTask(
          operationalProjectId,
          task.id,
          action === "approve",
          action === "reject" ? reviewReasons[task.id]?.trim() || null : null,
          task.rowVersion,
          key,
        );
      toast({ title: t(`designProjects.schedule.done.${action}`, { name: task.name }) });
      await load();
    } catch (reason) {
      setError(uiError(reason));
    } finally {
      setBusyTaskId(null);
    }
  };

  const reportProgress = async (task: DesignScheduleTaskResponse, progressPercent: number) => {
    setBusyTaskId(task.id);
    setError(null);
    try {
      await adminApi.updateDesignScheduleTaskProgress(
        operationalProjectId,
        task.id,
        progressPercent,
        task.rowVersion,
        newIdempotencyKey(),
      );
      setProgressDrafts((current) => {
        const next = { ...current };
        delete next[task.id];
        return next;
      });
      toast({
        title:
          task.status === "NotStarted"
            ? t("designProjects.schedule.progress.started")
            : t("designProjects.schedule.progress.saved", {
                percent: String(progressPercent),
              }),
      });
      await load();
    } catch (reason) {
      setError(uiError(reason));
    } finally {
      setBusyTaskId(null);
    }
  };

  const changePriority = async (
    task: DesignScheduleTaskResponse,
    priority: TaskPriority,
    reason: string,
  ) => {
    setBusyTaskId(task.id);
    setError(null);
    try {
      await adminApi.setDesignScheduleTaskPriority(
        operationalProjectId,
        task.id,
        priority,
        reason,
        task.rowVersion,
        newIdempotencyKey(),
      );
      toast({ title: t("taskPriority.saved") });
      await load();
    } catch (reason) {
      setError(uiError(reason));
    } finally {
      setBusyTaskId(null);
    }
  };

  const priorityChange = useTaskPriorityChange<DesignScheduleTaskResponse>(changePriority);

  if (!operationalProjectId)
    return (
      <section className="rounded-lg border border-dashed border-input bg-card p-8 text-center">
        <CalendarClock className="mx-auto h-9 w-9 text-muted-foreground" />
        <h2 className="mt-3 font-semibold text-foreground">
          {t("designProjects.schedule.unlinkedTitle")}
        </h2>
        <p className="mx-auto mt-1 max-w-xl text-sm text-muted-foreground">
          {t("designProjects.schedule.unlinkedDescription")}
        </p>
      </section>
    );
  if (loading && !schedule)
    return (
      <div className="flex flex-col items-center justify-center gap-3 rounded-lg border bg-card py-16 text-sm text-muted-foreground">
        <Loader2 className="h-7 w-7 animate-spin" />
        <span>{t("designProjects.schedule.loading")}</span>
      </div>
    );
  if (error && !schedule)
    return (
      <div className="rounded-lg border border-destructive/20 bg-destructive/10 p-5 text-sm text-destructive">
        <p>{error}</p>
        <Button variant="outline" className="mt-3 min-h-11" onClick={() => void load()}>
          <RefreshCw className="mr-1.5 h-4 w-4" />
          {t("common.retry")}
        </Button>
      </div>
    );
  if (!schedule) return null;

  if (!schedule.phases.length && !taskId)
    return (
      <section className="rounded-lg border border-dashed border-input bg-card p-8 text-center">
        <CalendarClock className="mx-auto h-9 w-9 text-muted-foreground" />
        <h2 className="mt-3 font-semibold text-foreground">
          {t("designProjects.schedule.emptyTitle")}
        </h2>
        <p className="mx-auto mt-1 max-w-xl text-sm text-muted-foreground">
          {t("designProjects.schedule.emptyDescription")}
        </p>
        {schedule.canManage ? (
          <Button
            className="mt-5 min-h-11"
            disabled={initializing}
            onClick={() => void initialize()}
          >
            {initializing ? (
              <Loader2 className="mr-1.5 h-4 w-4 animate-spin" />
            ) : (
              <Plus className="mr-1.5 h-4 w-4" />
            )}
            {t("designProjects.schedule.action.initializePhases")}
          </Button>
        ) : (
          <p className="mt-4 text-sm font-medium text-muted-foreground">
            {t("designProjects.schedule.readOnly")}
          </p>
        )}
        {error ? (
          <p className="mt-3 text-sm text-destructive" role="alert">
            {error}
          </p>
        ) : null}
      </section>
    );

  const taskRows = taskId
    ? schedule.tasks.items.filter((task) => task.id === taskId && !loading && !error)
    : schedule.tasks.items;

  return (
    <div className="space-y-4" data-testid="design-schedule-tab">
      <section hidden={Boolean(taskId)} className="rounded-lg border border-border bg-card p-4">
        <div className="flex flex-wrap items-start justify-between gap-3">
          <div>
            <h2 className="flex items-center gap-2 text-base font-semibold text-foreground">
              <CalendarClock className="h-5 w-5 text-muted-foreground" />
              {t("designProjects.schedule.title")}
              <InfoTip>{t("designProjects.schedule.description")}</InfoTip>
            </h2>
          </div>
          {schedule.canManage ? (
            <Button className="min-h-11" onClick={() => openCreateTask()}>
              <Plus className="mr-1.5 h-4 w-4" />
              {t("designProjects.schedule.action.createTask")}
            </Button>
          ) : (
            <Badge variant="outline">{t("designProjects.schedule.readOnly")}</Badge>
          )}
        </div>
        <div className="mt-4 grid gap-3 sm:grid-cols-2">
          <div className="rounded-lg bg-muted/30 p-4">
            <p className="text-xs text-muted-foreground">
              {t("designProjects.schedule.rollup.project")}
            </p>
            <div className="mt-2 flex items-end justify-between gap-3">
              <strong className="text-2xl text-foreground">
                {schedule.progressPercent == null ? "—" : `${schedule.progressPercent}%`}
              </strong>
              <Badge
                variant="outline"
                className={
                  schedule.baselineReady
                    ? "border-success/30 bg-success-soft text-success-strong"
                    : "border-warning/40 bg-warning-soft text-warning-strong"
                }
              >
                {t(
                  schedule.baselineReady
                    ? "designProjects.schedule.baseline.ready"
                    : "designProjects.schedule.baseline.incomplete",
                )}
              </Badge>
            </div>
            <Progress className="mt-3 h-2" value={schedule.progressPercent ?? 0} />
          </div>
          <div className="rounded-lg bg-muted/30 p-4">
            <p className="text-xs text-muted-foreground">
              {t("designProjects.schedule.rollup.policy")}
            </p>
            <p className="mt-2 text-sm text-foreground">
              {t("designProjects.schedule.rollup.explanation")}
            </p>
            {!schedule.baselineReady && (
              <p className="mt-2 text-xs text-muted-foreground">
                {t("designProjects.schedule.baseline.projectNotExact")}
              </p>
            )}
          </div>
        </div>
      </section>

      <section hidden={Boolean(taskId)} className="gap-3 lg:grid-cols-3 [&:not([hidden])]:grid">
        {schedule.phases.map((phase) => (
          <article key={phase.id} className="rounded-lg border border-border bg-card p-4">
            <div className="flex items-start justify-between gap-2">
              <div>
                <h3 className="font-semibold text-foreground">
                  {t(`designProjects.stage.${phase.code}`)}
                </h3>
                <Badge variant="outline" className={`mt-2 ${statusClass[phase.status]}`}>
                  {t(`designProjects.schedule.status.${phase.status}`)}
                </Badge>
                {phase.overdue ? (
                  <Badge
                    variant="outline"
                    className="ml-1 border-danger/30 bg-danger-soft text-danger-strong"
                  >
                    {t("designProjects.schedule.overdue")}
                  </Badge>
                ) : null}
              </div>
              {schedule.canManage ? (
                <Button
                  variant="ghost"
                  size="icon"
                  className="min-h-11 min-w-11"
                  aria-label={t("designProjects.schedule.action.editPhase")}
                  onClick={() => setEditingPhase(phase)}
                >
                  <Pencil className="h-4 w-4" />
                </Button>
              ) : null}
            </div>
            <dl className="mt-4 grid grid-cols-2 gap-3 text-sm">
              <div>
                <dt className="text-xs text-muted-foreground">
                  {t("designProjects.schedule.field.plannedDates")}
                </dt>
                <dd>
                  {formatDate(phase.plannedStart)} – {formatDate(phase.plannedEnd)}
                </dd>
              </div>
              <div>
                <dt className="text-xs text-muted-foreground">
                  {t("designProjects.schedule.field.actualDates")}
                </dt>
                <dd>
                  {formatDate(phase.actualStart)} – {formatDate(phase.actualEnd)}
                </dd>
              </div>
              <div>
                <dt className="text-xs text-muted-foreground">
                  {t("designProjects.schedule.field.weight")}
                </dt>
                <dd>{phase.weight}%</dd>
              </div>
              <div>
                <dt className="text-xs text-muted-foreground">
                  {t("designProjects.schedule.rollup.phase")}
                </dt>
                <dd>
                  {phase.rolledUpProgressPercent == null
                    ? "—"
                    : `${phase.rolledUpProgressPercent}%`}
                </dd>
              </div>
            </dl>
            <Progress className="mt-3 h-2" value={phase.rolledUpProgressPercent ?? 0} />
            <div className="mt-3 flex items-center justify-between">
              <span className="text-xs text-muted-foreground">
                {phase.baselineReady
                  ? t("designProjects.schedule.baseline.ready")
                  : t("designProjects.schedule.baseline.taskWeightSum", {
                      used: weightTotals.get(phase.id) ?? 0,
                      total: PHASE_TASK_WEIGHT_TOTAL,
                    })}
              </span>
              {schedule.canManage ? (
                <Button
                  size="sm"
                  variant="outline"
                  className="min-h-10"
                  onClick={() => openCreateTask(phase.id)}
                >
                  <Plus className="mr-1 h-4 w-4" />
                  {t("designProjects.schedule.action.add")}
                </Button>
              ) : null}
            </div>
          </article>
        ))}
      </section>

      {!taskId && (
        <DesignScheduleGantt
          operationalProjectId={operationalProjectId}
          phases={schedule.phases}
          tasks={dependencyTasks}
          members={team?.members ?? []}
          items={masterScheduleItems}
          canEdit={schedule.canManage}
          onOpenTask={openGanttTask}
          onAddTask={schedule.canManage ? openCreateTask : undefined}
          onSaved={load}
        />
      )}

      <section hidden={Boolean(taskId)} className="rounded-lg border border-border bg-card p-4">
        <div className="flex flex-wrap items-center justify-between gap-2">
          <h3 className="flex items-center gap-2 font-semibold text-foreground">
            <Filter className="h-4 w-4 text-muted-foreground" />
            {t("designProjects.schedule.filters.title")}
          </h3>
          {hasFilters ? (
            <Button variant="ghost" size="sm" className="min-h-10" onClick={clearFilters}>
              {t("designProjects.schedule.action.clearFilters")}
            </Button>
          ) : null}
        </div>
        <div className="mt-3 grid gap-3 sm:grid-cols-2 lg:grid-cols-4">
          <FieldScope>
            <Label>{t("designProjects.schedule.field.phase")}</Label>
            <Select
              value={query.phase ?? "all"}
              onValueChange={(value) =>
                updateQuery({
                  phase: value === "all" ? undefined : (value as DesignScheduleQuery["phase"]),
                })
              }
            >
              <SelectTrigger className="mt-1 min-h-11">
                <SelectValue />
              </SelectTrigger>
              <SelectContent>
                <SelectItem value="all">{t("designProjects.schedule.filter.allPhases")}</SelectItem>
                {DESIGN_SCHEDULE_PHASE_CODES.map((phase) => (
                  <SelectItem key={phase} value={phase}>
                    {t(`designProjects.stage.${phase}`)}
                  </SelectItem>
                ))}
              </SelectContent>
            </Select>
          </FieldScope>
          <FieldScope>
            <Label>{t("designProjects.schedule.field.assignee")}</Label>
            <SearchableSelect
              value={query.assigneeMemberId ? String(query.assigneeMemberId) : "all"}
              onChange={(value) =>
                updateQuery({ assigneeMemberId: value === "all" ? undefined : Number(value) })
              }
              ariaLabel={t("designProjects.schedule.field.assignee")}
              placeholder={t("designProjects.schedule.field.assignee")}
              options={[
                { value: "all", label: t("designProjects.schedule.filter.allAssignees") },
                ...activeMembers.map((member) => projectMemberOption(member, t)),
              ]}
            />
          </FieldScope>
          <FieldScope>
            <Label>{t("designProjects.schedule.field.department")}</Label>
            <Select
              value={query.departmentCode ?? "all"}
              onValueChange={(value) =>
                updateQuery({ departmentCode: value === "all" ? undefined : value })
              }
            >
              <SelectTrigger className="mt-1 min-h-11">
                <SelectValue />
              </SelectTrigger>
              <SelectContent>
                <SelectItem value="all">
                  {t("designProjects.schedule.filter.allDepartments")}
                </SelectItem>
                {departments.map((item) => (
                  <SelectItem key={item.code} value={item.code}>
                    {t(item.labelKey)}
                  </SelectItem>
                ))}
              </SelectContent>
            </Select>
          </FieldScope>
          <FieldScope>
            <Label>{t("designProjects.schedule.field.discipline")}</Label>
            <Select
              value={query.disciplineCode ?? "all"}
              onValueChange={(value) =>
                updateQuery({ disciplineCode: value === "all" ? undefined : value })
              }
            >
              <SelectTrigger className="mt-1 min-h-11">
                <SelectValue />
              </SelectTrigger>
              <SelectContent>
                <SelectItem value="all">
                  {t("designProjects.schedule.filter.allDisciplines")}
                </SelectItem>
                {disciplines
                  .filter((item) => item.isActive)
                  .map((item) => (
                    <SelectItem key={item.id} value={item.code}>
                      {item.labelKey ? t(item.labelKey) : item.name}
                    </SelectItem>
                  ))}
              </SelectContent>
            </Select>
          </FieldScope>
          <FieldScope>
            <Label>{t("taskPriority.label")}</Label>
            <Select
              value={query.priority ?? "all"}
              onValueChange={(value) =>
                updateQuery({ priority: value === "all" ? undefined : (value as TaskPriority) })
              }
            >
              <SelectTrigger className="mt-1 min-h-11">
                <SelectValue />
              </SelectTrigger>
              <SelectContent>
                <SelectItem value="all">{t("taskPriority.all")}</SelectItem>
                <TaskPriorityOptions />
              </SelectContent>
            </Select>
          </FieldScope>
          <FieldScope>
            <Label>{t("designProjects.schedule.field.status")}</Label>
            <Select
              value={query.status ?? "all"}
              onValueChange={(value) =>
                updateQuery({
                  status: value === "all" ? undefined : (value as DesignScheduleQuery["status"]),
                })
              }
            >
              <SelectTrigger className="mt-1 min-h-11">
                <SelectValue />
              </SelectTrigger>
              <SelectContent>
                <SelectItem value="all">
                  {t("designProjects.schedule.filter.allStatuses")}
                </SelectItem>
                {DESIGN_SCHEDULE_STATUSES.map((status) => (
                  <SelectItem key={status} value={status}>
                    {t(`designProjects.schedule.status.${status}`)}
                  </SelectItem>
                ))}
              </SelectContent>
            </Select>
          </FieldScope>
          <div>
            <Label htmlFor="schedule-planned-from">
              {t("designProjects.schedule.filter.plannedFrom")}
            </Label>
            <Input
              id="schedule-planned-from"
              className="mt-1 min-h-11"
              type="date"
              value={query.plannedFrom ?? ""}
              onChange={(event) => updateQuery({ plannedFrom: event.target.value || undefined })}
            />
          </div>
          <div>
            <Label htmlFor="schedule-planned-to">
              {t("designProjects.schedule.filter.plannedTo")}
            </Label>
            <Input
              id="schedule-planned-to"
              className="mt-1 min-h-11"
              type="date"
              min={query.plannedFrom}
              value={query.plannedTo ?? ""}
              onChange={(event) => updateQuery({ plannedTo: event.target.value || undefined })}
            />
          </div>
          <label className="flex min-h-11 items-center gap-3 self-end rounded-md border px-3 text-sm">
            <Checkbox
              checked={query.overdueOnly ?? false}
              onCheckedChange={(checked) =>
                updateQuery({ overdueOnly: checked === true || undefined })
              }
            />
            {t("designProjects.schedule.filter.overdueOnly")}
          </label>
        </div>
      </section>

      <section
        ref={taskSection}
        tabIndex={taskId ? -1 : undefined}
        aria-labelledby="design-schedule-task-heading"
        className="scroll-mt-20 rounded-lg border border-border bg-card"
      >
        <div className="flex flex-wrap items-center justify-between gap-x-4 gap-y-3 border-b p-4">
          <div className="min-w-0">
            <h3 id="design-schedule-task-heading" className="font-semibold text-foreground">
              {t(
                taskId
                  ? "projectScheduleProgress.work.designDetail"
                  : "designProjects.schedule.tasks.title",
              )}
            </h3>
            {!taskId && (
              <>
                <p className="text-sm text-muted-foreground">
                  {t("designProjects.schedule.tasks.total", { count: schedule.tasks.totalCount })}
                </p>
                <p className="mt-1 max-w-3xl text-sm text-muted-foreground">
                  {t("designProjects.schedule.tasks.approvalGuide")}
                </p>
              </>
            )}
          </div>
          {taskId && (
            <div className="flex flex-wrap gap-2">
              {has(ADMIN_PERMS.operationalProjects) && (
                <Button
                  asChild
                  variant="ghost"
                  size="sm"
                  className="whitespace-normal max-sm:min-h-11"
                >
                  <Link
                    to={`/admin/operational-projects/${operationalProjectId}?tab=schedule&view=progress`}
                  >
                    <ArrowLeft aria-hidden />
                    {t("projectScheduleProgress.work.backToMaster")}
                  </Link>
                </Button>
              )}
              <Button
                asChild
                variant="outline"
                size="sm"
                className="whitespace-normal max-sm:min-h-11"
              >
                <Link to="?tab=schedule">{t("projectScheduleProgress.work.allDesignTasks")}</Link>
              </Button>
            </div>
          )}
          {loading ? <Loader2 className="h-5 w-5 animate-spin text-muted-foreground" /> : null}
        </div>
        {error ? (
          <div
            className="m-4 rounded-md border border-destructive/20 bg-destructive/10 p-3 text-sm text-destructive"
            role="alert"
          >
            <p>{error}</p>
            <Button
              size="sm"
              variant="outline"
              className="mt-2 min-h-10"
              onClick={() => void load()}
            >
              <RefreshCw className="mr-1 h-4 w-4" />
              {t("common.retry")}
            </Button>
          </div>
        ) : null}
        {!taskRows.length && !loading && !error ? (
          <div className="p-10 text-center text-sm text-muted-foreground">
            {t(
              taskId
                ? "common.err.notFoundOrNoAccess"
                : hasFilters
                  ? "designProjects.schedule.tasks.emptyFiltered"
                  : "designProjects.schedule.tasks.empty",
            )}
          </div>
        ) : (
          <div className="divide-y">
            {taskRows.map((task) => {
              const isAssignee = memberUserId(task.assigneeMemberId) === currentUserId;
              const decideOnBehalfOf = onBehalfOf("DesignTask", task.id);
              const isApprover =
                memberUserId(task.approverMemberId) === currentUserId || decideOnBehalfOf !== null;
              return (
                <article key={task.id} className="overflow-hidden p-4">
                  <div className="flex flex-wrap items-start justify-between gap-3">
                    <div className="min-w-0">
                      <div className="flex flex-wrap items-center gap-2">
                        {task.isMilestone ? (
                          <Diamond className="h-4 w-4 fill-warning text-warning-strong" />
                        ) : null}
                        <strong className="break-words text-foreground">{task.name}</strong>
                        <Badge variant="outline" className={statusClass[task.status]}>
                          {t(`designProjects.schedule.status.${task.status}`)}
                        </Badge>
                        <Badge variant="outline">
                          {t(`designProjects.schedule.approval.${task.approvalStatus}`)}
                        </Badge>
                        {task.isCritical ? (
                          <Badge variant="destructive">
                            {t("designProjects.schedule.field.critical")}
                          </Badge>
                        ) : null}
                        {task.status !== "Completed" && (schedule.canManage || isAssignee) ? (
                          <TaskPrioritySelect
                            id={`design-task-priority-${task.id}`}
                            value={task.priority}
                            disabled={busyTaskId === task.id}
                            onChange={(priority) => priorityChange.request(task, priority)}
                            className="h-11 w-40 sm:h-9"
                          />
                        ) : (
                          <TaskPriorityBadge priority={task.priority} />
                        )}
                        <ScheduleFrameBadge frame={task.scheduleFrame} />
                        <Button
                          type="button"
                          variant="ghost"
                          size="icon"
                          className="h-11 w-11 sm:h-9 sm:w-9"
                          aria-label={t("taskPriority.history.open")}
                          title={t("taskPriority.history.open")}
                          onClick={() => setHistoryTask(task)}
                        >
                          <History className="h-4 w-4" aria-hidden />
                        </Button>
                      </div>
                      <p className="mt-1 break-all font-mono text-xs text-muted-foreground">
                        {task.code} / {t(`designProjects.stage.${task.phaseCode}`)}
                      </p>
                    </div>
                    {schedule.canManage &&
                    task.approvalStatus !== "Pending" &&
                    task.approvalStatus !== "Approved" ? (
                      <Button
                        variant="ghost"
                        size="icon"
                        className="min-h-11 min-w-11"
                        aria-label={t("designProjects.schedule.action.editTask")}
                        onClick={() => openEditTask(task)}
                      >
                        <Pencil className="h-4 w-4" />
                      </Button>
                    ) : null}
                  </div>
                  {task.description ? (
                    <p className="mt-2 break-words text-sm text-muted-foreground">
                      {task.description}
                    </p>
                  ) : null}
                  <dl className="mt-3 grid gap-2 text-sm sm:grid-cols-2 lg:grid-cols-3 xl:grid-cols-6">
                    <div>
                      <dt className="text-xs text-muted-foreground">
                        {t("designProjects.schedule.field.assignee")}
                      </dt>
                      <dd>{memberLabel(task.assigneeMemberId)}</dd>
                    </div>
                    <div>
                      <dt className="text-xs text-muted-foreground">
                        {t("designProjects.schedule.field.approver")}
                      </dt>
                      <dd>{memberLabel(task.approverMemberId)}</dd>
                    </div>
                    <div>
                      <dt className="text-xs text-muted-foreground">
                        {t("designProjects.schedule.field.department")}
                      </dt>
                      <dd>{departmentLabel(task.departmentCode)}</dd>
                    </div>
                    <div>
                      <dt className="text-xs text-muted-foreground">
                        {t("designProjects.schedule.field.discipline")}
                      </dt>
                      <dd>{disciplineLabel(task.disciplineCode)}</dd>
                    </div>
                    <div>
                      <dt className="text-xs text-muted-foreground">
                        {t("designProjects.schedule.field.plannedDates")}
                      </dt>
                      <dd>
                        {formatDate(task.plannedStart)} – {formatDate(task.plannedEnd)}
                      </dd>
                    </div>
                    <div>
                      <dt className="text-xs text-muted-foreground">
                        {t("designProjects.schedule.field.actualDates")}
                      </dt>
                      <dd>
                        {formatDate(task.actualStart)} – {formatDate(task.actualEnd)}
                      </dd>
                    </div>
                    <div>
                      <dt className="text-xs text-muted-foreground">
                        {t("designProjects.schedule.field.progressWeight")}
                      </dt>
                      <dd>
                        {task.progressPercent}% / {task.weight}%
                      </dd>
                    </div>
                  </dl>
                  {task.resourceSummary ? (
                    <p className="mt-2 break-words text-xs text-muted-foreground">
                      {t("designProjects.schedule.field.resources")}: {task.resourceSummary}
                    </p>
                  ) : null}
                  {task.predecessorTaskIds.length ? (
                    <p className="mt-2 break-words text-xs text-muted-foreground">
                      {t("designProjects.schedule.field.predecessors")}:{" "}
                      {task.predecessorTaskIds
                        .map(
                          (id) => dependencyTasks.find((item) => item.id === id)?.code ?? `#${id}`,
                        )
                        .join(", ")}
                    </p>
                  ) : null}
                  {task.successorTaskIds.length ? (
                    <p className="mt-1 break-words text-xs text-muted-foreground">
                      {t("designProjects.schedule.field.successors")}:{" "}
                      {task.successorTaskIds
                        .map(
                          (id) => dependencyTasks.find((item) => item.id === id)?.code ?? `#${id}`,
                        )
                        .join(", ")}
                    </p>
                  ) : null}
                  {taskId ? (
                    <div className="mt-3">
                      <ScheduleOverrunHistory
                        frame={task.scheduleFrame}
                        source="designTask"
                        load={() =>
                          adminApi.getDesignScheduleTaskOverruns(operationalProjectId, task.id)
                        }
                        version={task.rowVersion}
                      />
                    </div>
                  ) : null}
                  <Progress className="mt-3 h-1.5" value={task.progressPercent} />
                  {isAssignee &&
                  task.status === "NotStarted" &&
                  task.approvalStatus !== "Pending" &&
                  task.approvalStatus !== "Approved" ? (
                    <div className="mt-3 space-y-1">
                      <Button
                        className="min-h-11"
                        disabled={busyTaskId === task.id}
                        onClick={() => void reportProgress(task, 0)}
                      >
                        <Play className="mr-1.5 h-4 w-4" />
                        {t("designProjects.schedule.action.start")}
                      </Button>
                      <p className="text-xs text-muted-foreground">
                        {t("designProjects.schedule.progress.startHelp")}
                      </p>
                    </div>
                  ) : null}
                  {isAssignee &&
                  task.status === "InProgress" &&
                  task.approvalStatus !== "Pending" ? (
                    <div className="mt-3 flex flex-wrap items-end gap-2">
                      <div className="space-y-1">
                        <Label htmlFor={`task-${task.id}-progress`}>
                          {t("designProjects.schedule.progress.label")}
                        </Label>
                        <Input
                          id={`task-${task.id}-progress`}
                          type="number"
                          inputMode="numeric"
                          min={0}
                          max={99}
                          className="h-11 w-28"
                          value={progressDrafts[task.id] ?? String(task.progressPercent)}
                          onChange={(event) =>
                            setProgressDrafts((current) => ({
                              ...current,
                              [task.id]: event.target.value,
                            }))
                          }
                        />
                      </div>
                      <Button
                        variant="outline"
                        className="min-h-11"
                        disabled={
                          busyTaskId === task.id ||
                          !isValidProgress(progressDrafts[task.id] ?? String(task.progressPercent))
                        }
                        onClick={() =>
                          void reportProgress(
                            task,
                            Number(progressDrafts[task.id] ?? task.progressPercent),
                          )
                        }
                      >
                        {t("designProjects.schedule.action.saveProgress")}
                      </Button>
                      <Button
                        className="min-h-11"
                        disabled={busyTaskId === task.id}
                        onClick={() => void mutateTask(task, "complete")}
                      >
                        <Send className="mr-1.5 h-4 w-4" />
                        {t("designProjects.schedule.action.complete")}
                      </Button>
                      {!isValidProgress(progressDrafts[task.id] ?? String(task.progressPercent)) ? (
                        <p className="w-full text-xs text-destructive">
                          {t("designProjects.schedule.progress.invalid")}
                        </p>
                      ) : null}
                    </div>
                  ) : null}
                  {isApprover && task.approvalStatus === "Pending" ? (
                    <div className="mt-3 space-y-2 rounded-md border bg-muted/30 p-3">
                      <p className="font-medium text-foreground">
                        {t("designProjects.schedule.review.title")}
                      </p>
                      <OnBehalfBadge name={decideOnBehalfOf} />
                      <p className="text-sm text-muted-foreground">
                        {t("designProjects.schedule.review.help")}
                      </p>
                      <Label htmlFor={`task-${task.id}-review-reason`}>
                        {t("designProjects.schedule.review.comment")}
                      </Label>
                      <Input
                        id={`task-${task.id}-review-reason`}
                        value={reviewReasons[task.id] ?? ""}
                        maxLength={2000}
                        placeholder={t("designProjects.schedule.placeholder.reviewReason")}
                        onChange={(event) =>
                          setReviewReasons((current) => ({
                            ...current,
                            [task.id]: event.target.value,
                          }))
                        }
                      />
                      <div className="flex flex-wrap gap-2">
                        <Button
                          className="min-h-11"
                          disabled={busyTaskId === task.id}
                          onClick={() => void mutateTask(task, "approve")}
                        >
                          <Check className="mr-1 h-4 w-4" />
                          {t("designProjects.schedule.action.approve")}
                        </Button>
                        <Button
                          variant="destructiveOutline"
                          className="min-h-11"
                          disabled={busyTaskId === task.id || !reviewReasons[task.id]?.trim()}
                          onClick={() => void mutateTask(task, "reject")}
                        >
                          <X className="mr-1 h-4 w-4" />
                          {t("designProjects.schedule.action.reject")}
                        </Button>
                      </div>
                    </div>
                  ) : null}
                  {task.reviewComment ? (
                    <p className="mt-2 break-words text-sm text-destructive">
                      {task.reviewComment}
                    </p>
                  ) : null}
                </article>
              );
            })}
          </div>
        )}
        <div
          hidden={Boolean(taskId)}
          className="items-center justify-between border-t p-4 [&:not([hidden])]:flex"
        >
          <span className="text-sm text-muted-foreground">
            {t("designProjects.schedule.pagination", { page: schedule.tasks.page, totalPages })}
          </span>
          <div className="flex gap-2">
            <Button
              variant="outline"
              size="icon"
              className="min-h-11 min-w-11"
              aria-label={t("designProjects.schedule.action.previous")}
              disabled={schedule.tasks.page <= 1 || loading}
              onClick={() => updateQuery({ page: schedule.tasks.page - 1 })}
            >
              <ChevronLeft className="h-4 w-4" />
            </Button>
            <Button
              variant="outline"
              size="icon"
              className="min-h-11 min-w-11"
              aria-label={t("common.next")}
              disabled={schedule.tasks.page >= totalPages || loading}
              onClick={() => updateQuery({ page: schedule.tasks.page + 1 })}
            >
              <ChevronRight className="h-4 w-4" />
            </Button>
          </div>
        </div>
      </section>

      <div
        hidden={Boolean(taskId)}
        className="items-center gap-2 text-xs text-muted-foreground [&:not([hidden])]:flex"
      >
        <CheckCircle2 className="h-4 w-4" />
        <span>{t("designProjects.schedule.rollup.audit")}</span>
      </div>
      <DesignSchedulePhaseDialog
        operationalProjectId={operationalProjectId}
        phase={editingPhase}
        open={Boolean(editingPhase)}
        onOpenChange={(open) => !open && setEditingPhase(null)}
        onSaved={load}
        onReload={reloadPhaseVersion}
      />
      {priorityChange.reasonDialog}
      <Dialog open={historyTask !== null} onOpenChange={(open) => !open && setHistoryTask(null)}>
        <DialogContent
          className="max-h-[90vh] max-w-lg overflow-y-auto"
          aria-describedby={undefined}
        >
          <DialogHeader>
            <DialogTitle>{historyTask?.name}</DialogTitle>
          </DialogHeader>
          {historyTask && (
            <TaskPriorityHistory
              load={() =>
                adminApi.getDesignScheduleTaskPriorityHistory(operationalProjectId, historyTask.id)
              }
              version={historyTask.rowVersion}
            />
          )}
        </DialogContent>
      </Dialog>
      <DesignScheduleTaskDialog
        operationalProjectId={operationalProjectId}
        phases={schedule.phases}
        masterScheduleItems={masterScheduleItems}
        tasks={dependencyTasks}
        departments={departments}
        disciplines={disciplines}
        members={team?.members ?? []}
        designLeadUserId={project.designLeadUserId}
        initialPhaseId={initialPhaseId}
        initialNodeId={initialNodeId}
        taskWeightTotals={weightTotals}
        task={editingTask}
        open={taskDialogOpen}
        onOpenChange={setTaskDialogOpen}
        onSaved={load}
        onReload={reloadTaskVersion}
      />
    </div>
  );
};
