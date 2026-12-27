import { useFieldId } from "@/components/ui/field-scope";
import { DateTimeInput } from "@/components/ui/date-time-input";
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
    const Control =
      type === "datetime-local"
        ? DateTimeInput
        : type === "number" && grouping
          ? NumberInput
          : "input";
    return (
      <Control
        id={fieldId}
        type={type}
        className={cn(
          "flex h-9 w-full rounded-md border border-input bg-card px-3 py-1.5 text-base shadow-[0_1px_2px_rgba(15,23,42,0.03)] ring-offset-background transition-[border-color,box-shadow,background-color] duration-150 hover:border-slate-300 file:cursor-pointer file:rounded-md file:border-0 file:bg-transparent file:px-2 file:py-1 file:text-sm file:font-medium file:text-foreground file:transition-colors hover:file:bg-accent active:file:bg-accent/80 placeholder:text-muted-foreground/80 focus-visible:border-brand/60 focus-visible:outline-none focus-visible:ring-[3px] focus-visible:ring-brand/15 disabled:cursor-not-allowed disabled:opacity-50 aria-[invalid=true]:border-destructive md:text-[13px]",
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
