import { cn } from "@/lib/utils";

/**
 * Curated desaturated architectural tints for deterministic person monograms.
 * Low-saturation mineral tones keep tables calm while making owners scannable at a glance.
 */
const AVATAR_TONES = [
  "bg-blue-100 text-blue-700 ring-blue-200",
  "bg-emerald-100 text-emerald-700 ring-emerald-200",
  "bg-amber-100 text-amber-800 ring-amber-200",
  "bg-rose-100 text-rose-700 ring-rose-200",
  "bg-violet-100 text-violet-700 ring-violet-200",
  "bg-cyan-100 text-cyan-800 ring-cyan-200",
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
