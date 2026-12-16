import type { ReactNode } from "react";
import { cn } from "@/lib/utils";

/**
 * Canonical status tones from DESIGN.md ("Status tones").
 * Every status communicates meaning through both tone and written label.
 * Never use `destructive` as a status fill; use `danger` instead.
 */
export type StatusTone = "neutral" | "muted" | "info" | "warning" | "success" | "danger" | "indigo";

export const STATUS_TONE_CLASSES: Record<StatusTone, string> = {
  neutral: "border-border bg-muted text-muted-foreground",
  muted: "border-border bg-muted text-muted-foreground",
  info: "border-info/30 bg-info-soft text-info-strong",
  warning: "border-warning/40 bg-warning-soft text-warning-strong",
  success: "border-success/30 bg-success-soft text-success-strong",
  danger: "border-danger/30 bg-danger-soft text-danger-strong",
  indigo: "border-indigo/30 bg-indigo/12 text-indigo",
};

export function statusPillClass(tone: StatusTone): string {
  return cn(
    "inline-flex shrink-0 items-center gap-1 whitespace-nowrap rounded-full border px-2.5 py-0.5 text-xs font-medium leading-4",
    STATUS_TONE_CLASSES[tone],
  );
}

export interface StatusPillProps {
  tone: StatusTone;
  children: ReactNode;
  className?: string;
  testId?: string;
}

/** Shared status pill used across all Nihome ERP modules. */
export function StatusPill({ tone, children, className, testId }: StatusPillProps) {
  return (
    <span className={cn(statusPillClass(tone), className)} data-testid={testId}>
      {children}
    </span>
  );
}
