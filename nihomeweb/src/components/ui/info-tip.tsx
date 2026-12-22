import { useRef, useState, type ReactNode } from "react";
import { Info } from "lucide-react";
import { Popover, PopoverAnchor, PopoverContent } from "@/components/ui/popover";
import { useI18n } from "@/lib/i18n";
import { cn } from "@/lib/utils";

/**
 * The circled "i" beside a heading. The explanation opens in a bubble on hover or keyboard focus, and
 * on a tap on a touch screen, so the page does not carry a paragraph under every title.
 * `inTrigger` is for a heading that is itself a button (an accordion): it cannot hold a second
 * button, so the icon is a plain span that does not toggle the heading.
 */
export function InfoTip({
  children,
  inTrigger = false,
  className,
}: {
  children: ReactNode;
  inTrigger?: boolean;
  className?: string;
}) {
  const { t } = useI18n();
  const [open, setOpen] = useState(false);
  const touched = useRef(false);
  const label = t("common.infoTip");
  const props = {
    "aria-label": label,
    onMouseEnter: () => setOpen(true),
    onMouseLeave: () => setOpen(false),
    onPointerDown: (event: React.PointerEvent) => {
      touched.current = event.pointerType === "touch";
    },
    onClick: (event: React.MouseEvent) => {
      event.preventDefault();
      event.stopPropagation();
      if (touched.current) setOpen((current) => !current);
    },
    className: cn(
      "relative inline-flex h-5 w-5 shrink-0 items-center justify-center rounded-full pointer-coarse:after:absolute pointer-coarse:after:-inset-2 text-muted-foreground transition-colors hover:text-foreground focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring",
      className,
    ),
  };
  return (
    <Popover open={open} onOpenChange={(next) => !next && setOpen(false)}>
      <PopoverAnchor asChild>
        {inTrigger ? (
          <span role="img" {...props}>
            <Info className="h-4 w-4" />
          </span>
        ) : (
          <button
            type="button"
            {...props}
            onFocus={() => setOpen(true)}
            onBlur={() => setOpen(false)}
          >
            <Info className="h-4 w-4" />
          </button>
        )}
      </PopoverAnchor>
      <PopoverContent
        side="bottom"
        align="start"
        className="w-80 max-w-[calc(100vw-2rem)] space-y-2 p-3 text-sm font-normal leading-relaxed"
        onOpenAutoFocus={(event) => event.preventDefault()}
        onCloseAutoFocus={(event) => event.preventDefault()}
      >
        {children}
      </PopoverContent>
    </Popover>
  );
}
