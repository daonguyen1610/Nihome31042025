import { useRequestGuard } from "@/hooks/useRequestGuard";
import { FieldScope, FieldControl } from "@/components/ui/field-scope";
import { useDebouncedValue } from "@/hooks/useDebouncedValue";
import { useConfirm } from "@/components/ui/confirmation";
import { useCallback, useEffect, useMemo, useState } from "react";
import {
  ChevronLeft,
  ChevronRight,
  Eraser,
  Eye,
  Loader2,
  RefreshCw,
  Save,
  Search,
  Trash2,
} from "lucide-react";
import AdminLayout from "@/components/layout/AdminLayout";
import { useI18n } from "@/lib/i18n";
import { useToast } from "@/hooks/use-toast";
import { usePermissions } from "@/hooks/usePermissions";
import { useBulkSelection } from "@/hooks/useBulkSelection";
import { BulkActionBar } from "@/components/admin/BulkActionBar";
import { Button } from "@/components/ui/button";
import { Checkbox } from "@/components/ui/checkbox";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import { Sheet, SheetContent, SheetHeader, SheetTitle } from "@/components/ui/sheet";
import { adminApi, type AuditLogItem, type AuditLogPage } from "@/services/adminApi";
import { cn } from "@/lib/utils";
import { useUiError } from "@/hooks/useUiError";
import { ListPanel, ListTabs, PageHeader } from "@/components/admin/ListLayout";
import { ListSkeleton, PageEmpty, PageError, PageNoMatches } from "@/components/PageState";
import { statusToneClass, type StatusTone } from "@/pages/admin/construction/constructionStatus";
import { formatDateTime as formatDateTimeInZone } from "@/lib/displaySettings";
import { groupNumber } from "@/lib/numberFormat";
import { InfoTip } from "@/components/ui/info-tip";

type RetentionUnit = "minutes" | "hours" | "days";

const DEFAULT_PAGE_SIZE = 25;

const splitRetention = (totalMinutes: number): { value: number; unit: RetentionUnit } => {
  if (totalMinutes <= 0) return { value: 0, unit: "days" };
  if (totalMinutes % 1440 === 0) return { value: totalMinutes / 1440, unit: "days" };
  if (totalMinutes % 60 === 0) return { value: totalMinutes / 60, unit: "hours" };
  return { value: totalMinutes, unit: "minutes" };
};

const toMinutes = (value: number, unit: RetentionUnit): number => {
  const v = Math.max(0, Math.floor(value));
  if (unit === "days") return v * 1440;
  if (unit === "hours") return v * 60;
  return v;
};

const formatDate = (iso: string) => {
  try {
    return formatDateTimeInZone(iso);
  } catch {
    return iso;
  }
};

/** Problems first after "All": failures and refusals are what someone opens this page for. */
const STATUS_VIEWS = ["", "failure", "denied", "success"] as const;
type StatusView = (typeof STATUS_VIEWS)[number];

const STATUS_TONE: Record<string, StatusTone> = {
  success: "success",
  failure: "danger",
  denied: "warning",
};

const StatusPill = ({ status }: { status: string }) => {
  const { t } = useI18n();
  const known = status in STATUS_TONE;
  return (
    <span className={statusToneClass(STATUS_TONE[status] ?? "muted")}>
      {known ? t(`log.status.${status}`) : status}
    </span>
  );
};

const prettyJson = (raw: string | null) => {
  if (!raw) return null;
  try {
    return JSON.stringify(JSON.parse(raw), null, 2);
  } catch {
    return raw;
  }
};

const Field = ({ label, value, mono }: { label: string; value: string; mono?: boolean }) => (
  <div>
    <div className="mb-0.5 text-xs font-medium text-muted-foreground">{label}</div>
    <div className={mono ? "break-all font-mono text-xs" : "text-xs"}>{value}</div>
  </div>
);

const FilterField = ({ label, children }: { label: string; children: React.ReactNode }) => (
  <FieldScope className="space-y-1.5">
    <Label className="text-xs">{label}</Label>
    {children}
  </FieldScope>
);

const DetailDrawer = ({ item, onClose }: { item: AuditLogItem | null; onClose: () => void }) => {
  const { t } = useI18n();
  if (!item) return null;
  const sections: { label: string; value: string | null }[] = [
    { label: t("log.detail.oldValue"), value: prettyJson(item.oldValueJson) },
    { label: t("log.detail.newValue"), value: prettyJson(item.newValueJson) },
    { label: t("log.detail.metadata"), value: prettyJson(item.metadataJson) },
  ];
  return (
    <Sheet open={item !== null} onOpenChange={(o) => (!o ? onClose() : null)}>
      <SheetContent side="right" className="w-full overflow-y-auto sm:max-w-2xl">
        <SheetHeader>
          <SheetTitle>{t("log.detail.title")}</SheetTitle>
          <p className="mt-1 font-mono text-xs text-muted-foreground">{item.auditId}</p>
        </SheetHeader>

        <div className="mt-5 grid grid-cols-2 gap-3 text-xs">
          <Field label={t("log.createdOn")} value={formatDate(item.createdAt)} />
          <Field label={t("log.action")} value={item.action} mono />
          <div>
            <div className="mb-0.5 text-xs font-medium text-muted-foreground">
              {t("log.detail.status")}
            </div>
            <StatusPill status={item.status} />
          </div>
          <Field label={t("log.detail.failureReason")} value={item.failureReason ?? "—"} />
          <Field label={t("log.detail.resourceType")} value={item.resourceType} />
          <Field label={t("log.detail.resourceId")} value={item.resourceId ?? "—"} mono />
          <Field label={t("log.actor")} value={item.actorPhone ?? "—"} />
          <Field label={t("log.detail.actorRole")} value={item.actorRole ?? "—"} />
          <Field label={t("log.detail.actorType")} value={item.actorType} />
          <Field label={t("log.detail.channel")} value={item.channel} />
          <Field label={t("log.detail.sourceSystem")} value={item.sourceSystem} />
          <Field label={t("log.detail.targetSystem")} value={item.targetSystem ?? "—"} />
          <Field label={t("log.ip")} value={item.ipAddress ?? "—"} mono />
          <Field label={t("log.detail.requestId")} value={item.requestId ?? "—"} mono />
          <Field label={t("log.detail.correlationId")} value={item.correlationId ?? "—"} mono />
          <Field label={t("log.detail.userAgent")} value={item.userAgent ?? "—"} />
        </div>

        <div className="mt-5">
          <div className="mb-1 text-xs font-medium text-muted-foreground">{t("log.message")}</div>
          <div className="rounded-lg border bg-card p-3 text-sm">{item.message}</div>
        </div>

        {sections.map((s) =>
          s.value ? (
            <div className="mt-4" key={s.label}>
              <div className="mb-1 text-xs font-medium text-muted-foreground">{s.label}</div>
              <pre className="overflow-x-auto rounded-lg border bg-card p-3 font-mono text-xs">
                {s.value}
              </pre>
            </div>
          ) : null,
        )}
      </SheetContent>
    </Sheet>
  );
};

const ActivityLog = () => {
  const confirmAction = useConfirm();
  const { t } = useI18n();
  const { toast } = useToast();
  const uiError = useUiError();
  const { has: hasPermission } = usePermissions();
  const canManageAudit = hasPermission("system.audit.manage");

  const [from, setFrom] = useState("");
  const [to, setTo] = useState("");
  const [ip, setIp] = useState("");
  const [actorPhone, setActorPhone] = useState("");
  const [actionFilter, setActionFilter] = useState("");
  const [statusFilter, setStatusFilter] = useState("");
  const [resourceType, setResourceType] = useState("");
  const [correlationId, setCorrelationId] = useState("");
  const [search, setSearch] = useState("");
  const settledSearch = useDebouncedValue(search);
  const [page, setPage] = useState(1);
  const [pageSize, setPageSize] = useState(DEFAULT_PAGE_SIZE);

  const [data, setData] = useState<AuditLogPage | null>(null);
  const [loading, setLoading] = useState(false);
  const [loadError, setLoadError] = useState<string | null>(null);
  const [filtersOpen, setFiltersOpen] = useState(false);
  const [clearBefore, setClearBefore] = useState("");
  const [selected, setSelected] = useState<AuditLogItem | null>(null);

  const [retentionMinutes, setRetentionMinutes] = useState<number>(43200);
  const [retentionValue, setRetentionValue] = useState<number>(30);
  const [retentionUnit, setRetentionUnit] = useState<RetentionUnit>("days");
  const [savingConfig, setSavingConfig] = useState(false);

  const startListRequest = useRequestGuard();
  const fetchLogs = useCallback(async () => {
    const isCurrent = startListRequest();
    setLoading(true);
    setLoadError(null);
    try {
      const res = await adminApi.listAuditLogs({
        page,
        pageSize,
        from: from || undefined,
        to: to || undefined,
        action: actionFilter || undefined,
        actorPhone: actorPhone || undefined,
        ip: ip || undefined,
        status: statusFilter || undefined,
        resourceType: resourceType || undefined,
        correlationId: correlationId || undefined,
        search: settledSearch.trim() || undefined,
      });
      if (!isCurrent()) return;
      setData(res.data);
    } catch (error) {
      if (!isCurrent()) return;
      setLoadError(uiError(error));
    } finally {
      if (isCurrent()) setLoading(false);
    }
  }, [
    page,
    pageSize,
    from,
    to,
    actionFilter,
    actorPhone,
    ip,
    statusFilter,
    resourceType,
    correlationId,
    settledSearch,
    uiError,
    startListRequest,
  ]);

  const fetchConfig = useCallback(async () => {
    try {
      const res = await adminApi.getAuditConfig();
      setRetentionMinutes(res.data.retentionMinutes);
      const { value, unit } = splitRetention(res.data.retentionMinutes);
      setRetentionValue(value);
      setRetentionUnit(unit);
    } catch {
      /* silent */
    }
  }, []);

  useEffect(() => {
    fetchLogs();
  }, [fetchLogs]);
  useEffect(() => {
    fetchConfig();
  }, [fetchConfig]);

  const items: AuditLogItem[] = data?.items ?? [];
  const total = data?.total ?? 0;
  const actions = data?.actions ?? [];
  const totalPages = Math.max(1, Math.ceil(total / pageSize));
  const showingFrom = total === 0 ? 0 : (page - 1) * pageSize + 1;
  const showingTo = Math.min(page * pageSize, total);

  const onRefresh = () => (page !== 1 ? setPage(1) : fetchLogs());
  const onResetFilters = () => {
    setFrom("");
    setTo("");
    setIp("");
    setActorPhone("");
    setActionFilter("");
    setStatusFilter("");
    setResourceType("");
    setCorrelationId("");
    setSearch("");
    setPage(1);
  };

  const onDeleteOne = async (id: number) => {
    if (!canManageAudit) return;
    if (!(await confirmAction(t("form.confirmDelete")))) return;
    try {
      await adminApi.deleteAuditLog(id);
      toast({ title: t("form.deleted") });
      fetchLogs();
    } catch {
      toast({ title: t("form.error"), variant: "destructive" });
    }
  };

  const visibleIds = useMemo(() => (data?.items ?? []).map((l) => l.id), [data]);
  const {
    selectedIds,
    bulkDeleting,
    allVisibleSelected,
    someVisibleSelected,
    toggleAllVisible,
    toggleOne,
    clearSelection,
    handleBulkDelete,
  } = useBulkSelection<number>({
    visibleIds,
    deleteOne: (id) => adminApi.deleteAuditLog(id),
    onAfter: async () => {
      await fetchLogs();
    },
  });
  useEffect(() => {
    clearSelection();
  }, [
    page,
    pageSize,
    from,
    to,
    actionFilter,
    actorPhone,
    ip,
    statusFilter,
    resourceType,
    correlationId,
    settledSearch,
    clearSelection,
  ]);

  const onClearBefore = async () => {
    if (!canManageAudit || !clearBefore) return;
    if (!(await confirmAction(t("log.confirmClearBefore")))) return;
    try {
      const res = await adminApi.deleteAuditLogRange({ before: clearBefore });
      toast({ title: `${t("form.deleted")} (${groupNumber(res.data.deleted)})` });
      fetchLogs();
    } catch {
      toast({ title: t("form.error"), variant: "destructive" });
    }
  };

  const onSaveConfig = async () => {
    if (!canManageAudit) return;
    const minutes = toMinutes(retentionValue, retentionUnit);
    setSavingConfig(true);
    try {
      const res = await adminApi.updateAuditConfig({ retentionMinutes: minutes });
      setRetentionMinutes(res.data.retentionMinutes);
      toast({ title: t("form.saved") });
    } catch {
      toast({ title: t("form.error"), variant: "destructive" });
    } finally {
      setSavingConfig(false);
    }
  };

  const retentionLabel = useMemo(() => {
    if (retentionMinutes <= 0) return t("log.retentionForever");
    const { value, unit } = splitRetention(retentionMinutes);
    return `${value} ${t(`log.unit.${unit}`)}`;
  }, [retentionMinutes, t]);

  const filterCount = [from, to, actionFilter, actorPhone, ip, resourceType, correlationId].filter(
    Boolean,
  ).length;
  const narrowed = filterCount > 0 || search.trim() !== "" || statusFilter !== "";
  const colSpan = canManageAudit ? 7 : 6;

  const actorCell = (l: AuditLogItem) =>
    l.actorPhone ? (
      <>
        <span className="font-medium">{l.actorPhone}</span>
        {l.actorRole && <span className="text-muted-foreground"> · {l.actorRole}</span>}
      </>
    ) : (
      <span className="text-muted-foreground">{l.actorType}</span>
    );

  const textFilter = (label: string, value: string, set: (v: string) => void, hint?: string) => (
    <FilterField label={label}>
      <Input
        value={value}
        onChange={(e) => {
          set(e.target.value);
          setPage(1);
        }}
        placeholder={hint}
      />
    </FilterField>
  );

  return (
    <AdminLayout>
      <div className="space-y-5">
        <PageHeader
          title={t("log.title")}
          count={data ? total : undefined}
          description={`${t("log.intro")} ${t("log.currentRetention")}: ${retentionLabel}.`}
          actions={
            <Button variant="outline" onClick={onRefresh} disabled={loading}>
              {loading ? (
                <Loader2 className="mr-1.5 h-4 w-4 animate-spin" />
              ) : (
                <RefreshCw className="mr-1.5 h-4 w-4" />
              )}
              {t("common.refresh")}
            </Button>
          }
        />

        <ListTabs<StatusView>
          label={t("log.detail.status")}
          value={statusFilter as StatusView}
          onChange={(next) => {
            setStatusFilter(next);
            setPage(1);
          }}
          tabs={STATUS_VIEWS.map((status) => ({
            value: status,
            label: status ? t(`log.status.${status}`) : t("common.all"),
          }))}
        />

        {canManageAudit && (
          <BulkActionBar
            selectedCount={selectedIds.size}
            bulkDeleting={bulkDeleting}
            onClear={clearSelection}
            onBulkDelete={() => void handleBulkDelete()}
          />
        )}

        <div data-testid="audit-log-filter-card">
          <ListPanel
            search={
              <div className="relative">
                <Search className="pointer-events-none absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-muted-foreground" />
                <Input
                  aria-label={t("log.search")}
                  value={search}
                  onChange={(e) => {
                    setSearch(e.target.value);
                    setPage(1);
                  }}
                  className="pl-9"
                  placeholder={t("log.searchPlaceholder")}
                />
              </div>
            }
            filterCount={filterCount}
            filtersOpen={filtersOpen}
            onFiltersOpenChange={setFiltersOpen}
            onClear={narrowed ? onResetFilters : undefined}
            filters={
              <>
                <FilterField label={t("log.from")}>
                  <Input
                    type="date"
                    value={from}
                    onChange={(e) => {
                      setFrom(e.target.value);
                      setPage(1);
                    }}
                  />
                </FilterField>
                <FilterField label={t("log.to")}>
                  <Input
                    type="date"
                    value={to}
                    onChange={(e) => {
                      setTo(e.target.value);
                      setPage(1);
                    }}
                  />
                </FilterField>
                <FilterField label={t("log.action")}>
                  <Select
                    value={actionFilter || "__all__"}
                    onValueChange={(value) => {
                      setActionFilter(value === "__all__" ? "" : value);
                      setPage(1);
                    }}
                  >
                    <FieldControl>
                      <SelectTrigger>
                        <SelectValue />
                      </SelectTrigger>
                    </FieldControl>
                    <SelectContent>
                      <SelectItem value="__all__">{t("common.all")}</SelectItem>
                      {actions.map((a) => (
                        <SelectItem key={a} value={a}>
                          {a}
                        </SelectItem>
                      ))}
                    </SelectContent>
                  </Select>
                </FilterField>
                {textFilter(t("log.actor"), actorPhone, setActorPhone, t("log.actorPlaceholder"))}
                {textFilter(t("log.ip"), ip, setIp)}
                {textFilter(t("log.detail.resourceType"), resourceType, setResourceType)}
                {textFilter(t("log.detail.correlationId"), correlationId, setCorrelationId)}
              </>
            }
            footer={
              !loadError && (
                <div className="flex flex-wrap items-center justify-between gap-3 text-sm text-muted-foreground">
                  <div className="flex items-center gap-2">
                    <span>{t("common.rowsPerPage")}</span>
                    <Select
                      value={String(pageSize)}
                      onValueChange={(value) => {
                        setPageSize(Number(value));
                        setPage(1);
                      }}
                    >
                      <SelectTrigger aria-label={t("a11yUi.pageSize")} className="w-20">
                        <SelectValue />
                      </SelectTrigger>
                      <SelectContent>
                        {[10, 25, 50, 100, 200].map((s) => (
                          <SelectItem key={s} value={String(s)}>
                            {groupNumber(s)}
                          </SelectItem>
                        ))}
                      </SelectContent>
                    </Select>
                  </div>
                  <div className="flex items-center gap-3">
                    <span className="tabular-nums">
                      {total === 0 ? 0 : `${groupNumber(showingFrom)}–${groupNumber(showingTo)}`} /{" "}
                      {groupNumber(total)}
                    </span>
                    <Button
                      size="icon"
                      variant="outline"
                      onClick={() => setPage((p) => Math.max(1, p - 1))}
                      disabled={page <= 1 || loading}
                      aria-label={t("common.pagination.prev")}
                    >
                      <ChevronLeft className="h-4 w-4" />
                    </Button>
                    <span className="tabular-nums">
                      {groupNumber(page)} / {groupNumber(totalPages)}
                    </span>
                    <Button
                      size="icon"
                      variant="outline"
                      onClick={() => setPage((p) => Math.min(totalPages, p + 1))}
                      disabled={page >= totalPages || loading}
                      aria-label={t("common.pagination.next")}
                    >
                      <ChevronRight className="h-4 w-4" />
                    </Button>
                  </div>
                </div>
              )
            }
          >
            {loadError ? (
              <div className="p-3">
                <PageError message={loadError} onRetry={() => void fetchLogs()} />
              </div>
            ) : (
              <div aria-busy={loading} className={cn(loading && items.length > 0 && "opacity-60")}>
                {/* Below xl the log columns do not fit, so each entry is a row of its own. */}
                <div className="xl:hidden">
                  {items.length === 0 ? (
                    <div className="p-3">
                      {loading ? (
                        <ListSkeleton />
                      ) : narrowed ? (
                        <PageNoMatches onClear={onResetFilters} />
                      ) : (
                        <PageEmpty message={t("common.empty")} />
                      )}
                    </div>
                  ) : (
                    <ul className="divide-y">
                      {items.map((l) => (
                        <li key={l.id} className="flex items-start gap-3 p-4">
                          {canManageAudit && (
                            <Checkbox
                              className="mt-0.5"
                              checked={selectedIds.has(l.id)}
                              onCheckedChange={(v) => toggleOne(l.id, v === true)}
                              aria-label={`${t("common.selectItem")} · ${l.action}`}
                            />
                          )}
                          <div className="min-w-0 flex-1 space-y-1 text-sm">
                            <div className="flex flex-wrap items-center gap-2">
                              <span className="inline-flex items-center break-all rounded border border-indigo-500/20 bg-indigo-500/8 px-1.5 py-0.5 font-mono text-[11px] font-semibold text-indigo-700">
                                {l.action}
                              </span>
                              <StatusPill status={l.status} />
                            </div>
                            <p className="font-mono text-xs tabular-nums text-muted-foreground">
                              {formatDate(l.createdAt)} · {l.resourceType}
                              {l.resourceId ? ` #${l.resourceId}` : ""}
                            </p>
                            <p>
                              {actorCell(l)}
                              {l.ipAddress && (
                                <span className="font-mono text-xs text-muted-foreground">
                                  {" "}
                                  · {l.ipAddress}
                                </span>
                              )}
                            </p>
                            {l.message && (
                              <p className="line-clamp-2 break-words text-muted-foreground">
                                {l.message}
                              </p>
                            )}
                          </div>
                          <div className="flex shrink-0 gap-1">
                            <Button
                              size="icon"
                              variant="ghost"
                              onClick={() => setSelected(l)}
                              aria-label={`${t("common.view")} · ${l.action}`}
                            >
                              <Eye className="h-4 w-4" />
                            </Button>
                            {canManageAudit && (
                              <Button
                                size="icon"
                                variant="ghost"
                                className="text-destructive hover:text-destructive"
                                onClick={() => onDeleteOne(l.id)}
                                aria-label={`${t("common.delete")} · ${l.action}`}
                              >
                                <Trash2 className="h-4 w-4" />
                              </Button>
                            )}
                          </div>
                        </li>
                      ))}
                    </ul>
                  )}
                </div>

                <div
                  role="region"
                  tabIndex={0}
                  aria-label={t("log.title")}
                  className="hidden overflow-x-auto xl:block"
                >
                  <table data-testid="audit-log-table" className="w-full text-sm">
                    <thead className="border-b bg-slate-50/90 text-left text-[11px] font-semibold uppercase tracking-[0.04em] text-muted-foreground">
                      <tr>
                        {canManageAudit && (
                          <th scope="col" className="w-10 px-4 py-2.5">
                            <Checkbox
                              checked={
                                allVisibleSelected
                                  ? true
                                  : someVisibleSelected
                                    ? "indeterminate"
                                    : false
                              }
                              onCheckedChange={(v) => toggleAllVisible(v === true)}
                              aria-label={t("common.selectAll")}
                            />
                          </th>
                        )}
                        <th scope="col" className="px-4 py-2.5">
                          {t("log.createdOn")}
                        </th>
                        <th scope="col" className="px-4 py-2.5">
                          {t("log.detail.status")}
                        </th>
                        <th scope="col" className="min-w-48 px-4 py-2.5">
                          {t("log.action")} / {t("log.detail.resource")}
                        </th>
                        <th scope="col" className="px-4 py-2.5">
                          {t("log.actor")} / {t("log.ip")}
                        </th>
                        <th scope="col" className="px-4 py-2.5">
                          {t("log.message")}
                        </th>
                        <th scope="col" className="w-24 px-4 py-2.5">
                          <span className="sr-only">{t("common.actions")}</span>
                        </th>
                      </tr>
                    </thead>
                    <tbody className="divide-y">
                      {items.length === 0 && (
                        <tr>
                          <td colSpan={colSpan} className="p-3">
                            {loading ? (
                              <ListSkeleton />
                            ) : narrowed ? (
                              <PageNoMatches onClear={onResetFilters} />
                            ) : (
                              <PageEmpty message={t("common.empty")} />
                            )}
                          </td>
                        </tr>
                      )}
                      {items.map((l) => (
                        <tr
                          key={l.id}
                          className="group align-top transition-colors hover:bg-muted/40"
                        >
                          {canManageAudit && (
                            <td className="px-4 py-3">
                              <Checkbox
                                checked={selectedIds.has(l.id)}
                                onCheckedChange={(v) => toggleOne(l.id, v === true)}
                                aria-label={`${t("common.selectItem")} · ${l.action}`}
                              />
                            </td>
                          )}
                          <td className="whitespace-nowrap px-4 py-3 font-mono text-xs tabular-nums text-muted-foreground">
                            {formatDate(l.createdAt)}
                          </td>
                          <td className="px-4 py-3">
                            <StatusPill status={l.status} />
                          </td>
                          <td className="px-4 py-3">
                            <div className="inline-flex items-center break-words rounded border border-indigo-500/20 bg-indigo-500/8 px-1.5 py-0.5 font-mono text-[11px] font-semibold text-indigo-700">
                              {l.action}
                            </div>
                            <div className="mt-1 font-mono text-xs text-muted-foreground">
                              {l.resourceType}
                              {l.resourceId ? ` #${l.resourceId}` : ""}
                            </div>
                          </td>
                          <td className="px-4 py-3">
                            <div>{actorCell(l)}</div>
                            <div className="font-mono text-xs text-muted-foreground">
                              {l.ipAddress ?? "—"}
                            </div>
                          </td>
                          <td className="max-w-xs px-4 py-3 text-muted-foreground">
                            <span className="line-clamp-2 break-words" title={l.message}>
                              {l.message}
                            </span>
                          </td>
                          <td className="whitespace-nowrap px-4 py-2 text-right">
                            <div className="row-actions-reveal inline-flex items-center justify-end gap-0.5">
                              <Button
                                size="icon"
                                variant="ghost"
                                onClick={() => setSelected(l)}
                                aria-label={`${t("common.view")} · ${l.action}`}
                                title={t("common.view")}
                              >
                                <Eye className="h-4 w-4" />
                              </Button>
                              {canManageAudit && (
                                <Button
                                  size="icon"
                                  variant="ghost"
                                  className="text-destructive hover:text-destructive"
                                  onClick={() => onDeleteOne(l.id)}
                                  aria-label={`${t("common.delete")} · ${l.action}`}
                                  title={t("common.delete")}
                                >
                                  <Trash2 className="h-4 w-4" />
                                </Button>
                              )}
                            </div>
                          </td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                </div>
              </div>
            )}
          </ListPanel>
        </div>

        {/* How long logs are kept is reference, so it sits after the records. */}
        {canManageAudit && (
          <section
            data-testid="audit-log-retention-card"
            aria-labelledby="audit-log-retention-title"
            className="erp-surface space-y-5 rounded-xl border-t-2 border-t-indigo-500/60 p-5"
          >
            <div>
              <h2
                id="audit-log-retention-title"
                className="text-lg font-semibold flex items-center gap-2"
              >
                {t("log.retentionConfig")}
                <InfoTip>{t("log.retentionHint")}</InfoTip>
              </h2>
            </div>
            <div className="flex flex-wrap items-end gap-3">
              <FilterField label={t("log.retentionAmount")}>
                <Input
                  type="number"
                  min={0}
                  value={retentionValue}
                  onChange={(e) => setRetentionValue(Number(e.target.value))}
                  className="w-32"
                />
              </FilterField>
              <FilterField label={t("log.retentionUnit")}>
                <Select
                  value={retentionUnit}
                  onValueChange={(value) => setRetentionUnit(value as RetentionUnit)}
                >
                  <FieldControl>
                    <SelectTrigger className="w-40">
                      <SelectValue />
                    </SelectTrigger>
                  </FieldControl>
                  <SelectContent>
                    <SelectItem value="minutes">{t("log.unit.minutes")}</SelectItem>
                    <SelectItem value="hours">{t("log.unit.hours")}</SelectItem>
                    <SelectItem value="days">{t("log.unit.days")}</SelectItem>
                  </SelectContent>
                </Select>
              </FilterField>
              <Button onClick={onSaveConfig} disabled={savingConfig}>
                {savingConfig ? (
                  <Loader2 className="mr-1.5 h-4 w-4 animate-spin" />
                ) : (
                  <Save className="mr-1.5 h-4 w-4" />
                )}
                {t("log.saveConfig")}
              </Button>
              {retentionValue <= 0 && (
                <p className="pb-2.5 text-sm text-muted-foreground">{t("log.retentionForever")}</p>
              )}
            </div>
            <div className="flex flex-wrap items-end gap-3 border-t pt-5">
              <FilterField label={t("log.beforeDate")}>
                <Input
                  type="date"
                  value={clearBefore}
                  onChange={(e) => setClearBefore(e.target.value)}
                  className="w-48"
                />
              </FilterField>
              <Button
                variant="ghost"
                className="text-destructive hover:text-destructive"
                onClick={onClearBefore}
                disabled={!clearBefore}
              >
                <Eraser className="mr-1.5 h-4 w-4" /> {t("log.clearBefore")}
              </Button>
            </div>
          </section>
        )}
      </div>

      <DetailDrawer item={selected} onClose={() => setSelected(null)} />
    </AdminLayout>
  );
};

export default ActivityLog;
