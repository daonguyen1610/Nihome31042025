import { STATUS_TONE_CLASSES, type StatusTone } from "@/components/admin/StatusPill";
import type { OperationalProjectStatus } from "@/services/adminApi";

export const operationalProjectStatusTone = {
  Planning: "info",
  Active: "success",
  OnHold: "warning",
  Completed: "success",
  Cancelled: "muted",
} as const satisfies Record<OperationalProjectStatus, StatusTone>;

export const operationalProjectStatusClass = Object.fromEntries(
  Object.entries(operationalProjectStatusTone).map(([status, tone]) => [
    status,
    STATUS_TONE_CLASSES[tone],
  ]),
) as Record<OperationalProjectStatus, string>;
