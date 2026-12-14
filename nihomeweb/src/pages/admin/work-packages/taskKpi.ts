import type {
  DepartmentWorkPackageOptionsResponse,
  DepartmentWorkTaskResponse,
} from "@/services/admin/types/operationalProjects";

type KpiChoice = { id: number; nameKey: string };

export type TaskKpiState = {
  choices: KpiChoice[];
  selected?: KpiChoice;
  /** The saved indicator no longer fits, but stays while the assignee is unchanged. */
  keptOldLink: boolean;
  emptyReasonKey?: string;
  isParent: boolean;
};

/** Same rule as the server: an indicator of the assignee's KPI position, or the one already saved. */
export function taskKpiState(
  options: DepartmentWorkPackageOptionsResponse,
  assigneeUserId: number,
  definitionId: number | null | undefined,
  editing: DepartmentWorkTaskResponse | null,
): TaskKpiState {
  const positionId = options.users.find((user) => user.userId === assigneeUserId)?.kpiPositionId;
  const fitting: KpiChoice[] = options.kpiDefinitions.filter(
    (definition) => positionId != null && definition.kpiPositionId === positionId,
  );
  const saved =
    editing?.kpiDefinitionId && editing.assigneeUserId === assigneeUserId
      ? editing.kpiDefinitionId
      : null;
  const keptOldLink = saved != null && !fitting.some((definition) => definition.id === saved);
  const choices = keptOldLink
    ? [...fitting, { id: saved, nameKey: editing?.kpiDefinitionNameKey ?? "" }]
    : fitting;
  const emptyReasonKey = choices.length
    ? undefined
    : !assigneeUserId
      ? "workPackages.kpi.needAssignee"
      : positionId == null
        ? "workPackages.kpi.noPosition"
        : "workPackages.kpi.noIndicator";

  return {
    choices,
    selected: choices.find((definition) => definition.id === definitionId),
    keptOldLink: keptOldLink && definitionId === saved,
    emptyReasonKey,
    isParent: Boolean(editing?.hasSubtasks),
  };
}
