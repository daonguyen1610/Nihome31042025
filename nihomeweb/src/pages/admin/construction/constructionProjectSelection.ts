interface ProjectOption {
  id: number;
}

export function selectAccessibleProjectId(
  requestedProjectId: number,
  projects: ProjectOption[],
): number | null {
  if (
    Number.isInteger(requestedProjectId) &&
    requestedProjectId > 0 &&
    projects.some((project) => project.id === requestedProjectId)
  ) {
    return requestedProjectId;
  }
  return projects[0]?.id ?? null;
}

interface DelegatedQueueItem {
  linkUrl: string;
  projectCode?: string | null;
  onBehalfOfUserName?: string | null;
}

/**
 * The project of a record that waits for the user as a delegate, found by the project id in its
 * link. The user's own project list does not hold it.
 */
export function delegatedProjectFrom(items: DelegatedQueueItem[], projectId: number) {
  const item = items.find(
    (entry) =>
      entry.onBehalfOfUserName &&
      new URLSearchParams(entry.linkUrl.split("?")[1]).get("projectId") === String(projectId),
  );
  return item?.projectCode && item.onBehalfOfUserName
    ? { id: projectId, code: item.projectCode, approverName: item.onBehalfOfUserName }
    : null;
}

export function selectDesignProjectId(
  requestedDesignProjectId: number,
  defaultDesignProjectId: number | null,
  projects: ProjectOption[],
): number | null {
  if (
    Number.isInteger(requestedDesignProjectId) &&
    requestedDesignProjectId > 0 &&
    projects.some((project) => project.id === requestedDesignProjectId)
  ) {
    return requestedDesignProjectId;
  }
  if (
    defaultDesignProjectId != null &&
    projects.some((project) => project.id === defaultDesignProjectId)
  ) {
    return defaultDesignProjectId;
  }
  return projects[0]?.id ?? null;
}
