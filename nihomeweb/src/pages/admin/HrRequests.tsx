import { useCallback, useEffect, useState } from "react";
import { Link, useSearchParams } from "react-router-dom";
import { Plus, Search } from "lucide-react";
import AdminLayout from "@/components/layout/AdminLayout";
import { ListPanel, ListTabs, PageHeader, statusTabs } from "@/components/admin/ListLayout";
import { ListPagination } from "@/components/admin/ListPagination";
import { PageEmpty, PageError, PageLoading, PageNoMatches } from "@/components/PageState";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import {
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableHeader,
  TableRow,
} from "@/components/ui/table";
import { useDebouncedValue } from "@/hooks/useDebouncedValue";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import { extractApiError } from "@/lib/apiError";
import { todayIsoDate } from "@/lib/displaySettings";
import { useI18n } from "@/lib/i18n";
import { lastPageForTotal } from "@/lib/pagination";
import { cn } from "@/lib/utils";
import {
  HR_REQUEST_STATUSES,
  HR_REQUEST_TYPES,
  hrRequestsApi,
  type HrRequestDetail,
  type HrRequestList,
  type HrRequestSummary,
} from "@/services/admin/hrRequestsApi";
import { HrRequestDetailDialog } from "./hr-requests/HrRequestDetailDialog";
import { HrRequestForm } from "./hr-requests/HrRequestForm";
import { LeaveCalendar } from "./hr-requests/LeaveCalendar";
import { HR_STATUS_TONE, hrSummary } from "./hr-requests/hrRequestText";

const PAGE_SIZE = 20;
const ALL = "all";
const MAX_SEARCH_LENGTH = 200;
const MAX_PAGE = Math.floor(2_147_483_647 / PAGE_SIZE) + 1;

/** Internal HR requests (PH-14): leave, resignation and recruitment. */
const HrRequests = () => {
  const { t, lang } = useI18n();
  const [params, setParams] = useSearchParams();
  const calendarView = params.get("view") === "calendar";
  const [month, setMonth] = useState(todayIsoDate);
  const openId = Number(params.get("id")) || null;
  const searchInput = (params.get("search") ?? "").slice(0, MAX_SEARCH_LENGTH);
  const settledSearch = useDebouncedValue(searchInput);
  const type = HR_REQUEST_TYPES.find((option) => option === params.get("type"));
  const status = HR_REQUEST_STATUSES.find((option) => option === params.get("status")) ?? "";
  const requestedPage = Number(params.get("page"));
  const page =
    Number.isInteger(requestedPage) && requestedPage > 0 ? Math.min(requestedPage, MAX_PAGE) : 1;
  const [list, setList] = useState<HrRequestList | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [loadedKey, setLoadedKey] = useState<string | null>(null);
  const [filtersOpen, setFiltersOpen] = useState(false);
  const [form, setForm] = useState<{ returned: HrRequestDetail | null } | null>(null);

  const [revision, setRevision] = useState(0);
  const load = useCallback(() => setRevision((current) => current + 1), []);

  const updateParams = (values: Record<string, string>, replace = false) =>
    setParams(
      (current) => {
        const next = new URLSearchParams(current);
        for (const [key, value] of Object.entries(values)) {
          if (value) next.set(key, value);
          else next.delete(key);
        }
        return next;
      },
      { replace },
    );

  const clearFilters = () => updateParams({ search: "", type: "", status: "", page: "" });
  const hasFilters = Boolean(searchInput.trim() || type || status);
  const waitingForSearch = searchInput !== settledSearch;
  const requestKey = JSON.stringify([type, status, searchInput, page, revision]);
  const busy = loadedKey !== requestKey || waitingForSearch;

  useEffect(() => {
    if (waitingForSearch) return;
    const controller = new AbortController();
    hrRequestsApi
      .list(
        {
          type,
          status: status || undefined,
          search: settledSearch.trim() || undefined,
          skip: (page - 1) * PAGE_SIZE,
          take: PAGE_SIZE,
        },
        controller.signal,
      )
      .then(({ data }) => {
        if (controller.signal.aborted) return;
        setList(data);
        setError(null);
      })
      .catch((err) => {
        if (!controller.signal.aborted)
          setError(extractApiError(err, t("hrRequests.loadError"), t));
      })
      .finally(() => {
        if (!controller.signal.aborted) setLoadedKey(requestKey);
      });
    return () => controller.abort();
  }, [type, status, page, requestKey, settledSearch, waitingForSearch, t]);

  const open = (id: number | null) => updateParams({ id: id === null ? "" : String(id) }, true);

  const statusBadge = (item: HrRequestSummary) => (
    <Badge variant="outline" className={HR_STATUS_TONE[item.status]}>
      {t(`hrRequests.status.${item.status}`)}
    </Badge>
  );
  const needsPageClamp = Boolean(list && page > lastPageForTotal(list.total, PAGE_SIZE));

  return (
    <AdminLayout>
      <div className="space-y-4">
        <PageHeader
          title={t("hrRequests.title")}
          count={calendarView ? undefined : list?.total}
          description={t("hrRequests.description")}
          actions={
            list?.creatableTypes.length ? (
              <Button onClick={() => setForm({ returned: null })}>
                <Plus className="mr-2 h-4 w-4" aria-hidden="true" />
                {t("hrRequests.create")}
              </Button>
            ) : undefined
          }
        />
        <nav className="flex gap-1 border-b" aria-label={t("hrRequests.title")}>
          {(["list", "calendar"] as const).map((view) => {
            const search = new URLSearchParams(params);
            search.set("view", view);
            search.delete("id");
            const active = (view === "calendar") === calendarView;
            return (
              <Link
                key={view}
                to={{ search: search.toString() }}
                aria-current={active ? "page" : undefined}
                className={cn(
                  "border-b-2 px-3 py-2.5 text-sm font-medium focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-inset focus-visible:ring-ring pointer-coarse:min-h-11",
                  active
                    ? "border-primary text-primary"
                    : "border-transparent text-muted-foreground hover:text-foreground",
                )}
              >
                {t(view === "calendar" ? "hrRequests.calendar.title" : "hrRequests.view.list")}
              </Link>
            );
          })}
        </nav>
        {calendarView ? (
          <LeaveCalendar
            month={month}
            onMonthChange={setMonth}
            revision={revision}
            requestLink={(id) => {
              const search = new URLSearchParams(params);
              search.set("id", String(id));
              return `?${search}`;
            }}
          />
        ) : (
          <>
            <ListPanel
              views={
                <ListTabs
                  label={t("hrRequests.filter.status")}
                  tabs={statusTabs(
                    t("common.all"),
                    HR_REQUEST_STATUSES,
                    list?.statusCounts ?? null,
                    status,
                    (value) => t(`hrRequests.status.${value}`),
                  )}
                  value={status}
                  onChange={(next) => {
                    if (next !== status) updateParams({ status: next, page: "" });
                  }}
                />
              }
              search={
                <div className="relative">
                  <Search
                    className="pointer-events-none absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-muted-foreground"
                    aria-hidden="true"
                  />
                  <Input
                    type="search"
                    aria-label={t("hrRequests.search")}
                    placeholder={t("hrRequests.search")}
                    value={searchInput}
                    maxLength={MAX_SEARCH_LENGTH}
                    onChange={(event) =>
                      updateParams({ search: event.target.value, page: "" }, waitingForSearch)
                    }
                    className="h-9 bg-card pl-9"
                  />
                </div>
              }
              filtersOpen={filtersOpen}
              onFiltersOpenChange={setFiltersOpen}
              filterCount={type ? 1 : 0}
              onClear={
                hasFilters && (busy || Boolean(error) || Boolean(list?.items.length))
                  ? clearFilters
                  : undefined
              }
              filters={
                <Select
                  value={type ?? ALL}
                  onValueChange={(next) =>
                    updateParams({ type: next === ALL ? "" : next, page: "" })
                  }
                >
                  <SelectTrigger className="bg-card" aria-label={t("hrRequests.filter.type")}>
                    <SelectValue />
                  </SelectTrigger>
                  <SelectContent>
                    <SelectItem value={ALL}>{t("hrRequests.filter.type.all")}</SelectItem>
                    {HR_REQUEST_TYPES.map((option) => (
                      <SelectItem key={option} value={option}>
                        {t(`hrRequests.type.${option}`)}
                      </SelectItem>
                    ))}
                  </SelectContent>
                </Select>
              }
              footer={
                list && (
                  <ListPagination
                    page={page}
                    pageSize={PAGE_SIZE}
                    total={list.total}
                    disabled={busy || Boolean(error)}
                    onPageChange={(next) =>
                      updateParams({ page: next === 1 ? "" : String(next) }, needsPageClamp)
                    }
                  />
                )
              }
            >
              {busy && list && (
                <span className="sr-only" role="status">
                  {t("common.loading")}
                </span>
              )}
              {/* Rows of the previous page stay visible while the next loads, but cannot be opened. */}
              <div aria-busy={busy} className={busy ? "pointer-events-none opacity-60" : undefined}>
                {error && !busy && <PageError message={error} onRetry={load} />}
                {busy && !list?.items.length && <PageLoading />}
                {!busy && !error && !needsPageClamp && list?.items.length === 0 && (
                  <div className="p-3">
                    {hasFilters ? (
                      <PageNoMatches onClear={clearFilters} />
                    ) : (
                      <PageEmpty message={t("hrRequests.empty")} />
                    )}
                  </div>
                )}
                {(busy || !error) && Boolean(list?.items.length) && (
                  <>
                    <div className="hidden sm:block">
                      <Table className="min-w-[40rem]">
                        <TableHeader className="bg-workspace/65">
                          <TableRow>
                            {[
                              "hrRequests.column.code",
                              "hrRequests.filter.type",
                              "hrRequests.column.requester",
                              "hrRequests.column.summary",
                              "hrRequests.column.waiting",
                              "hrRequests.filter.status",
                            ].map((key) => (
                              <TableHead key={key} scope="col">
                                {t(key)}
                              </TableHead>
                            ))}
                          </TableRow>
                        </TableHeader>
                        <TableBody>
                          {list?.items.map((item) => (
                            <TableRow key={item.id}>
                              <TableCell>
                                <Button
                                  variant="outline"
                                  size="sm"
                                  className="whitespace-nowrap font-mono"
                                  onClick={() => open(item.id)}
                                >
                                  {item.code}
                                </Button>
                              </TableCell>
                              <TableCell>{t(`hrRequests.type.${item.type}`)}</TableCell>
                              <TableCell className="break-words">{item.requesterName}</TableCell>
                              <TableCell className="max-w-64 break-words">
                                {hrSummary(item, lang, t)}
                              </TableCell>
                              <TableCell className="break-words">
                                {item.currentApproverName ?? "—"}
                              </TableCell>
                              <TableCell>{statusBadge(item)}</TableCell>
                            </TableRow>
                          ))}
                        </TableBody>
                      </Table>
                    </div>
                    <ul className="divide-y sm:hidden">
                      {list?.items.map((item) => (
                        <li key={item.id}>
                          <button
                            type="button"
                            onClick={() => open(item.id)}
                            className="flex w-full flex-col gap-1.5 px-4 py-3 text-left text-sm transition-colors hover:bg-muted/50 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-inset focus-visible:ring-ring"
                          >
                            <span className="flex w-full flex-wrap items-center justify-between gap-2">
                              <span className="rounded-md bg-workspace px-2 py-0.5 font-mono text-xs font-medium">
                                {item.code}
                              </span>
                              {statusBadge(item)}
                            </span>
                            <span className="break-words font-medium">
                              {t(`hrRequests.type.${item.type}`)} · {item.requesterName}
                            </span>
                            <span className="break-words text-muted-foreground">
                              {hrSummary(item, lang, t)}
                            </span>
                            {item.currentApproverName && (
                              <span className="break-words text-muted-foreground">
                                {t("hrRequests.waitingShort", { name: item.currentApproverName })}
                              </span>
                            )}
                          </button>
                        </li>
                      ))}
                    </ul>
                  </>
                )}
              </div>
            </ListPanel>
          </>
        )}
      </div>
      {openId && (
        <HrRequestDetailDialog
          id={openId}
          onClose={() => open(null)}
          onChanged={load}
          onResubmit={(returned) => {
            open(null);
            setForm({ returned });
          }}
        />
      )}
      {form && list && (
        <HrRequestForm
          types={list.creatableTypes}
          returned={form.returned}
          onClose={() => setForm(null)}
          onSaved={(saved) => {
            setForm(null);
            load();
            open(saved.id);
          }}
        />
      )}
    </AdminLayout>
  );
};

export default HrRequests;
