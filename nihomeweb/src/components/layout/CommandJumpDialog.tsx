import { useEffect, useMemo, useState } from "react";
import type { LucideIcon } from "lucide-react";
import {
  Command,
  CommandEmpty,
  CommandGroup,
  CommandInput,
  CommandItem,
  CommandList,
} from "@/components/ui/command";
import { Dialog, DialogContent, DialogDescription, DialogTitle } from "@/components/ui/dialog";
import { useI18n } from "@/lib/i18n";
import { matchesAllTerms } from "@/lib/searchMatch";

export interface JumpNavEntry {
  to: string;
  label: string;
  groupLabel?: string;
  icon: LucideIcon;
  /** Further addresses of the same page, so the breadcrumb can name it there too. */
  also?: string[];
  /** Names of the tabs inside the page, so search still finds them. */
  keywords?: string;
}

/**
 * Keyboard-first quick page jump (Ctrl/Cmd+K) over every admin page the signed-in
 * account is permitted to open. Matches Vietnamese with or without accents.
 */
export function CommandJumpDialog({
  open,
  onOpenChange,
  items,
  onSelect,
}: {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  items: JumpNavEntry[];
  onSelect: (to: string) => void;
}) {
  const { t } = useI18n();
  const [query, setQuery] = useState("");

  useEffect(() => {
    const onKeyDown = (event: KeyboardEvent) => {
      if ((event.metaKey || event.ctrlKey) && event.key.toLowerCase() === "k") {
        event.preventDefault();
        onOpenChange(!open);
        return;
      }
      if (
        !open &&
        event.key === "/" &&
        !event.metaKey &&
        !event.ctrlKey &&
        !event.altKey &&
        !(event.target instanceof HTMLInputElement) &&
        !(event.target instanceof HTMLTextAreaElement) &&
        !(event.target instanceof HTMLSelectElement) &&
        !(event.target instanceof HTMLElement && event.target.isContentEditable)
      ) {
        event.preventDefault();
        event.stopPropagation();
        setQuery("");
        onOpenChange(true);
        window.requestAnimationFrame(() => setQuery(""));
      }
    };
    window.addEventListener("keydown", onKeyDown);
    return () => window.removeEventListener("keydown", onKeyDown);
  }, [open, onOpenChange]);

  useEffect(() => {
    if (!open) setQuery("");
  }, [open]);

  const grouped = useMemo(() => {
    const filtered = query.trim()
      ? items.filter((item) =>
          matchesAllTerms(`${item.label} ${item.groupLabel ?? ""} ${item.keywords ?? ""}`, query),
        )
      : items;
    const groups = new Map<string, JumpNavEntry[]>();
    for (const item of filtered) {
      const heading = item.groupLabel ?? t("nav.section.mine");
      const list = groups.get(heading) ?? [];
      list.push(item);
      groups.set(heading, list);
    }
    return Array.from(groups.entries());
  }, [items, query, t]);

  return (
    <Dialog open={open} onOpenChange={onOpenChange}>
      <DialogContent className="overflow-hidden p-0 shadow-lg">
        <DialogTitle className="sr-only">{t("nav.findPage")}</DialogTitle>
        <DialogDescription className="sr-only">{t("nav.findPage")}</DialogDescription>
        <Command
          shouldFilter={false}
          className="[&_[cmdk-group-heading]]:px-2 [&_[cmdk-group-heading]]:py-1.5 [&_[cmdk-group-heading]]:text-[11px] [&_[cmdk-group-heading]]:font-semibold [&_[cmdk-group-heading]]:uppercase [&_[cmdk-group-heading]]:tracking-[0.05em] [&_[cmdk-group-heading]]:text-muted-foreground [&_[cmdk-group]:not([hidden])_~[cmdk-group]]:pt-1 [&_[cmdk-group]]:px-2 [&_[cmdk-input-wrapper]_svg]:h-4 [&_[cmdk-input-wrapper]_svg]:w-4 [&_[cmdk-input]]:h-11 [&_[cmdk-item]]:rounded-md [&_[cmdk-item]]:px-2.5 [&_[cmdk-item]]:py-2.5 [&_[cmdk-item]_svg]:h-4 [&_[cmdk-item]_svg]:w-4"
        >
          <CommandInput
            value={query}
            onValueChange={setQuery}
            placeholder={t("nav.findPage")}
            aria-label={t("nav.findPage")}
          />
          <CommandList>
            {grouped.length === 0 ? (
              <CommandEmpty>{t("common.noResults")}</CommandEmpty>
            ) : (
              grouped.map(([heading, entries]) => (
                <CommandGroup key={heading} heading={heading}>
                  {entries.map((entry) => {
                    const Icon = entry.icon;
                    return (
                      <CommandItem
                        key={entry.to}
                        value={entry.to}
                        onSelect={() => {
                          onOpenChange(false);
                          onSelect(entry.to);
                        }}
                        className="gap-2.5"
                      >
                        <Icon className="h-4 w-4 shrink-0 text-muted-foreground" aria-hidden />
                        <span className="min-w-0 flex-1 truncate font-medium">{entry.label}</span>
                      </CommandItem>
                    );
                  })}
                </CommandGroup>
              ))
            )}
          </CommandList>
        </Command>
      </DialogContent>
    </Dialog>
  );
}
