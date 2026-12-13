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
          "flex h-10 w-full rounded-md border border-input bg-background px-3 py-2 text-base ring-offset-background file:cursor-pointer file:rounded-md file:border-0 file:bg-transparent file:px-2 file:py-1 file:text-sm file:font-medium file:text-foreground file:transition-colors hover:file:bg-accent active:file:bg-accent/80 placeholder:text-muted-foreground focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring focus-visible:ring-offset-2 disabled:cursor-not-allowed disabled:opacity-50 aria-[invalid=true]:border-destructive md:text-sm",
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
