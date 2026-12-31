import { visibleBlocks } from "@/components/admin/dashboard/workTiles";
import {
  canSeeCashOverview,
  canSeeContractOverview,
} from "@/components/admin/finance/financeSections";
import { ADMIN_PERMS } from "@/lib/adminPermissions";

export type DepartmentAreaId =
  "crm" | "design" | "procurement" | "finance" | "legal" | "site" | "cm";

type Has = (permission: string) => boolean;
type AreaProject = { id: number; projectManagerUserId?: number | null };

type DepartmentArea = {
  /** The menu group whose first entry this overview is. */
  groupId: string;
  /** Home page count blocks that belong to this department. */
  blocks: readonly string[];
  /**
   * The department's page for one project and the codes its route accepts. Without them, or where
   * there is no such page, a project row opens the project itself.
   */
  target?: {
    to: (projectId: number) => string;
    codes: readonly string[];
    allows?: (project: AreaProject, has: Has, userId: number | undefined) => boolean;
  };
};

export const departmentAreas: Record<DepartmentAreaId, DepartmentArea> = {
  crm: { groupId: "crm", blocks: ["projects", "sales"] },
  design: { groupId: "design", blocks: ["design"] },
  procurement: {
    groupId: "procurement",
    blocks: ["supply"],
    target: {
      to: (id) => `/admin/procurement-control?projectId=${id}`,
      codes: [
        ADMIN_PERMS.procurement,
        ADMIN_PERMS.procurementMaterialRequests,
        ADMIN_PERMS.procurementResources,
        ADMIN_PERMS.procurementIfc,
        ADMIN_PERMS.procurementWarehouse,
        ADMIN_PERMS.procurementMaterialAlerts,
      ],
    },
  },
  finance: {
    groupId: "finance",
    blocks: ["finance"],
    target: {
      to: (id) => `/admin/finance/cash-flow?project=${id}`,
      codes: [ADMIN_PERMS.financeCashFlow],
      // The cash flow of one project is for its manager or for people who see every project's.
      allows: (project, has, userId) =>
        has(ADMIN_PERMS.financeCashFlowViewAll) ||
        (userId !== undefined && project.projectManagerUserId === userId),
    },
  },
  legal: {
    groupId: "permits",
    blocks: ["permits"],
    target: {
      to: (id) => `/admin/permits?operationalProjectId=${id}`,
      codes: [ADMIN_PERMS.permits],
    },
  },
  site: {
    groupId: "construction-bch",
    blocks: ["construction", "acceptance"],
    target: {
      to: (id) => `/admin/construction/bch/operations?projectId=${id}`,
      codes: [
        ADMIN_PERMS.constructionResourceRequests,
        ADMIN_PERMS.constructionDiary,
        ADMIN_PERMS.rollingPlans,
      ],
    },
  },
  cm: {
    groupId: "construction-cm",
    blocks: ["construction", "acceptance"],
    target: {
      to: (id) => `/admin/construction/cm/schedule?projectId=${id}`,
      codes: [ADMIN_PERMS.constructionCmPreparation, ADMIN_PERMS.constructionTasks],
    },
  },
};

export const overviewPath = (area: DepartmentAreaId) => `/admin/overview/${area}`;

export const isDepartmentArea = (value: string | undefined): value is DepartmentAreaId =>
  value !== undefined && Object.hasOwn(departmentAreas, value);

export const overviewBlocks = (area: DepartmentAreaId, has: Has) =>
  visibleBlocks(has).flatMap((block) =>
    departmentAreas[area].blocks.includes(block.id) && "showPanel" in block && block.tiles.length
      ? [{ ...block, showPanel: false }]
      : [],
  );

/** Whether the overview has anything to show this person; the menu adds it only then. */
export const hasOverviewContent = (area: DepartmentAreaId, has: Has) =>
  has(ADMIN_PERMS.operationalProjects) ||
  overviewBlocks(area, has).length > 0 ||
  (area === "finance" &&
    (canSeeContractOverview(has) || canSeeCashOverview(has) || has(ADMIN_PERMS.financeLoans)));

export function projectHref(
  area: DepartmentAreaId,
  project: AreaProject,
  has: Has,
  userId: number | undefined,
) {
  const target = departmentAreas[area].target;
  return target && target.codes.some(has) && (target.allows?.(project, has, userId) ?? true)
    ? target.to(project.id)
    : `/admin/operational-projects/${project.id}`;
}
