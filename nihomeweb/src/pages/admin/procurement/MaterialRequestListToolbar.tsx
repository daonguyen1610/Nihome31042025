import { personOption, type PersonIdentity } from "@/lib/people";
import { SearchableSelect } from "@/components/ui/searchable-select";
import { ArrowDownAZ, ArrowUpAZ, Search } from "lucide-react";
import AdminExportButton from "@/components/admin/AdminExportButton";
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
}: MaterialRequestListToolbarProps) {
  const pages = Math.max(1, Math.ceil(total / pageSize));

  return (
    <section
      className="erp-surface space-y-3 rounded-xl border bg-card p-4"
      data-testid="material-request-list-toolbar"
    >
      <div className="grid items-end gap-3 md:grid-cols-2 xl:grid-cols-4">
        <div className="relative md:col-span-2">
          <Search className="pointer-events-none absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-muted-foreground" />
          <Input
            aria-label={t("common.search")}
            value={search}
            onChange={(event) => onSearch(event.target.value)}
            placeholder={t("procurement.request.searchPlaceholder")}
            className="h-11 pl-9"
          />
        </div>
        <Select value={statusValue} onValueChange={onStatus}>
          <SelectTrigger aria-label={t("procurement.field.status")} className="h-11">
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
        <SearchableSelect
          value={owner}
          onChange={onOwner}
          ariaLabel={t("procurement.field.procurementOwner")}
          options={[
            { value: "all", label: t("procurement.request.filter.allOwners") },
            ...users.map((user) => personOption(user, t)),
          ]}
        />
        <div className="space-y-1.5">
          <Label htmlFor="request-required-from" className="text-xs text-muted-foreground">
            {t("procurement.request.filter.requiredFrom")}
          </Label>
          <Input
            id="request-required-from"
            type="date"
            value={requiredFrom}
            onChange={(event) => onRequiredFrom(event.target.value)}
            title={t("procurement.request.filter.requiredFrom")}
            className="h-11"
          />
        </div>
        <div className="space-y-1.5">
          <Label htmlFor="request-required-to" className="text-xs text-muted-foreground">
            {t("procurement.request.filter.requiredTo")}
          </Label>
          <Input
            id="request-required-to"
            type="date"
            value={requiredTo}
            onChange={(event) => onRequiredTo(event.target.value)}
            title={t("procurement.request.filter.requiredTo")}
            className="h-11"
          />
        </div>
        <Button
          type="button"
          variant="outline"
          onClick={onToggleSort}
          title={t("procurement.request.sort.requiredAt")}
          aria-label={t("procurement.request.sort.requiredAt")}
          className="h-11 gap-2"
        >
          {sortDirection === "asc" ? (
            <ArrowDownAZ className="h-4 w-4" />
          ) : (
            <ArrowUpAZ className="h-4 w-4" />
          )}
          <span>{t("procurement.field.requiredAt")}</span>
        </Button>
        <AdminExportButton
          onClick={onExport}
          disabled={loading || exporting || total === 0}
          className="h-11"
        />
      </div>
      <div className="flex flex-wrap items-center justify-between gap-3 border-t pt-3">
        <p className="text-sm text-muted-foreground">
          {t("procurement.request.total", { count: total })}
        </p>
        <div className="flex items-center gap-2">
          <Button
            type="button"
            variant="outline"
            size="sm"
            className="h-11"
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
            className="h-11"
            disabled={loading || page >= pages}
            onClick={() => onPage(page + 1)}
          >
            {t("common.next")}
          </Button>
        </div>
      </div>
    </section>
  );
}
