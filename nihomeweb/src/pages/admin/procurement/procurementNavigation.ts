import { ADMIN_PERMS } from "@/lib/adminPermissions";

type Has = (code: string) => boolean;

export const procurementControlPath = "/admin/procurement-control";
export const purchasingPath = `${procurementControlPath}/purchasing`;
export const rfqPath = `${procurementControlPath}/rfqs`;

export const catalogTabs = [
  { to: "/admin/vendors", labelKey: "nav.vendors", permission: ADMIN_PERMS.vendors },
  { to: "/admin/equipment", labelKey: "nav.equipment", permission: ADMIN_PERMS.equipment },
];

export const procurementWorkQueues = {
  resources: { permission: ADMIN_PERMS.procurementResources },
  alerts: { permission: ADMIN_PERMS.procurementMaterialAlerts },
  ifc: { permission: ADMIN_PERMS.procurementIfc },
} as const;

export const baseControlPermissions = [
  ADMIN_PERMS.procurement,
  ADMIN_PERMS.procurementMaterialRequests,
  ...Object.values(procurementWorkQueues).map((queue) => queue.permission),
];

const purchasingViews = [
  { tab: "rfqs", permission: ADMIN_PERMS.procurementRfqs },
  { tab: "contracts", permission: ADMIN_PERMS.procurementContractLines },
  { tab: "warehouse", permission: ADMIN_PERMS.procurementWarehouse },
  { tab: "ratings", permission: ADMIN_PERMS.procurementRatings },
] as const;

export const purchasingPermissions = purchasingViews.map((view) => view.permission);

export function purchasingTabs(has: Has) {
  return purchasingViews.filter((view) => has(view.permission)).map((view) => view.tab);
}

export function legacyPurchasingHref(search: string) {
  const next = new URLSearchParams(search);
  if (!next.get("tab")) next.set("tab", "contracts");
  return { pathname: purchasingPath, search: next.toString() };
}

export function purchasingTabHref(tab: string, params: URLSearchParams) {
  const next = new URLSearchParams(params);
  if (tab === "rfqs") {
    // A filter from another tab means nothing to the RFQ list; an old RFQ link keeps its own.
    const from = next.get("tab");
    if (from && from !== "rfqs") {
      next.delete("status");
      next.delete("page");
    }
    next.delete("tab");
    return { pathname: rfqPath, search: next.toString() };
  }
  next.set("tab", tab);
  next.delete("rfqId");
  next.delete("sourceTenderId");
  next.delete("page");
  next.delete("status");
  return { pathname: purchasingPath, search: next.toString() };
}
