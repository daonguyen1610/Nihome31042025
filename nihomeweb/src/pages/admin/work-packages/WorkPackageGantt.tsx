import { useState } from "react";
import { ScheduleGantt, type GanttRow } from "@/components/admin/schedule/ScheduleGantt";
import { Checkbox } from "@/components/ui/checkbox";
import { Input } from "@/components/ui/input";
import { useI18n } from "@/lib/i18n";
import { matchesAllTerms } from "@/lib/searchMatch";
import type { DateRange } from "@/lib/scheduleTimeline";
import type {
  DepartmentWorkTaskResponse,
  ProjectScheduleItemResponse,
} from "@/services/admin/types/operationalProjects";

const HIDDEN_STATUSES = ["Cancelled", "Disabled"];
const OPEN_STATUSES = ["Planned", "InProgress"];

const itemRow = (nodeId: string) => `item:${nodeId}`;
const taskRow = (taskId: number) => `task:${taskId}`;
const day = (value: string) => value.slice(0, 10);

/**
 * The package's tasks under the master-schedule items the sales department published. By default only
 * items that hold a task (and their parents) show; the toggle shows the rest so a task can be added.
 */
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
  const [showAll, setShowAll] = useState(false);
  const [search, setSearch] = useState("");

  const shownTasks = tasks.filter((task) => !HIDDEN_STATUSES.includes(task.status));
  const itemById = new Map(items.map((item) => [item.nodeId, item]));
  const parents = new Set(items.map((item) => item.parentNodeId).filter(Boolean));

  const wanted = new Set<string>();
  const want = (nodeId: string | null | undefined) => {
    let item = nodeId ? itemById.get(nodeId) : undefined;
    while (item && !wanted.has(item.nodeId)) {
      wanted.add(item.nodeId);
      item = item.parentNodeId ? itemById.get(item.parentNodeId) : undefined;
    }
  };
  if (showAll)
    items
      .filter((item) => matchesAllTerms(`${item.wbsCode} ${item.title}`, search))
      .forEach((item) => want(item.nodeId));
  shownTasks.forEach((task) => want(task.projectScheduleNodeId));

  const taskById = new Map(shownTasks.map((task) => [task.id, task]));
  const groupRows: GanttRow[] = items
    .filter((item) => wanted.has(item.nodeId))
    .map((item) => ({
      nodeId: itemRow(item.nodeId),
      parentNodeId: item.parentNodeId ? itemRow(item.parentNodeId) : "",
      wbsCode: item.wbsCode,
      kind: "group",
      label: `${item.wbsCode} · ${item.title}`,
      start: item.plannedStart,
      end: item.plannedEnd,
      frame: { start: day(item.plannedStart), end: day(item.plannedEnd) },
      canDrag: false,
      // Tasks link to a lowest-level item, so only those offer to add one.
      onAdd: onAddTask && !parents.has(item.nodeId) ? () => onAddTask(item) : undefined,
    }));
  const taskRows: GanttRow[] = shownTasks.map((task) => {
    const item = task.projectScheduleNodeId ? itemById.get(task.projectScheduleNodeId) : undefined;
    const parent = task.parentTaskId ? taskById.get(task.parentTaskId) : undefined;
    const underParent = parent && parent.projectScheduleNodeId === task.projectScheduleNodeId;
    return {
      nodeId: taskRow(task.id),
      parentNodeId: underParent ? taskRow(parent.id) : item ? itemRow(item.nodeId) : "",
      wbsCode: task.wbsCode,
      kind: "task",
      label: `${task.wbsCode} · ${task.title}`,
      meta: task.assigneeName,
      start: task.plannedStart,
      end: task.plannedEnd,
      frame: item ? { start: day(item.plannedStart), end: day(item.plannedEnd) } : null,
      scheduleFrame: task.scheduleFrame,
      progressPercent: task.progressPercent,
      overdue: task.isOverdue,
      canDrag: canEdit && OPEN_STATUSES.includes(task.status),
    };
  });

  return (
    <div className="space-y-3 p-4">
      {scheduleHidden && (
        <p className="text-sm text-muted-foreground">{t("scheduleGantt.noScheduleAccess")}</p>
      )}
      {items.length > 0 && (
        <div className="flex flex-wrap items-center gap-3">
          <label className="flex min-h-9 items-center gap-2 text-sm">
            <Checkbox checked={showAll} onCheckedChange={(value) => setShowAll(value === true)} />
            {t("scheduleGantt.showAllItems")}
          </label>
          {showAll && (
            <Input
              className="h-9 w-full sm:w-64"
              value={search}
              placeholder={t("scheduleGantt.searchItems")}
              aria-label={t("scheduleGantt.searchItems")}
              onChange={(event) => setSearch(event.target.value)}
            />
          )}
        </div>
      )}
      <ScheduleGantt
        rows={[...groupRows, ...taskRows]}
        emptyText={t("scheduleGantt.empty")}
        onOpen={(row) => onOpenTask(Number(row.nodeId.slice("task:".length)))}
        onMove={async (row, range) => {
          const task = taskById.get(Number(row.nodeId.slice("task:".length)));
          return task ? onMoveTask(task, range) : false;
        }}
      />
    </div>
  );
}
