import { ADMIN_PERMS } from "@/lib/adminPermissions";

type WorkRequest =
  | "activeProjects"
  | "onHoldProjects"
  | "activeDesigns"
  | "onHoldDesigns"
  | "collections"
  | "payments"
  | "taxTasks"
  | "pendingQuotes"
  | "sentQuotes"
  | "permits"
  | "tasks"
  | "punch"
  | "acceptance"
  | "pendingRequests"
  | "openAlerts"
  | "resourcesAwaitingContract"
  | "pendingIfc"
  | "rfqsUnderEvaluation"
  | "hseToFix"
  | "rfisOpen"
  | "qaqcWithOwner";

export type WorkCounts = Partial<
  Record<"total" | "ready" | "approved" | "overdue" | "dueSoon" | "expiringSoon", number>
>;

type WorkTile = {
  labelKey: string;
  /** Late work: the tile takes the danger tone while its count is above zero. */
  alert?: true;
  to: string;
  permission: string;
  request: WorkRequest;
  count?: keyof WorkCounts;
};

type WorkBlockDefinition =
  | { id: "approvals" | "attention"; panelPermission: string }
  | {
      id:
        | "projects"
        | "design"
        | "finance"
        | "sales"
        | "permits"
        | "supply"
        | "construction"
        | "acceptance";
      tiles: readonly WorkTile[];
      panelPermission?: string;
    };

export const procurementQueueTiles = [
  {
    labelKey: "procurement.queue.resources",
    to: "/admin/procurement-control?tab=resources&status=AwaitingContract",
    permission: ADMIN_PERMS.procurementResources,
    request: "resourcesAwaitingContract",
  },
  {
    labelKey: "dash.work.openAlerts",
    to: "/admin/procurement-control?tab=alerts&status=Open",
    permission: ADMIN_PERMS.procurementMaterialAlerts,
    request: "openAlerts",
  },
  {
    labelKey: "procurement.queue.ifc",
    to: "/admin/procurement-control?tab=ifc&status=pending",
    permission: ADMIN_PERMS.procurementIfc,
    request: "pendingIfc",
  },
] as const satisfies readonly WorkTile[];

const blocks: readonly WorkBlockDefinition[] = [
  { id: "approvals", panelPermission: ADMIN_PERMS.dashboard },
  { id: "attention", panelPermission: ADMIN_PERMS.workPackages },
  {
    id: "projects",
    tiles: [
      {
        labelKey: "dash.activeProjects",
        to: "/admin/operational-projects?status=Active",
        permission: ADMIN_PERMS.operationalProjects,
        request: "activeProjects",
      },
      {
        labelKey: "dash.work.onHoldProjects",
        to: "/admin/operational-projects?status=OnHold",
        permission: ADMIN_PERMS.operationalProjects,
        request: "onHoldProjects",
      },
    ],
  },
  {
    id: "design",
    tiles: [
      {
        labelKey: "designProjects.status.Active",
        to: "/admin/design-projects?status=Active",
        permission: ADMIN_PERMS.designProjects,
        request: "activeDesigns",
      },
      {
        labelKey: "designProjects.status.OnHold",
        to: "/admin/design-projects?status=OnHold",
        permission: ADMIN_PERMS.designProjects,
        request: "onHoldDesigns",
      },
    ],
  },
  {
    id: "finance",
    tiles: [
      {
        labelKey: "dash.work.overdueCollections",
        alert: true,
        to: "/admin/contracts?direction=Upstream&overdue=1",
        permission: ADMIN_PERMS.contracts,
        request: "collections",
      },
      {
        labelKey: "dash.work.readyPayments",
        to: "/admin/finance-control?tab=payments&status=ReadyForApproval",
        permission: ADMIN_PERMS.financePayments,
        request: "payments",
        count: "ready",
      },
      {
        labelKey: "dash.work.approvedPayments",
        to: "/admin/finance-control?tab=payments&status=Approved",
        permission: ADMIN_PERMS.financePayments,
        request: "payments",
        count: "approved",
      },
      {
        labelKey: "dash.work.overdueTax",
        alert: true,
        to: "/admin/finance/tax?overdue=1",
        permission: ADMIN_PERMS.financeTax,
        request: "taxTasks",
        count: "overdue",
      },
    ],
  },
  {
    id: "sales",
    panelPermission: ADMIN_PERMS.opportunities,
    tiles: [
      {
        labelKey: "dash.work.pendingQuotes",
        to: "/admin/quotes?status=PendingApproval",
        permission: ADMIN_PERMS.quotes,
        request: "pendingQuotes",
      },
      {
        labelKey: "quotes.status.SentToCustomer",
        to: "/admin/quotes?status=SentToCustomer",
        permission: ADMIN_PERMS.quotes,
        request: "sentQuotes",
      },
    ],
  },
  {
    id: "permits",
    tiles: [
      {
        labelKey: "permits.risk.overdue",
        alert: true,
        to: "/admin/permits?flag=overdue",
        permission: ADMIN_PERMS.permits,
        request: "permits",
        count: "overdue",
      },
      {
        labelKey: "permits.risk.dueSoon",
        to: "/admin/permits?flag=dueSoon",
        permission: ADMIN_PERMS.permits,
        request: "permits",
        count: "dueSoon",
      },
      {
        labelKey: "permits.risk.expiringSoon",
        to: "/admin/permits?flag=expiringSoon",
        permission: ADMIN_PERMS.permits,
        request: "permits",
        count: "expiringSoon",
      },
    ],
  },
  {
    id: "supply",
    tiles: [
      {
        labelKey: "dash.work.pendingRequests",
        to: "/admin/procurement-control?tab=requests&status=Submitted",
        permission: ADMIN_PERMS.procurementMaterialRequests,
        request: "pendingRequests",
      },
      ...procurementQueueTiles,
      {
        labelKey: "dash.work.rfqsUnderEvaluation",
        to: "/admin/procurement-control/rfqs?status=UnderEvaluation",
        permission: ADMIN_PERMS.procurementRfqs,
        request: "rfqsUnderEvaluation",
      },
    ],
  },
  {
    id: "construction",
    tiles: [
      {
        labelKey: "dash.work.overdueTasks",
        alert: true,
        to: "/admin/construction/tasks?overdue=1",
        permission: ADMIN_PERMS.constructionTasks,
        request: "tasks",
      },
      {
        labelKey: "dash.work.overduePunch",
        alert: true,
        to: "/admin/construction/punchlist?overdue=1",
        permission: ADMIN_PERMS.constructionPunch,
        request: "punch",
      },
      {
        labelKey: "dash.work.hseToFix",
        to: "/admin/construction/hse?status=Confirmed",
        permission: ADMIN_PERMS.constructionHse,
        request: "hseToFix",
      },
      {
        labelKey: "dash.work.rfisOpen",
        to: "/admin/construction/bch/qa-qc?tab=rfis&status=Open",
        permission: ADMIN_PERMS.rfis,
        request: "rfisOpen",
      },
      {
        labelKey: "dash.work.qaqcWithOwner",
        to: "/admin/construction/bch/qa-qc?tab=dossiers&status=PendingOwner",
        permission: ADMIN_PERMS.constructionQaQc,
        request: "qaqcWithOwner",
      },
    ],
  },
  {
    id: "acceptance",
    tiles: [
      {
        labelKey: "dash.work.overdueAcceptance",
        alert: true,
        to: "/admin/construction/acceptance?overdue=1",
        permission: ADMIN_PERMS.constructionAcceptance,
        request: "acceptance",
      },
    ],
  },
];

const recruitmentUrl = "/admin/recruitment";
const recruitmentTiles = [
  { id: "openPositions", to: recruitmentUrl },
  { id: "totalApplications", to: recruitmentUrl },
] as const;

export type VisibleWorkBlock =
  | { id: "approvals" }
  | { id: "attention" }
  | { id: "recruitment"; tiles: typeof recruitmentTiles; to: typeof recruitmentUrl }
  | {
      id:
        | "projects"
        | "design"
        | "finance"
        | "sales"
        | "permits"
        | "supply"
        | "construction"
        | "acceptance";
      tiles: WorkTile[];
      showPanel: boolean;
    };

export function visibleBlocks(has: (permission: string) => boolean): VisibleWorkBlock[] {
  const visible: VisibleWorkBlock[] = [];
  for (const block of blocks) {
    const showPanel = block.panelPermission !== undefined && has(block.panelPermission);
    if ("tiles" in block) {
      const tiles = block.tiles.filter((tile) => has(tile.permission));
      if (tiles.length || showPanel) visible.push({ id: block.id, tiles, showPanel });
    } else if (showPanel) {
      visible.push({ id: block.id });
    }
  }
  if (has(ADMIN_PERMS.recruitment)) {
    visible.push({ id: "recruitment", tiles: recruitmentTiles, to: recruitmentUrl });
  }
  return visible;
}
