/** Priority levels of department, design and construction tasks, lowest first. */
export const TASK_PRIORITIES = ["Low", "Medium", "High", "Urgent"] as const;

export type TaskPriority = (typeof TASK_PRIORITIES)[number];

export const DEFAULT_TASK_PRIORITY: TaskPriority = "Medium";

export const TASK_PRIORITY_KEYS: Record<TaskPriority, string> = {
  Low: "taskPriority.low",
  Medium: "taskPriority.medium",
  High: "taskPriority.high",
  Urgent: "taskPriority.urgent",
};

export const priorityRank = (priority: TaskPriority) => TASK_PRIORITIES.indexOf(priority);

export type TaskPriorityFilterValue = "all" | TaskPriority;

export const TASK_PRIORITY_FILTERS: readonly TaskPriorityFilterValue[] = [
  "all",
  ...TASK_PRIORITIES,
];

type TreeTask = { id: number; parentTaskId?: number | null; priority: TaskPriority };

/** Ids to show when a task tree is filtered: the matches and their parents, to keep the tree. */
export function priorityMatchIds(tasks: readonly TreeTask[], filter: TaskPriority): Set<number> {
  const byId = new Map(tasks.map((task) => [task.id, task]));
  const shown = new Set<number>();
  for (const match of tasks.filter((task) => task.priority === filter)) {
    let current: TreeTask | undefined = match;
    while (current && !shown.has(current.id)) {
      shown.add(current.id);
      current = current.parentTaskId ? byId.get(current.parentTaskId) : undefined;
    }
  }
  return shown;
}
