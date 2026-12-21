import { STATUS_TONE_CLASSES, type StatusTone } from "@/components/admin/StatusPill";
import type { ContractStatus } from "@/services/adminApi";

export const contractStatusTone = {
  Draft: "muted",
  UnderReview: "info",
  Approved: "success",
  Signed: "info",
  InProgress: "info",
  OnHold: "warning",
  Settled: "success",
  Liquidated: "muted",
  Cancelled: "muted",
} as const satisfies Record<ContractStatus, StatusTone>;

export const contractStatusClass = Object.fromEntries(
  Object.entries(contractStatusTone).map(([status, tone]) => [status, STATUS_TONE_CLASSES[tone]]),
) as Record<ContractStatus, string>;
