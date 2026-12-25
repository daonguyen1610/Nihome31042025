import * as React from "react";
import { cva, type VariantProps } from "class-variance-authority";

import { PLAIN_TAG, STATUS_TONE_CLASSES } from "@/components/admin/StatusPill";
import { cn } from "@/lib/utils";

const badgeVariants = cva(
  "status-pill border transition-colors focus:outline-none focus:ring-2 focus:ring-ring focus:ring-offset-2",
  {
    variants: {
      // Tags carry no fill (DESIGN.md "Status tags"): only a destructive one gets a dot.
      variant: {
        default: PLAIN_TAG,
        secondary: PLAIN_TAG,
        destructive: STATUS_TONE_CLASSES.late,
        outline: PLAIN_TAG,
      },
    },
    defaultVariants: {
      variant: "default",
    },
  },
);

export interface BadgeProps
  extends React.HTMLAttributes<HTMLDivElement>, VariantProps<typeof badgeVariants> {}

function Badge({ className, variant, ...props }: BadgeProps) {
  return <div className={cn(badgeVariants({ variant }), className)} {...props} />;
}

export { Badge, badgeVariants };
