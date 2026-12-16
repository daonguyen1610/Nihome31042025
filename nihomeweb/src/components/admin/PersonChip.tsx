import { cn } from "@/lib/utils";

/**
 * Curated desaturated architectural tints for deterministic person monograms.
 * Low-saturation mineral tones keep tables calm while making owners scannable at a glance.
 */
const AVATAR_TONES = [
  "bg-[hsl(214_35%_92%)] text-[hsl(214_48%_30%)] ring-[hsl(214_30%_84%)]",
  "bg-[hsl(158_28%_91%)] text-[hsl(158_44%_26%)] ring-[hsl(158_24%_82%)]",
  "bg-[hsl(34_42%_91%)] text-[hsl(28_58%_29%)] ring-[hsl(34_34%_82%)]",
  "bg-[hsl(354_34%_93%)] text-[hsl(354_52%_36%)] ring-[hsl(354_28%_85%)]",
  "bg-[hsl(258_28%_93%)] text-[hsl(258_38%_34%)] ring-[hsl(258_22%_85%)]",
  "bg-[hsl(192_32%_91%)] text-[hsl(196_48%_28%)] ring-[hsl(192_26%_82%)]",
] as const;

function hashName(name: string): number {
  let hash = 0;
  for (let i = 0; i < name.length; i++) {
    hash = (hash * 31 + name.charCodeAt(i)) | 0;
  }
  return Math.abs(hash);
}

function getInitials(name: string): string {
  const parts = name.trim().split(/\s+/).filter(Boolean);
  if (parts.length === 0) return "?";
  if (parts.length === 1) return parts[0].slice(0, 2).toUpperCase();
  return `${parts[0][0]}${parts[parts.length - 1][0]}`.toUpperCase();
}

export interface PersonChipProps {
  name?: string | null;
  fallback?: string;
  size?: "xs" | "sm";
  className?: string;
}

/** Deterministic monogram avatar + name for owners, PMs, and leads across ERP lists. */
export function PersonChip({ name, fallback = "—", size = "sm", className }: PersonChipProps) {
  const trimmed = name?.trim();
  if (!trimmed) {
    return <span className={cn("text-muted-foreground", className)}>{fallback}</span>;
  }
  const tone = AVATAR_TONES[hashName(trimmed) % AVATAR_TONES.length];
  const initials = getInitials(trimmed);

  return (
    <span className={cn("inline-flex min-w-0 items-center gap-2", className)} title={trimmed}>
      <span
        aria-hidden
        className={cn(
          "inline-flex shrink-0 items-center justify-center rounded-full font-semibold ring-1 ring-inset",
          size === "xs" ? "h-5 w-5 text-[9.5px]" : "h-[22px] w-[22px] text-[10px]",
          tone,
        )}
      >
        {initials}
      </span>
      <span className="truncate">{trimmed}</span>
    </span>
  );
}
