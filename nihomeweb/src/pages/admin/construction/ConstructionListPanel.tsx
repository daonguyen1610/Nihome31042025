import { type ReactNode, startTransition, useId, useState } from "react";
import { Search } from "lucide-react";
import { ListPanel } from "@/components/admin/ListLayout";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import { useI18n } from "@/lib/i18n";
import { cn } from "@/lib/utils";

import { ConstructionProjectFilter } from "./ConstructionProjectFilter";

import {
  emptyConstructionListFilters,
  type ConstructionListFilters,
} from "./useConstructionProjectPage";

/** The search box of a record list, with the project picker beside it on the portfolio pages. */
export function ConstructionSearch({
  value,
  onChange,
  onProjectChange,
  label,
  testId,
}: {
  value: string;
  onChange: (next: string) => void;
  onProjectChange?: () => void;
  label: string;
  testId?: string;
}) {
  return (
    <div className="flex flex-wrap items-center gap-2">
      <div className="relative min-w-0 flex-1 basis-48">
        <Search
          aria-hidden
          className="pointer-events-none absolute left-2.5 top-1/2 size-4 -translate-y-1/2 text-muted-foreground"
        />
        <Input
          type="search"
          className="pl-8 max-md:min-h-11"
          aria-label={label}
          placeholder={label}
          value={value}
          onChange={(event) => onChange(event.target.value)}
          data-testid={testId}
        />
      </div>
      <ConstructionProjectFilter compact onChange={onProjectChange} />
    </div>
  );
}

export function ConstructionListPanel({
  filters,
  onChange,
  statuses,
  statusPrefix,
  statusLabel,
  resourceTypes,
  projectFilter,
  clearProject,
  tools,
  footer,
  children,
}: {
  filters: ConstructionListFilters;
  onChange: (next: ConstructionListFilters) => void;
  statuses: readonly string[];
  statusPrefix: string;
  statusLabel?: (status: string) => string;
  resourceTypes?: readonly string[];
  projectFilter?: ReactNode;
  clearProject?: () => void;
  tools?: ReactNode;
  footer?: ReactNode;
  children: ReactNode;
}) {
  const { t } = useI18n();
  const [filtersOpen, setFiltersOpen] = useState(false);
  const filterCount =
    Number(Boolean(filters.status)) +
    Number(Boolean(filters.resourceType)) +
    Number(Boolean(clearProject));

  return (
    <ListPanel
      searchClassName={projectFilter ? "basis-full sm:basis-96 sm:max-w-2xl" : undefined}
      search={
        <div
          className={cn(
            "grid gap-2",
            projectFilter && "grid-cols-1 items-center sm:grid-cols-[2fr_3fr]",
          )}
        >
          <div className="relative">
            <Search
              aria-hidden
              className="pointer-events-none absolute left-2.5 top-1/2 h-4 w-4 -translate-y-1/2 text-muted-foreground"
            />
            <Input
              type="search"
              className="pl-8 max-md:min-h-11"
              aria-label={t("common.search")}
              placeholder={t("common.search")}
              value={filters.search}
              onChange={(event) => onChange({ ...filters, search: event.target.value })}
            />
          </div>
          {projectFilter}
        </div>
      }
      filterCount={filterCount}
      filtersOpen={filtersOpen}
      onFiltersOpenChange={setFiltersOpen}
      onClear={
        filters.search || filterCount
          ? () => {
              // Keep the URL and local filters in the same router transition.
              startTransition(() => {
                onChange(emptyConstructionListFilters);
                clearProject?.();
              });
            }
          : undefined
      }
      filters={
        <>
          <FilterField
            label={t("common.status")}
            value={filters.status}
            options={statuses.map((status) => ({
              key: status,
              text: statusLabel?.(status) ?? t(`${statusPrefix}.${status}`),
            }))}
            onChange={(status) => onChange({ ...filters, status })}
          />
          {resourceTypes && (
            <FilterField
              label={t("construction.resource.type")}
              value={filters.resourceType}
              options={resourceTypes.map((type) => ({
                key: type,
                text: t(`construction.resource.type.${type}`),
              }))}
              onChange={(resourceType) => onChange({ ...filters, resourceType })}
            />
          )}
        </>
      }
      footer={footer}
      tools={tools}
    >
      {children}
    </ListPanel>
  );
}

function FilterField({
  label,
  value,
  options,
  onChange,
}: {
  label: string;
  value: string;
  options: { key: string; text: string }[];
  onChange: (value: string) => void;
}) {
  const { t } = useI18n();
  const fieldId = useId();

  return (
    <div className="min-w-0 space-y-1.5">
      <Label htmlFor={fieldId}>{label}</Label>
      <Select value={value || "all"} onValueChange={(next) => onChange(next === "all" ? "" : next)}>
        <SelectTrigger id={fieldId}>
          <SelectValue />
        </SelectTrigger>
        <SelectContent>
          <SelectItem value="all">{t("common.all")}</SelectItem>
          {options.map(({ key, text }) => (
            <SelectItem key={key} value={key}>
              {text}
            </SelectItem>
          ))}
        </SelectContent>
      </Select>
    </div>
  );
}
