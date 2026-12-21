import {
  MasterScheduleGantt,
  type LinkedGanttRow,
} from "@/components/admin/schedule/MasterScheduleGantt";
import { useI18n } from "@/lib/i18n";
import type { DateRange } from "@/lib/scheduleTimeline";
import type {
  DepartmentWorkTaskResponse,
  ProjectScheduleItemResponse,
} from "@/services/admin/types/operationalProjects";

const HIDDEN_STATUSES = ["Cancelled", "Disabled"];
const OPEN_STATUSES = ["Planned", "InProgress"];

const taskRow = (taskId: number) => `task:${taskId}`;
const taskIdOf = (rowId: string) => Number(rowId.slice("task:".length));

/** The package's tasks under the master-schedule items the sales department published. */
export function WorkPackageGantt({
  tasks,
  items,
  scheduleHidden,
  canEdit,
  onOpenTask,
  onAddTask,
  onMoveTask,
}: {
  tasks: DepartmentWorkTaskResponse[];
  /** Items of the published master schedule; empty without one. */
  items: ProjectScheduleItemResponse[];
  /** The project has a master schedule this user cannot read. */
  scheduleHidden: boolean;
  canEdit: boolean;
  onOpenTask: (taskId: number) => void;
  onAddTask?: (item: ProjectScheduleItemResponse) => void;
  onMoveTask: (task: DepartmentWorkTaskResponse, range: DateRange) => Promise<boolean>;
}) {
  const { t } = useI18n();
  const shownTasks = tasks.filter((task) => !HIDDEN_STATUSES.includes(task.status));
  const taskById = new Map(shownTasks.map((task) => [task.id, task]));
  const rows: LinkedGanttRow[] = shownTasks.map((task) => ({
    nodeId: taskRow(task.id),
    itemNodeId: task.projectScheduleNodeId,
    parentRowId: task.parentTaskId ? taskRow(task.parentTaskId) : null,
    wbsCode: task.wbsCode,
    kind: "task",
    label: task.title,
    meta: task.assigneeName,
    start: task.plannedStart,
    end: task.plannedEnd,
    scheduleFrame: task.scheduleFrame,
    progressPercent: task.progressPercent,
    overdue: task.isOverdue,
    canDrag: canEdit && OPEN_STATUSES.includes(task.status),
  }));

  return (
    <div className="space-y-3 p-4">
      {scheduleHidden && (
        <p className="text-sm text-muted-foreground">{t("scheduleGantt.noScheduleAccess")}</p>
      )}
      <MasterScheduleGantt
        items={items}
        tasks={rows}
        emptyText={t("scheduleGantt.empty")}
        onOpen={(row) => onOpenTask(taskIdOf(row.nodeId))}
        onAddTask={onAddTask}
        onMove={async (row, range) => {
          const task = taskById.get(taskIdOf(row.nodeId));
          return task ? onMoveTask(task, range) : false;
        }}
      />
    </div>
  );
}
