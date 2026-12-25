import type { StatusTone } from "@/components/admin/StatusPill";

const APPROVAL_TONES: Record<string, StatusTone> = {
  Submitted: "info",
  Approved: "success",
  // An approved work-package BOQ becomes the tender BOQ.
  TenderApproved: "success",
  Rejected: "danger",
};

/** Offers, BOQ files and finance reviews share one approval lifecycle. */
export const approvalTone = (status: string): StatusTone => APPROVAL_TONES[status] ?? "neutral";
