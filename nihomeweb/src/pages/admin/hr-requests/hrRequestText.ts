import { formatDate } from "@/lib/displaySettings";
import { STATUS_TONE_CLASSES } from "@/components/admin/StatusPill";
import type { HrRequestStatus, HrRequestSummary } from "@/services/admin/hrRequestsApi";

export const HR_STATUS_TONE: Record<HrRequestStatus, string> = {
  Pending: STATUS_TONE_CLASSES.info,
  Returned: STATUS_TONE_CLASSES.warning,
  Approved: STATUS_TONE_CLASSES.success,
  Rejected: STATUS_TONE_CLASSES.danger,
  Withdrawn: STATUS_TONE_CLASSES.muted,
};

/** Date-only values carry no time zone, so they are shown as written. */
export const hrDate = (value: string, lang: string) => formatDate(value, lang, { timeZone: "UTC" });

/** The one line that says what a request asks for. */
export function hrSummary(
  item: HrRequestSummary,
  lang: string,
  t: (key: string, params?: Record<string, string | number>) => string,
): string {
  if (item.type === "Leave" && item.leaveFrom && item.leaveTo)
    return t("hrRequests.summary.leave", {
      from: hrDate(item.leaveFrom, lang),
      to: hrDate(item.leaveTo, lang),
    });
  if (item.type === "Resignation" && item.lastWorkingDate)
    return t("hrRequests.summary.resignation", { date: hrDate(item.lastWorkingDate, lang) });
  return t("hrRequests.summary.recruitment", {
    position: item.position ?? "",
    quantity: item.quantity ?? 0,
    date: item.neededBy ? hrDate(item.neededBy, lang) : "",
  });
}
