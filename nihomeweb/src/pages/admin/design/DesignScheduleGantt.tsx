import {
  MasterScheduleGantt,
  type LinkedGanttRow,
} from "@/components/admin/schedule/MasterScheduleGantt";
import { ScheduleGantt, type GanttRow } from "@/components/admin/schedule/ScheduleGantt";
import { useScheduleOverrunPrompt } from "@/components/admin/schedule/useScheduleOverrunPrompt";
import { useToast } from "@/hooks/use-toast";
import { useUiError } from "@/hooks/useUiError";
import { useI18n } from "@/lib/i18n";
import { newIdempotencyKey } from "@/lib/api";
import type { DateRange } from "@/lib/scheduleTimeline";
import { adminApi } from "@/services/adminApi";
import type {
  DesignSchedulePhaseResponse,
  DesignScheduleTaskResponse,
  OperationalProjectMemberResponse,
  ProjectScheduleItemResponse,
} from "@/services/adminApi";
import { designTaskRequestFrom } from "./designTaskRequest";

const phaseRow = (phaseId: number) => `phase:${phaseId}`;
const taskRow = (taskId: number) => `task:${taskId}`;
const taskIdOf = (rowId: string) => Number(rowId.slice("task:".length));
const day = (value: string) => value.slice(0, 10);

/**
 * The dossier's design tasks under the items of the published master schedule. Without one they are
 * grouped by design phase.
 */
export function DesignScheduleGantt({
  operationalProjectId,
  phases,
  tasks,
  members,
  items,
  canEdit,
  onOpenTask,
  onAddTask,
  onSaved,
}: {
  operationalProjectId: number;
  phases: DesignSchedulePhaseResponse[];
  tasks: DesignScheduleTaskResponse[];
  members: OperationalProjectMemberResponse[];
  /** Items of the published master schedule; empty without one. */
  items: ProjectScheduleItemResponse[];
  canEdit: boolean;
  onOpenTask: (task: DesignScheduleTaskResponse) => void;
  onAddTask?: (phaseId?: number, itemNodeId?: string) => void;
  onSaved: () => Promise<void>;
}) {
  const { t } = useI18n();
  const { toast } = useToast();
  const uiError = useUiError();
  const overrun = useScheduleOverrunPrompt();

  const memberById = new Map(members.map((member) => [member.id, member]));
  const taskById = new Map(tasks.map((task) => [task.id, task]));

  const phaseRows: GanttRow[] = phases.map((phase, index) => {
    const own = tasks.filter((task) => task.phaseId === phase.id);
    const starts = own.map((task) => day(task.plannedStart)).sort();
    const ends = own.map((task) => day(task.plannedEnd)).sort();
    return {
      nodeId: phaseRow(phase.id),
      parentNodeId: "",
      wbsCode: String(index + 1),
      kind: "group",
      label: t(`designProjects.stage.${phase.code}`),
      start: starts[0] ?? null,
      end: ends[ends.length - 1] ?? null,
      frame: null,
      canDrag: false,
      onAdd: onAddTask ? () => onAddTask(phase.id) : undefined,
    };
  });
  const underItems = items.length > 0;
  const taskRows: LinkedGanttRow[] = tasks.map((task) => {
    const after = task.predecessorTaskIds.map((id) => taskById.get(id)?.code ?? `#${id}`);
    return {
      nodeId: taskRow(task.id),
      itemNodeId: task.projectScheduleNodeId,
      parentRowId: task.parentTaskId ? taskRow(task.parentTaskId) : null,
      wbsCode: task.code,
      kind: task.isMilestone ? "milestone" : "task",
      label: task.name,
      meta: [
        underItems && t(`designProjects.stage.${task.phaseCode}`),
        memberById.get(task.assigneeMemberId)?.userName,
        after.length && `${t("designProjects.schedule.timeline.after")} ${after.join(", ")}`,
      ]
        .filter(Boolean)
        .join(" · "),
      start: task.plannedStart,
      end: task.plannedEnd,
      scheduleFrame: task.scheduleFrame,
      progressPercent: task.progressPercent,
      overdue: task.overdue,
      // A task waiting for approval or already approved is locked by the server.
      canDrag:
        canEdit &&
        task.status !== "Completed" &&
        !["Pending", "Approved"].includes(task.approvalStatus),
    };
  });
  // Without a published schedule the phases are the only breakdown there is.
  const phaseGroupedRows: GanttRow[] = taskRows.map(
    ({ itemNodeId: _item, parentRowId, ...row }) => {
      const task = taskById.get(taskIdOf(row.nodeId))!;
      const parent = task.parentTaskId ? taskById.get(task.parentTaskId) : undefined;
      return {
        ...row,
        parentNodeId:
          parentRowId && parent?.phaseId === task.phaseId ? parentRowId : phaseRow(task.phaseId),
        frame: null,
      };
    },
  );

  const move = async (task: DesignScheduleTaskResponse, range: DateRange) => {
    const body = {
      ...designTaskRequestFrom(task),
      plannedStart: range.start,
      plannedEnd: range.end,
    };
    try {
      const saved = await overrun.withReason((scheduleOverrunReason) =>
        adminApi.updateDesignScheduleTask(
          operationalProjectId,
          task.id,
          { ...body, scheduleOverrunReason },
          newIdempotencyKey(),
        ),
      );
      if (!saved) return false;
      toast({ title: t("scheduleGantt.saved") });
      await onSaved();
      return true;
    } catch (cause) {
      toast({ variant: "destructive", title: uiError(cause) });
      // A stale row would make every later drag of this bar fail too.
      await onSaved();
      return false;
    }
  };

  const open = (row: GanttRow) => {
    const task = taskById.get(taskIdOf(row.nodeId));
    if (task) onOpenTask(task);
  };
  const drag = async (row: GanttRow, range: DateRange) => {
    const task = taskById.get(taskIdOf(row.nodeId));
    return task ? move(task, range) : false;
  };

  return (
    <>
      {underItems ? (
        <MasterScheduleGantt
          items={items}
          tasks={taskRows}
          emptyText={t("designProjects.schedule.timeline.empty")}
          onOpen={open}
          onAddTask={onAddTask ? (item) => onAddTask(undefined, item.nodeId) : undefined}
          onMove={drag}
        />
      ) : (
        <ScheduleGantt
          rows={tasks.length ? [...phaseRows, ...phaseGroupedRows] : []}
          emptyText={t("designProjects.schedule.timeline.empty")}
          onOpen={open}
          onMove={drag}
        />
      )}
      {overrun.dialog}
    </>
  );
}
