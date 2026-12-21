import type {
  DesignScheduleTaskResponse,
  UpsertDesignScheduleTaskRequest,
} from "@/services/admin/types/designProjects";

/**
 * The edit request that changes nothing about a saved task. The edit dialog and a Gantt drag both start here,
 * so a drag never drops the CC list, the predecessors or a link. Dates are yyyy-MM-dd.
 */
export function designTaskRequestFrom(
  task: DesignScheduleTaskResponse,
): UpsertDesignScheduleTaskRequest {
  return {
    code: task.code,
    name: task.name,
    description: task.description ?? null,
    departmentCode: task.departmentCode,
    disciplineCode: task.disciplineCode ?? null,
    assigneeMemberId: task.assigneeMemberId,
    approverMemberId: task.approverMemberId,
    parentTaskId: task.parentTaskId ?? null,
    projectScheduleNodeId: task.projectScheduleNodeId ?? null,
    resourceSummary: task.resourceSummary ?? null,
    vendorId: task.vendorId ?? null,
    downstreamContractId: task.downstreamContractId ?? null,
    isCritical: task.isCritical,
    isMilestone: task.isMilestone,
    plannedStart: task.plannedStart.slice(0, 10),
    plannedEnd: task.plannedEnd.slice(0, 10),
    actualStart: task.actualStart?.slice(0, 10) ?? null,
    actualEnd: task.actualEnd?.slice(0, 10) ?? null,
    status: task.status,
    progressPercent: task.progressPercent,
    priority: task.priority,
    weight: task.weight,
    predecessorTaskIds: task.predecessorTaskIds,
    ccMemberIds: task.ccMemberIds,
    rowVersion: task.rowVersion,
  };
}
