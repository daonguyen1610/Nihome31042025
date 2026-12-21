import { useState } from "react";
import { ScheduleGantt, type GanttRow } from "@/components/admin/schedule/ScheduleGantt";
import { Checkbox } from "@/components/ui/checkbox";
import { Input } from "@/components/ui/input";
import { useI18n } from "@/lib/i18n";
import type { DateRange } from "@/lib/scheduleTimeline";
import { matchesAllTerms } from "@/lib/searchMatch";
import type { ProjectScheduleItemResponse } from "@/services/admin/types/operationalProjects";

const itemRow = (nodeId: string) => `item:${nodeId}`;
const day = (value: string) => value.slice(0, 10);

/** A department's or designer's task, to hang under its master-schedule item. */
export type LinkedGanttRow = Omit<GanttRow, "parentNodeId" | "frame"> & {
  itemNodeId: string | null | undefined;
  /** The parent task's row id; used when both sit under the same item. */
  parentRowId?: string | null;
};

/**
 * Tasks under the master-schedule items the sales department published, so a child schedule keeps
 * the parent's work breakdown. By default only items that hold a task (and their parents) show; the
 * toggle shows the rest so a task can be added to them.
 */
export function MasterScheduleGantt({
  items,
  tasks,
  emptyText,
  onOpen,
  onAddTask,
  onMove,
}: {
  items: ProjectScheduleItemResponse[];
  tasks: LinkedGanttRow[];
  emptyText: string;
  onOpen: (row: GanttRow) => void;
  onAddTask?: (item: ProjectScheduleItemResponse) => void;
  onMove?: (row: GanttRow, next: DateRange) => Promise<boolean>;
}) {
  const { t } = useI18n();
  const [showAll, setShowAll] = useState(false);
  const [search, setSearch] = useState("");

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
  tasks.forEach((task) => want(task.itemNodeId));

  const itemRows: GanttRow[] = items
    .filter((item) => wanted.has(item.nodeId))
    .map((item) => ({
      nodeId: itemRow(item.nodeId),
      parentNodeId: item.parentNodeId ? itemRow(item.parentNodeId) : "",
      wbsCode: item.wbsCode,
      kind: "group",
      isMilestone: item.isMilestone,
      label: item.title,
      start: item.plannedStart,
      end: item.plannedEnd,
      frame: null,
      canDrag: false,
      // Tasks link to a lowest-level item, so only those offer to add one.
      onAdd: onAddTask && !parents.has(item.nodeId) ? () => onAddTask(item) : undefined,
    }));
  const taskById = new Map(tasks.map((task) => [task.nodeId, task]));
  const taskRows: GanttRow[] = tasks.map(({ itemNodeId, parentRowId, ...task }) => {
    const item = itemNodeId ? itemById.get(itemNodeId) : undefined;
    const parent = parentRowId ? taskById.get(parentRowId) : undefined;
    return {
      ...task,
      parentNodeId:
        parent && parent.itemNodeId === itemNodeId
          ? parent.nodeId
          : item
            ? itemRow(item.nodeId)
            : "",
      frame: item ? { start: day(item.plannedStart), end: day(item.plannedEnd) } : null,
    };
  });

  return (
    <div className="space-y-3">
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
        rows={[...itemRows, ...taskRows]}
        emptyText={emptyText}
        onOpen={onOpen}
        onMove={onMove}
      />
    </div>
  );
}
