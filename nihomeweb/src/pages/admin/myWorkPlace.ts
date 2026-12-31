import type { MyWorkItem } from "@/services/admin/myWorkApi";
import { taskStatusKey } from "./work-packages/workPackageFormatting";

export function myWorkStatusKey(item: MyWorkItem) {
  // Self-assigned work ends at Completed: nobody is waiting to verify it.
  if (item.source === "WorkTask")
    return item.status === "Completed" && !item.requiresVerification
      ? "workPackages.status.Completed"
      : taskStatusKey(item.status);
  const prefix = item.source === "DesignTask" ? "designProjects.schedule" : "constructionTasks";
  return `${prefix}.status.${item.status}`;
}

export function workPlace(item: MyWorkItem, t: (key: string) => string) {
  return item.isInternal
    ? [t("workPackages.kind.Internal"), item.containerName].filter(Boolean).join(" · ")
    : (item.containerName ?? item.containerCode);
}
