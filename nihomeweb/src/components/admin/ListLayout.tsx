import { useState, type ReactNode } from "react";
import { Columns3, Info, SlidersHorizontal } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Popover, PopoverContent, PopoverTrigger } from "@/components/ui/popover";
import { Tabs, TabsContent, TabsList, TabsTrigger } from "@/components/ui/tabs";
import { ScrollableTabsList } from "@/components/ui/scrollable-tabs-list";
import {
  DropdownMenu,
  DropdownMenuCheckboxItem,
  DropdownMenuContent,
  DropdownMenuTrigger,
} from "@/components/ui/dropdown-menu";
import { useI18n } from "@/lib/i18n";
import { cn } from "@/lib/utils";
import { groupNumber } from "@/lib/numberFormat";

/** An info button that opens help text in a popover, so the page itself shows only what people act on. */
export function HelpButton({ children }: { children: ReactNode }) {
  const { t } = useI18n();
  return (
    <Popover>
      <PopoverTrigger asChild>
        <Button
          type="button"
          variant="ghost"
          size="icon"
          className="-my-1 h-8 w-8 pointer-coarse:h-11 pointer-coarse:w-11 text-muted-foreground hover:text-foreground"
          aria-label={t("list.pageHelp")}
          title={t("list.pageHelp")}
        >
          <Info className="h-4 w-4" />
        </Button>
      </PopoverTrigger>
      <PopoverContent align="start" className="w-80 max-w-[calc(100vw-2rem)] space-y-2 text-sm">
        {children}
      </PopoverContent>
    </Popover>
  );
}

/**
 * The one page heading: name, how many records and the page's actions. Its help text waits behind
 * an info button, so a page opens on its work and not on a paragraph the person has read before.
 */
export function PageHeader({
  title,
  count,
  description,
  actions,
}: {
  title: string;
  count?: number;
  description?: string;
  actions?: ReactNode;
}) {
  const { t } = useI18n();
  return (
    <header className="flex flex-col gap-2.5 sm:flex-row sm:items-center sm:justify-between">
      <div className="flex min-w-0 flex-wrap items-center gap-x-2.5 gap-y-1">
        <h1 className="text-xl font-semibold tracking-tight sm:text-2xl text-foreground">
          {title}
        </h1>
        {/* The count sits beside the heading, so the heading is still just the page's name. */}
        {count !== undefined && (
          <span className="inline-flex items-center rounded-md border border-border bg-workspace/80 px-2 py-0.5 font-mono text-xs font-medium tabular-nums text-muted-foreground">
            {groupNumber(count)}
          </span>
        )}
        {description && <HelpButton>{description}</HelpButton>}
      </div>
      {actions && <div className="flex shrink-0 flex-wrap items-center gap-2">{actions}</div>}
    </header>
  );
}

export type ListTab<T extends string> = {
  value: T;
  label: string;
  count?: number;
  /** Work that is late or blocked stands out even while another tab is open. */
  urgent?: boolean;
};

/** Quick views over one list. Toggle buttons, not tabs: they filter, they don't swap panels. */
export function ListTabs<T extends string>({
  label,
  tabs,
  value,
  onChange,
  tabClassName,
}: {
  label: string;
  tabs: ListTab<T>[];
  value: T;
  onChange: (next: T) => void;
  tabClassName?: string;
}) {
  return (
    // The bottom rule is an inset shadow so the active underline can sit on it without
    // spilling out of the row, which would add a vertical scrollbar.
    <div
      className="no-scrollbar flex snap-x snap-proximity gap-1 overflow-x-auto shadow-[inset_0_-1px_0_hsl(var(--border))] md:flex-wrap md:overflow-visible"
      role="group"
      aria-label={label}
    >
      {tabs.map((tab) => {
        const active = tab.value === value;
        return (
          <button
            key={tab.value}
            type="button"
            aria-pressed={active}
            onClick={() => onChange(tab.value)}
            className={cn(
              "flex shrink-0 snap-start items-center gap-1.5 whitespace-nowrap rounded-t-md border-b-2 px-3 py-2 text-[13px] font-medium transition-[color,background-color,border-color] duration-150 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-inset focus-visible:ring-ring pointer-coarse:min-h-11",
              active
                ? "border-brand font-semibold text-foreground"
                : "border-transparent text-muted-foreground hover:bg-muted/45 hover:text-foreground",
              tabClassName,
            )}
          >
            {tab.label}
            {tab.count !== undefined && (
              <span
                className={cn(
                  "rounded-md px-1.5 py-0.5 font-mono text-xs font-medium tabular-nums leading-4",
                  tab.urgent && tab.count > 0
                    ? "bg-danger-soft text-danger-strong"
                    : active
                      ? "bg-brand-soft text-brand"
                      : "bg-workspace text-muted-foreground",
                )}
              >
                {groupNumber(tab.count)}
              </span>
            )}
          </button>
        );
      })}
    </div>
  );
}

/**
 * Tabs that swap a page between whole panels. They look like `ListTabs`, but keep tab
 * semantics, because each one shows a different screen rather than filtering one list.
 */
export function PageTabs<T extends string>({
  label,
  tabs,
  value,
  onChange,
  panel,
}: {
  label: string;
  tabs: { value: T; label: string; testId?: string }[];
  value: T;
  onChange: (next: T) => void;
  panel?: ReactNode;
}) {
  const { t } = useI18n();
  return (
    <Tabs value={value} onValueChange={(next) => onChange(next as T)}>
      <ScrollableTabsList
        aria-label={label}
        previousLabel={t("common.prev")}
        nextLabel={t("common.next")}
        className="gap-x-1 whitespace-nowrap rounded-none bg-transparent p-0 shadow-[inset_0_-1px_0_hsl(var(--border))] pointer-coarse:min-h-0"
      >
        {tabs.map((tab) => (
          <TabsTrigger
            key={tab.value}
            value={tab.value}
            data-testid={tab.testId}
            {...(panel === undefined ? { "aria-controls": undefined } : {})}
            className="min-h-9 pointer-coarse:min-h-11 shrink-0 rounded-none rounded-t-md border-b-2 border-transparent px-3 py-2 text-[13px] text-muted-foreground ring-offset-0 transition-[color,background-color,border-color] duration-150 hover:bg-muted/45 hover:text-foreground focus-visible:ring-inset focus-visible:ring-offset-0 data-[state=active]:border-brand data-[state=active]:bg-transparent data-[state=active]:font-semibold data-[state=active]:text-foreground data-[state=active]:shadow-none"
          >
            {tab.label}
          </TabsTrigger>
        ))}
      </ScrollableTabsList>
      {panel !== undefined && (
        <TabsContent value={value} className="mt-4">
          {panel}
        </TabsContent>
      )}
    </Tabs>
  );
}

/**
 * "All" plus one quick view per status that holds records. An empty status adds nothing
 * to choose, unless it is the one being viewed.
 */
export function statusTabs<T extends string>(
  allLabel: string,
  statuses: readonly T[],
  counts: Record<string, number> | null,
  selected: T | "",
  labelOf: (status: T) => string,
): ListTab<T | "">[] {
  return [
    {
      value: "",
      label: allLabel,
      count: counts ? Object.values(counts).reduce((sum, value) => sum + value, 0) : undefined,
    },
    ...statuses
      .filter((status) => (counts?.[status] ?? 0) > 0 || status === selected)
      .map((status) => ({
        value: status,
        label: labelOf(status),
        count: counts ? (counts[status] ?? 0) : undefined,
      })),
  ];
}

export function ListPanelFrame({
  views,
  toolbar,
  children,
  footer,
}: {
  /** Quick views, when the page already has its own tab row above the panel. */
  views?: ReactNode;
  toolbar: ReactNode;
  children: ReactNode;
  footer?: ReactNode;
}) {
  return (
    <section className="erp-surface overflow-hidden rounded-xl border border-border/85 bg-card">
      {views && <div className="px-2 pt-1">{views}</div>}
      <div className="flex flex-wrap items-center gap-2 border-b border-border/80 bg-workspace/70 px-3.5 py-2.5">
        {toolbar}
      </div>
      {children}
      {footer && (
        <div className="border-t border-border/80 bg-workspace/45 px-4 py-2.5">{footer}</div>
      )}
    </section>
  );
}

/**
 * One bordered surface for a list: search and filters on top, the records below.
 * Filters stay mounted-on-demand so the table starts high on the screen.
 */
export function ListPanel({
  views,
  search,
  searchClassName,
  filters,
  filterCount,
  filtersOpen,
  onFiltersOpenChange,
  onClear,
  tools,
  children,
  footer,
}: {
  views?: ReactNode;
  search: ReactNode;
  searchClassName?: string;
  filters: ReactNode;
  /** Filters in effect besides the search box and the quick views. */
  filterCount: number;
  filtersOpen: boolean;
  onFiltersOpenChange: (open: boolean) => void;
  /** Present while anything narrows the list. */
  onClear?: () => void;
  tools?: ReactNode;
  children: ReactNode;
  footer?: ReactNode;
}) {
  const { t } = useI18n();
  return (
    <ListPanelFrame
      views={views}
      footer={footer}
      toolbar={
        <>
          <div className={cn("min-w-0 flex-1 basis-56 sm:max-w-md", searchClassName)}>{search}</div>
          <Button
            type="button"
            variant="outline"
            className={cn(
              "h-9 bg-card",
              (filterCount > 0 || filtersOpen) &&
                "border-info/50 bg-info-soft text-info-strong hover:bg-info-soft hover:text-info-strong",
            )}
            aria-expanded={filtersOpen}
            onClick={() => onFiltersOpenChange(!filtersOpen)}
          >
            <SlidersHorizontal />
            {t("list.filters")}
            {filterCount > 0 && (
              <span className="rounded-md bg-info px-1.5 font-mono text-xs leading-4 text-white tabular-nums">
                {groupNumber(filterCount)}
              </span>
            )}
          </Button>
          {onClear && (
            <Button
              type="button"
              variant="ghost"
              className="text-xs text-muted-foreground hover:text-foreground"
              onClick={onClear}
            >
              {t("common.clearFilters")}
            </Button>
          )}
          {tools && (
            <div className="ml-auto flex flex-wrap items-center justify-end gap-2">{tools}</div>
          )}
        </>
      }
    >
      {filtersOpen && (
        <div className="animate-erp-reveal grid gap-3 border-b border-border/80 bg-workspace/45 px-4 py-3.5 sm:grid-cols-2 lg:grid-cols-4">
          {filters}
        </div>
      )}
      {children}
    </ListPanelFrame>
  );
}

/** Columns this person chose to hide, remembered on this device. */
export function useHiddenColumns(storageKey: string) {
  const [hidden, setHidden] = useState<string[]>(() => {
    try {
      const saved = JSON.parse(localStorage.getItem(storageKey) ?? "[]");
      return Array.isArray(saved) ? saved : [];
    } catch {
      return [];
    }
  });
  const toggle = (id: string) =>
    setHidden((current) => {
      const next = current.includes(id) ? current.filter((x) => x !== id) : [...current, id];
      try {
        localStorage.setItem(storageKey, JSON.stringify(next));
      } catch {
        // The choice then lasts until the page is reloaded.
      }
      return next;
    });
  return { isShown: (id: string) => !hidden.includes(id), toggle };
}

/** Table-only control; cards below xl always show every fact. */
export function ColumnMenu({
  columns,
  isShown,
  onToggle,
}: {
  columns: { id: string; label: string }[];
  isShown: (id: string) => boolean;
  onToggle: (id: string) => void;
}) {
  const { t } = useI18n();
  return (
    <DropdownMenu>
      <DropdownMenuTrigger asChild>
        <Button type="button" variant="outline" className="hidden xl:inline-flex">
          <Columns3 />
          {t("list.columns")}
        </Button>
      </DropdownMenuTrigger>
      <DropdownMenuContent align="end">
        {columns.map((column) => (
          <DropdownMenuCheckboxItem
            key={column.id}
            checked={isShown(column.id)}
            onCheckedChange={() => onToggle(column.id)}
            onSelect={(event) => event.preventDefault()}
          >
            {column.label}
          </DropdownMenuCheckboxItem>
        ))}
      </DropdownMenuContent>
    </DropdownMenu>
  );
}
