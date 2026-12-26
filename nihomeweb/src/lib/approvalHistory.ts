import type { ResourceApprovalHistoryItem } from "@/services/admin/types/procurement";

export const isBoqExcessState = (state: string) =>
  state === "BoqExcessSplit" || state === "BoqExcessWaiting";

const RESOURCE_CHAIN_STATES = [
  "PendingResourceSiteCheck",
  "PendingResourceApproval",
  "ResourceReturned",
  "ResourceApproved",
  "MaterialRequestSubmitted",
];

export function approvalHistoryTitle(
  t: (key: string, params?: Record<string, string | number>) => string,
  entry: ResourceApprovalHistoryItem,
  statusPrefix: "construction.status" | "procurement.status",
) {
  if (entry.state === "LateNotice") {
    return entry.daysLeft != null && entry.requiredDays != null
      ? t("procurement.request.lateNotice.title", {
          days: entry.daysLeft,
          required: entry.requiredDays,
        })
      : t("procurement.request.lateNotice.history");
  }
  if (isBoqExcessState(entry.state)) return t(`procurement.boqExcess.history.${entry.state}`);
  const prefix = RESOURCE_CHAIN_STATES.includes(entry.state) ? "construction.status" : statusPrefix;
  return t(`${prefix}.${entry.state}`);
}
