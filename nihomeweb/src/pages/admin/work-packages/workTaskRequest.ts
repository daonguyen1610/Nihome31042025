import { DEFAULT_TASK_PRIORITY } from "@/lib/taskPriority";
import type {
  DepartmentWorkTaskResponse,
  UpsertDepartmentWorkTaskRequest,
} from "@/services/admin/types/operationalProjects";

/**
 * The edit request that changes nothing about a saved task. The edit form and a Gantt drag both start here,
 * so a drag never drops the CC list, the predecessors or a link. Dates are yyyy-MM-dd.
 */
export function workTaskRequestFrom(
  task: DepartmentWorkTaskResponse,
): UpsertDepartmentWorkTaskRequest {
  return {
    parentTaskId: task.parentTaskId ?? null,
    wbsCode: task.wbsCode,
    title: task.title,
    description: task.description ?? "",
    departmentRoleGroupId: task.departmentRoleGroupId,
    assigneeUserId: task.assigneeUserId,
    approverUserId: task.approverUserId ?? null,
    kpiDefinitionId: task.kpiDefinitionId ?? null,
    projectScheduleNodeId: task.projectScheduleNodeId ?? null,
    priority: task.priority ?? DEFAULT_TASK_PRIORITY,
    plannedStart: task.plannedStart.slice(0, 10),
    plannedEnd: task.plannedEnd.slice(0, 10),
    ccUserIds: task.ccUserIds,
    predecessorTaskIds: task.predecessorTaskIds,
    rowVersion: task.rowVersion,
  };
}
