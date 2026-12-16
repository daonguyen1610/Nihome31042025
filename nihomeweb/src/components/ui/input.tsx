import { useFieldId } from "@/components/ui/field-scope";
import { NumberInput } from "@/components/ui/number-input";
import * as React from "react";

import { cn } from "@/lib/utils";

type InputProps = React.ComponentProps<"input"> & {
  /** Off for years and record ids, which are never written with thousands separators. */
  grouping?: boolean;
};

const Input = React.forwardRef<HTMLInputElement, InputProps>(
  ({ className, type, id, grouping = true, ...props }, ref) => {
    const fieldId = useFieldId(id);
    const Control = type === "number" && grouping ? NumberInput : "input";
    return (
      <Control
        id={fieldId}
        type={type}
        className={cn(
          "flex h-9 w-full rounded-md border border-input bg-card px-3 py-1.5 text-base shadow-[0_1px_2px_rgba(22,25,32,0.03)] ring-offset-background transition-colors file:cursor-pointer file:rounded-md file:border-0 file:bg-transparent file:px-2 file:py-1 file:text-sm file:font-medium file:text-foreground file:transition-colors hover:file:bg-accent active:file:bg-accent/80 placeholder:text-muted-foreground/80 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring/60 focus-visible:ring-offset-1 disabled:cursor-not-allowed disabled:opacity-50 aria-[invalid=true]:border-destructive md:text-[13px]",
          className,
        )}
        ref={ref}
        {...props}
      />
    );
  },
);
Input.displayName = "Input";

export { Input };
