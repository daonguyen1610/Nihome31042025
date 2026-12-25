import type { ReactNode } from "react";
import { personOption, type PersonIdentity } from "@/lib/people";
import { SearchableSelect } from "@/components/ui/searchable-select";
import { ArrowDownAZ, ArrowUpAZ, Search } from "lucide-react";
import AdminExportButton from "@/components/admin/AdminExportButton";
import { ListPanel } from "@/components/admin/ListLayout";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import { groupNumber } from "@/lib/numberFormat";

type UserOption = PersonIdentity & { userId: number; userName: string };
type Translate = (key: string, params?: Record<string, string | number>) => string;

type MaterialRequestListToolbarProps = {
  search: string;
  statusValue: string;
  owner: string;
  requiredFrom: string;
  requiredTo: string;
  sortDirection: "asc" | "desc";
  users: UserOption[];
  total: number;
  page: number;
  pageSize: number;
  loading: boolean;
  exporting: boolean;
  t: Translate;
  onSearch: (value: string) => void;
  onStatus: (value: string) => void;
  onOwner: (value: string) => void;
  onRequiredFrom: (value: string) => void;
  onRequiredTo: (value: string) => void;
  onToggleSort: () => void;
  onPage: (value: number) => void;
  onExport: () => void;
  onClear: () => void;
  /** Held by the page: the list reloads after a change and would otherwise close the panel. */
  filtersOpen: boolean;
  onFiltersOpenChange: (open: boolean) => void;
  action?: ReactNode;
  children: ReactNode;
};

const STATUSES = [
  "Draft",
  "PendingSiteCheck",
  "ReturnedForRevision",
  "Submitted",
  "Approved",
  "Rejected",
  "PartiallyFulfilled",
  "Fulfilled",
  "Cancelled",
];

export default function MaterialRequestListToolbar({
  search,
  statusValue,
  owner,
  requiredFrom,
  requiredTo,
  sortDirection,
  users,
  total,
  page,
  pageSize,
  loading,
  exporting,
  t,
  onSearch,
  onStatus,
  onOwner,
  onRequiredFrom,
  onRequiredTo,
  onToggleSort,
  onPage,
  onExport,
  onClear,
  filtersOpen,
  onFiltersOpenChange,
  action,
  children,
}: MaterialRequestListToolbarProps) {
  const pages = Math.max(1, Math.ceil(total / pageSize));
  const filterCount = [statusValue !== "all", owner !== "all", requiredFrom, requiredTo].filter(
    Boolean,
  ).length;

  return (
    <div data-testid="material-request-list-toolbar">
      <ListPanel
        search={
          <div className="relative">
            <Search className="pointer-events-none absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-muted-foreground" />
            <Input
              aria-label={t("common.search")}
              value={search}
              onChange={(event) => onSearch(event.target.value)}
              placeholder={t("procurement.request.searchPlaceholder")}
              className="pl-9 max-md:min-h-11"
            />
          </div>
        }
        filterCount={filterCount}
        filtersOpen={filtersOpen}
        onFiltersOpenChange={onFiltersOpenChange}
        onClear={search || filterCount ? onClear : undefined}
        tools={
          <div className="flex flex-wrap justify-end gap-2">
            <Button
              type="button"
              variant="outline"
              onClick={onToggleSort}
              title={t("procurement.request.sort.requiredAt")}
              aria-label={t("procurement.request.sort.requiredAt")}
              className="gap-2"
            >
              {sortDirection === "asc" ? (
                <ArrowDownAZ className="h-4 w-4" />
              ) : (
                <ArrowUpAZ className="h-4 w-4" />
              )}
              <span>{t("procurement.field.requiredAt")}</span>
            </Button>
            <AdminExportButton onClick={onExport} disabled={loading || exporting || total === 0} />
            {action}
          </div>
        }
        filters={
          <>
            <div className="space-y-1.5">
              <Label htmlFor="request-status">{t("procurement.field.status")}</Label>
              <Select value={statusValue} onValueChange={onStatus}>
                <SelectTrigger id="request-status" aria-label={t("procurement.field.status")}>
                  <SelectValue />
                </SelectTrigger>
                <SelectContent>
                  <SelectItem value="all">{t("procurement.request.filter.allStatuses")}</SelectItem>
                  {STATUSES.map((status) => (
                    <SelectItem key={status} value={status}>
                      {t(`procurement.status.${status}`)}
                    </SelectItem>
                  ))}
                </SelectContent>
              </Select>
            </div>
            <div className="space-y-1.5">
              <Label htmlFor="request-owner">{t("procurement.field.procurementOwner")}</Label>
              <SearchableSelect
                id="request-owner"
                value={owner}
                onChange={onOwner}
                ariaLabel={t("procurement.field.procurementOwner")}
                options={[
                  { value: "all", label: t("procurement.request.filter.allOwners") },
                  ...users.map((user) => personOption(user, t)),
                ]}
              />
            </div>
            <div className="space-y-1.5">
              <Label htmlFor="request-required-from">
                {t("procurement.request.filter.requiredFrom")}
              </Label>
              <Input
                id="request-required-from"
                type="date"
                value={requiredFrom}
                onChange={(event) => onRequiredFrom(event.target.value)}
              />
            </div>
            <div className="space-y-1.5">
              <Label htmlFor="request-required-to">
                {t("procurement.request.filter.requiredTo")}
              </Label>
              <Input
                id="request-required-to"
                type="date"
                value={requiredTo}
                onChange={(event) => onRequiredTo(event.target.value)}
              />
            </div>
          </>
        }
        footer={
          <div className="flex flex-wrap items-center justify-between gap-3">
            <p className="text-sm text-muted-foreground">
              {t("procurement.request.total", { count: total })}
            </p>
            <div className="flex items-center gap-2">
              <Button
                type="button"
                variant="outline"
                size="sm"
                disabled={loading || page <= 1}
                onClick={() => onPage(page - 1)}
              >
                {t("common.prev")}
              </Button>
              <span className="text-sm">
                {groupNumber(page)} / {groupNumber(pages)}
              </span>
              <Button
                type="button"
                variant="outline"
                size="sm"
                disabled={loading || page >= pages}
                onClick={() => onPage(page + 1)}
              >
                {t("common.next")}
              </Button>
            </div>
          </div>
        }
      >
        {children}
      </ListPanel>
    </div>
  );
}
