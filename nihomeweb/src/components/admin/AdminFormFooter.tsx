import type { ComponentProps } from "react";
import { DialogFooter } from "@/components/ui/dialog";
import { cn } from "@/lib/utils";

type AdminFormFooterProps = ComponentProps<typeof DialogFooter> & {
  sticky?: boolean;
};

export function AdminFormFooter({ className, sticky, ...props }: AdminFormFooterProps) {
  return (
    <DialogFooter
      className={cn(
        "min-w-0 shrink-0 bg-card sm:flex-wrap",
        "[&>button]:h-auto [&>button]:min-h-10 [&>button]:max-w-full [&>button]:whitespace-normal [&>button]:py-2 [&>button]:pointer-coarse:min-h-11",
        sticky && "sticky bottom-0 z-10 pb-3",
        className,
      )}
      {...props}
    />
  );
}
