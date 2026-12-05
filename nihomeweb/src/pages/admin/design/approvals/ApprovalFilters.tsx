import type { ReactNode } from "react";
import { Search } from "lucide-react";
import { useI18n } from "@/lib/i18n";
import { useState } from "react";
import { FieldScope } from "@/components/ui/field-scope";
import { Label } from "@/components/ui/label";
import { Input } from "@/components/ui/input";
import { ListPanel } from "@/components/admin/ListLayout";
import { SearchableSelect } from "@/components/ui/searchable-select";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import type { DesignApprovalInboxSummary } from "@/services/adminApi";
import type { BaseApprovalFilters } from "./filters";

export function ApprovalFilters({
  idPrefix,
  searchPlaceholder,
  filters,
  onChange,
  dossiers,
  hasActiveFilters,
  onReset,
  extraFilterCount = 0,
  footer,
  children,
  results,
}: {
  idPrefix: string;
  searchPlaceholder: string;
  filters: BaseApprovalFilters;
  onChange: (next: Partial<BaseApprovalFilters>) => void;
  dossiers: DesignApprovalInboxSummary["dossiers"];
  hasActiveFilters: boolean;
  onReset: () => void;
  /** Filters the list adds on top of the shared ones. */
  extraFilterCount?: number;
  footer?: ReactNode;
  /** The extra filter fields. */
  children?: ReactNode;
  /** The records, or their loading and empty states. */
  results: ReactNode;
}) {
  const { t } = useI18n();
  const [open, setOpen] = useState(false);
  const filterCount =
    (filters.designProjectId != null ? 1 : 0) + (filters.newestFirst ? 1 : 0) + extraFilterCount;
  return (
    <ListPanel
      search={
        <div className="relative">
          <Search
            className="pointer-events-none absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-muted-foreground"
            aria-hidden
          />
          <Input
            id={`${idPrefix}-search`}
            aria-label={t("designApprovals.filter.search")}
            type="search"
            className="pl-9"
            value={filters.search}
            onChange={(event) => onChange({ search: event.target.value })}
            placeholder={searchPlaceholder}
          />
        </div>
      }
      filterCount={filterCount}
      filtersOpen={open}
      onFiltersOpenChange={setOpen}
      onClear={hasActiveFilters ? onReset : undefined}
      filters={
        <>
          <FieldScope>
            <Label>{t("designApprovals.filter.dossier")}</Label>
            <SearchableSelect
              ariaLabel={t("designApprovals.filter.dossier")}
              className="mt-1"
              value={filters.designProjectId != null ? String(filters.designProjectId) : ""}
              onChange={(value) => onChange({ designProjectId: value ? Number(value) : null })}
              options={[
                { value: "", label: t("designApprovals.filter.allDossiers") },
                ...dossiers.map((dossier) => ({
                  value: String(dossier.id),
                  label: dossier.name,
                  hint: dossier.projectCode,
                  keywords: dossier.projectCode,
                })),
              ]}
              placeholder={t("designApprovals.filter.allDossiers")}
            />
          </FieldScope>
          <FieldScope>
            <Label htmlFor={`${idPrefix}-sort`}>{t("designApprovals.filter.sort")}</Label>
            <Select
              value={filters.newestFirst ? "newest" : "oldest"}
              onValueChange={(value) => onChange({ newestFirst: value === "newest" })}
            >
              <SelectTrigger id={`${idPrefix}-sort`} className="mt-1">
                <SelectValue />
              </SelectTrigger>
              <SelectContent>
                <SelectItem value="oldest">{t("designApprovals.sort.oldest")}</SelectItem>
                <SelectItem value="newest">{t("designApprovals.sort.newest")}</SelectItem>
              </SelectContent>
            </Select>
          </FieldScope>
          {children}
        </>
      }
      footer={footer}
    >
      {results}
    </ListPanel>
  );
}
