import { ADMIN_PERMS } from "@/lib/adminPermissions";
import type { OverviewScope } from "@/services/admin/workOverviewApi";

/** The groups a person may open, in the order of the tabs (009-reports-kpi FR-025). */
export function overviewGroups(has: (permission: string) => boolean): OverviewScope[] {
  const projects = has(ADMIN_PERMS.operationalProjects);
  return [
    ...(projects && has(ADMIN_PERMS.operationalProjectsViewAll) ? (["company"] as const) : []),
    ...(projects ? (["department"] as const) : []),
    ...(projects || has(ADMIN_PERMS.workPackages) ? (["mine"] as const) : []),
  ];
}
