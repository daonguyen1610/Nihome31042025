import type { ReactNode } from "react";
import { cn } from "@/lib/utils";

/**
 * Status tags from DESIGN.md ("Status tags"): a coloured dot and a dark word, with no fill and no
 * border, so a table of them reads as text. Every status has a written label.
 * Never use `destructive` as a status tone.
 */
export type StatusTone =
  "neutral" | "muted" | "info" | "warning" | "success" | "danger" | "indigo" | "late";

/** A tag without a box. `border-transparent` wins whether or not the element draws a border. */
export const PLAIN_TAG = "border-transparent bg-transparent px-0 text-[13px] text-foreground";
const DOT = `${PLAIN_TAG} before:mr-1 before:inline-block before:size-2 before:shrink-0 before:rounded-full before:content-['']`;

export const STATUS_TONE_CLASSES: Record<StatusTone, string> = {
  neutral: `${DOT} before:bg-muted-foreground/60`,
  muted: `${DOT} before:bg-muted-foreground/60`,
  info: `${DOT} before:bg-info`,
  warning: `${DOT} before:bg-warning`,
  success: `${DOT} before:bg-success`,
  danger: `${DOT} before:bg-danger`,
  indigo: `${DOT} before:bg-indigo`,
  // Overdue work: the word is heavier as well.
  late: `${DOT} font-semibold before:bg-danger`,
};

export type SeverityLevel = "Low" | "Medium" | "High" | "Critical";

const BAR = `status-pill ${PLAIN_TAG} before:mr-1 before:h-3 before:w-[3px] before:shrink-0 before:rounded-sm before:content-['']`;

/** How serious something is: a bar, so it never reads as a status. The two urgent levels are bold. */
export const SEVERITY_CLASSES: Record<SeverityLevel, string> = {
  Low: `${BAR} before:bg-success`,
  Medium: `${BAR} before:bg-info`,
  High: `${BAR} font-bold before:bg-warning`,
  Critical: `${BAR} font-bold before:bg-danger`,
};

export function statusPillClass(tone: StatusTone): string {
  return cn("status-pill border", STATUS_TONE_CLASSES[tone]);
}

export interface StatusPillProps {
  tone: StatusTone;
  children: ReactNode;
  className?: string;
  testId?: string;
}

/** The shared status tag of every admin module. */
export function StatusPill({ tone, children, className, testId }: StatusPillProps) {
  return (
    <span className={cn(statusPillClass(tone), className)} data-testid={testId}>
      {children}
    </span>
  );
}
