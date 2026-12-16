import * as React from "react";
import { Slot } from "@radix-ui/react-slot";
import { cva, type VariantProps } from "class-variance-authority";

import { cn } from "@/lib/utils";

const buttonVariants = cva(
  "inline-flex items-center justify-center gap-2 whitespace-nowrap rounded-md text-[13px] font-medium ring-offset-background transition-all duration-150 active:scale-[0.985] focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring focus-visible:ring-offset-2 disabled:pointer-events-none disabled:opacity-50 [&_svg]:pointer-events-none [&_svg]:size-4 [&_svg]:shrink-0 [&>svg]:!mx-0",
  {
    variants: {
      variant: {
        default:
          "bg-gradient-to-r from-[#D91E36] to-[#EA434E] text-white shadow-[0_2px_8px_-1px_rgba(217,30,54,0.36),inset_0_1px_0_rgba(255,255,255,0.2)] hover:from-[#C2182F] hover:to-[#DC313D] hover:shadow-[0_4px_12px_-1px_rgba(217,30,54,0.44)] disabled:bg-muted disabled:bg-none disabled:text-muted-foreground disabled:shadow-none disabled:opacity-100",
        destructive:
          "bg-destructive text-destructive-foreground shadow-[0_1px_3px_rgba(185,28,28,0.22)] hover:bg-destructive/90 disabled:bg-muted disabled:text-muted-foreground disabled:shadow-none disabled:opacity-100",
        // A delete or reject trigger; the filled variant is only for the final confirmation.
        destructiveOutline:
          "border border-danger/30 bg-card text-destructive shadow-[0_1px_2px_rgba(15,23,42,0.03)] hover:border-destructive/50 hover:bg-danger-soft/70 hover:text-destructive",
        outline:
          "border border-input bg-card text-foreground shadow-[0_1px_2px_rgba(15,23,42,0.04)] hover:border-slate-300 hover:bg-accent/70 hover:text-accent-foreground",
        secondary: "bg-secondary text-secondary-foreground hover:bg-secondary/80",
        ghost: "hover:bg-accent/75 hover:text-accent-foreground",
        link: "text-brand underline-offset-4 hover:underline",
      },
      size: {
        // Touch screens get the 44px minimum target while desktop stays crisp at 36px.
        default: "h-9 px-3.5 py-2 pointer-coarse:min-h-11",
        sm: "h-8 rounded-md px-2.5 text-xs pointer-coarse:min-h-11",
        lg: "h-10 rounded-md px-6 text-sm",
        icon: "h-9 w-9 pointer-coarse:min-h-11 pointer-coarse:min-w-11",
      },
    },
    defaultVariants: {
      variant: "default",
      size: "default",
    },
  },
);

export interface ButtonProps
  extends React.ButtonHTMLAttributes<HTMLButtonElement>, VariantProps<typeof buttonVariants> {
  asChild?: boolean;
}

const Button = React.forwardRef<HTMLButtonElement, ButtonProps>(
  ({ className, variant, size, asChild = false, ...props }, ref) => {
    const Comp = asChild ? Slot : "button";
    return (
      <Comp className={cn(buttonVariants({ variant, size, className }))} ref={ref} {...props} />
    );
  },
);
Button.displayName = "Button";

export { Button, buttonVariants };
