import type { ComponentProps } from "react";
import { ScrollableTabsList } from "@/components/ui/scrollable-tabs-list";
import { cn } from "@/lib/utils";

export const workspaceTabClass =
  "rounded-md min-h-9 pointer-coarse:min-h-11 px-3 motion-reduce:transition-none data-[state=active]:bg-card data-[state=active]:text-brand data-[state=active]:shadow-sm";

export function WorkspaceTabList({
  className,
  ...props
}: ComponentProps<typeof ScrollableTabsList>) {
  return (
    <ScrollableTabsList
      {...props}
      variant="pill"
      centerActiveTab
      className={cn(
        "whitespace-nowrap rounded-lg border border-border bg-muted/75 backdrop-blur-sm",
        className,
      )}
    />
  );
}
