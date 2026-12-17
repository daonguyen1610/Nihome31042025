import type { ReactNode } from "react";
import { Link } from "react-router-dom";
import { ArrowLeft } from "lucide-react";
import { cn } from "@/lib/utils";

export interface RecordHeaderProps {
  backTo?: string;
  backLabel?: string;
  title: ReactNode;
  badge?: ReactNode;
  subtitle?: ReactNode;
  actions?: ReactNode;
  className?: string;
}

/**
 * Standard Record Detail header from DESIGN.md ("Record detail"):
 * Back link -> title with status pill and quiet metadata on the left,
 * next-step actions (at most one primary button) on the right.
 */
export function RecordHeader({
  backTo,
  backLabel,
  title,
  badge,
  subtitle,
  actions,
  className,
}: RecordHeaderProps) {
  return (
    <div className={cn("space-y-3", className)}>
      {backTo && backLabel ? (
        <Link
          to={backTo}
          className="inline-flex items-center gap-1.5 text-sm text-muted-foreground transition-colors hover:text-foreground focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring focus-visible:rounded-sm pointer-coarse:min-h-11"
        >
          <ArrowLeft className="h-4 w-4 shrink-0" aria-hidden />
          <span className="break-words">{backLabel}</span>
        </Link>
      ) : null}
      <header className="flex flex-col gap-3 lg:flex-row lg:items-start lg:justify-between">
        <div className="min-w-0 space-y-1">
          <div className="flex flex-wrap items-center gap-2.5">
            <h1 className="text-xl font-semibold tracking-tight sm:text-2xl break-words text-foreground">
              {title}
            </h1>
            {badge}
          </div>
          {subtitle ? <div className="text-sm text-muted-foreground">{subtitle}</div> : null}
        </div>
        {actions ? (
          <div className="flex shrink-0 flex-wrap items-center gap-2">{actions}</div>
        ) : null}
      </header>
    </div>
  );
}
