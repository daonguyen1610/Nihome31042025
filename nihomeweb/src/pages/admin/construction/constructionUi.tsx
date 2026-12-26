import type { ReactNode } from "react";
import { cn } from "@/lib/utils";
import { statusToneClass, type StatusTone } from "./constructionStatus";

/** The one status pill for every construction module: same shape, tone map and text label. */
export function ConstructionStatusBadge({
  tone,
  className,
  children,
}: {
  tone: StatusTone;
  className?: string;
  children: ReactNode;
}) {
  return <span className={cn(statusToneClass(tone), className)}>{children}</span>;
}
