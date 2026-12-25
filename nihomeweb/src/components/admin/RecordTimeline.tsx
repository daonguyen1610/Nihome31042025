import type { ReactNode } from "react";
import { Paperclip, type LucideIcon } from "lucide-react";
import { Button } from "@/components/ui/button";

export interface RecordTimelineEntry {
  id: number;
  icon: LucideIcon;
  title: string;
  status: ReactNode;
  metadata: ReactNode;
  details?: ReactNode;
  attachments?: ReactNode;
}

export function RecordTimeline({
  entries,
  label,
}: {
  entries: RecordTimelineEntry[];
  label: string;
}) {
  return (
    <ol aria-label={label} className="mt-4">
      {entries.map(({ id, icon: Icon, title, status, metadata, details, attachments }) => (
        <li key={id} className="group relative flex gap-3 pb-5 last:pb-0 sm:gap-4">
          <div className="relative flex w-7 shrink-0 justify-center" aria-hidden>
            <span className="absolute bottom-[-1.25rem] top-7 w-px bg-border group-last:hidden" />
            <span className="z-10 grid size-7 place-items-center rounded-full border border-border bg-workspace text-muted-foreground">
              <Icon className="size-4" />
            </span>
          </div>
          <div className="min-w-0 flex-1 space-y-2 border-b border-border/80 pb-4 group-last:border-0 group-last:pb-0">
            <div className="flex flex-wrap items-center gap-x-3 gap-y-1">
              <h3 className="break-words text-sm font-semibold">{title}</h3>
              {status}
            </div>
            <div className="flex flex-wrap gap-x-4 gap-y-1 text-xs text-muted-foreground">
              {metadata}
            </div>
            {details && <div className="space-y-1 text-sm">{details}</div>}
            {attachments && <div className="flex flex-wrap gap-2 pt-1">{attachments}</div>}
          </div>
        </li>
      ))}
    </ol>
  );
}

export function RecordAttachment({ label, onClick }: { label: string; onClick: () => void }) {
  return (
    <Button
      type="button"
      variant="outline"
      className="h-auto min-h-8 max-w-full whitespace-normal break-words py-1.5 text-left"
      size="sm"
      onClick={onClick}
    >
      <Paperclip className="size-4 shrink-0" aria-hidden />
      <span className="min-w-0 [overflow-wrap:anywhere]">{label}</span>
    </Button>
  );
}
