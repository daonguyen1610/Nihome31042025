import type { ReactNode } from "react";
import type { LucideIcon } from "lucide-react";

export function RecordStatusSummary({
  icon: Icon,
  title,
  details,
  children,
}: {
  icon: LucideIcon;
  title: string;
  details?: ReactNode;
  children?: ReactNode;
}) {
  return (
    <div className="mt-4 flex items-start gap-3 border-t border-border pt-4">
      <Icon className="mt-0.5 size-5 shrink-0 text-muted-foreground" aria-hidden />
      <div className="min-w-0 space-y-2">
        <p className="break-words text-base font-semibold leading-6">{title}</p>
        {details && <div className="space-y-1 text-sm text-muted-foreground">{details}</div>}
        {children}
      </div>
    </div>
  );
}
