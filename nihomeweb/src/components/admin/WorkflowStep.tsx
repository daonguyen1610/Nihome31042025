import { Check } from "lucide-react";
import type { ReactNode } from "react";
import { cn } from "@/lib/utils";

/** One step of a flow list; only the current one stands out, the rest read as quiet text. */
export function WorkflowStep({
  state,
  marker,
  children,
}: {
  state: "done" | "current" | "next";
  marker: ReactNode;
  children: ReactNode;
}) {
  return (
    <li
      aria-current={state === "current" ? "step" : undefined}
      className={cn(
        "flex items-start gap-2.5 text-sm",
        state === "current" ? "font-semibold text-foreground" : "text-muted-foreground",
      )}
    >
      <span
        aria-hidden
        className={cn(
          "flex size-5 shrink-0 items-center justify-center rounded-full font-mono text-xs",
          state === "current"
            ? "bg-primary text-primary-foreground"
            : state === "done"
              ? "text-success-strong"
              : "border border-border",
        )}
      >
        {state === "done" ? <Check className="size-4" /> : marker}
      </span>
      <span className="min-w-0 break-words">{children}</span>
    </li>
  );
}
