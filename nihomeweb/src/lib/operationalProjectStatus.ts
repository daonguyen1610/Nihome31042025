import type { OperationalProjectStatus } from "@/services/adminApi";

export const operationalProjectStatusClass: Record<OperationalProjectStatus, string> = {
  Planning: "border-info/30 bg-info-soft text-info-strong",
  Active: "border-success/30 bg-success-soft text-success-strong",
  OnHold: "border-warning/40 bg-warning-soft text-warning-strong",
  Completed: "border-border bg-muted/30 text-foreground",
  Cancelled: "border-destructive/20 bg-destructive/10 text-destructive",
};
