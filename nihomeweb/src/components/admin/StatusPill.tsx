import type { ReactNode } from "react";
import { cn } from "@/lib/utils";

/**
 * Canonical status tones from DESIGN.md ("Status tones").
 * Every status communicates meaning through both tone and written label.
 * Never use `destructive` as a status fill; use `danger` instead.
 */
export type StatusTone = "neutral" | "muted" | "info" | "warning" | "success" | "danger" | "indigo";

export const STATUS_TONE_CLASSES: Record<StatusTone, string> = {
  neutral: "border-border bg-workspace/90 text-muted-foreground",
  muted: "border-border bg-workspace/90 text-muted-foreground",
  info: "border-info/25 bg-info-soft/80 text-info-strong",
  warning: "border-warning/35 bg-warning-soft/85 text-warning-strong",
  success: "border-success/25 bg-success-soft/80 text-success-strong",
  danger: "border-danger/25 bg-danger-soft/85 text-danger-strong",
  indigo: "border-indigo/25 bg-indigo/10 text-indigo",
};

const STATUS_DOT_CLASSES: Record<StatusTone, string> = {
  neutral: "bg-muted-foreground/60",
  muted: "bg-muted-foreground/60",
  info: "bg-info",
  warning: "bg-warning",
  success: "bg-success",
  danger: "bg-danger",
  indigo: "bg-indigo",
};

export function statusPillClass(tone: StatusTone): string {
  return cn(
    "inline-flex shrink-0 items-center gap-1.5 whitespace-nowrap rounded-md border px-2 py-0.5 text-[11px] font-medium leading-4",
    STATUS_TONE_CLASSES[tone],
  );
}

export interface StatusPillProps {
  tone: StatusTone;
  children: ReactNode;
  className?: string;
  testId?: string;
}

/** Shared architectural status tag with mineral dot + written label across all Nihome ERP modules. */
export function StatusPill({ tone, children, className, testId }: StatusPillProps) {
  return (
    <span className={cn(statusPillClass(tone), className)} data-testid={testId}>
      <span
        className={cn("h-1.5 w-1.5 shrink-0 rounded-full", STATUS_DOT_CLASSES[tone])}
        aria-hidden
      />
      {children}
    </span>
  );
}
