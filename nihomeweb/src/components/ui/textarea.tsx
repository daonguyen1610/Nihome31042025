import { useFieldId } from "@/components/ui/field-scope";
import * as React from "react";

import { cn } from "@/lib/utils";

export type TextareaProps = React.TextareaHTMLAttributes<HTMLTextAreaElement>;

const Textarea = React.forwardRef<HTMLTextAreaElement, TextareaProps>(
  ({ className, id, ...props }, ref) => {
    const fieldId = useFieldId(id);
    return (
      <textarea
        id={fieldId}
        className={cn(
          "flex min-h-[84px] w-full rounded-md border border-input bg-card px-3 py-2 text-[13px] shadow-[0_1px_2px_rgba(15,23,42,0.03)] ring-offset-background transition-[border-color,box-shadow,background-color] duration-150 hover:border-slate-300 placeholder:text-muted-foreground/80 focus-visible:border-brand/60 focus-visible:outline-none focus-visible:ring-[3px] focus-visible:ring-brand/15 disabled:cursor-not-allowed disabled:opacity-50 aria-[invalid=true]:border-destructive",
          className,
        )}
        ref={ref}
        {...props}
      />
    );
  },
);
Textarea.displayName = "Textarea";

export { Textarea };
