import type { MyWorkItem } from "@/services/admin/myWorkApi";

/** Where a task sits, by the name people know: its work package or design schedule. */
export function workPlace(item: MyWorkItem, t: (key: string) => string) {
  return item.isInternal
    ? [t("workPackages.kind.Internal"), item.containerName].filter(Boolean).join(" · ")
    : (item.containerName ?? item.containerCode);
}
