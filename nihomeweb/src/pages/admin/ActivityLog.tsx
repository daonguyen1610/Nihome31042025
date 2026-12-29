import { useRequestGuard } from "@/hooks/useRequestGuard";
import { FieldScope, FieldControl } from "@/components/ui/field-scope";
import { useDebouncedValue } from "@/hooks/useDebouncedValue";
import { useCallback, useEffect, useMemo, useState } from "react";
import { ChevronLeft, ChevronRight, Eye, Loader2, RefreshCw, Save, Search } from "lucide-react";
import AdminLayout from "@/components/layout/AdminLayout";
import { useI18n } from "@/lib/i18n";
import { auditName } from "@/lib/auditNames";
import { useSearchParams } from "react-router-dom";
import { personRole } from "@/lib/people";
import { useToast } from "@/hooks/use-toast";
import { usePermissions } from "@/hooks/usePermissions";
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
  const code = status.toLowerCase();
  return (
    <span className={statusToneClass(STATUS_TONE[code] ?? "muted")}>
      {code in STATUS_TONE ? t(`log.status.${code}`) : status}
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

const Field = ({
  label,
  value,
  mono,
  code,
}: {
  label: string;
  value: string;
  mono?: boolean;
  code?: string | null;
}) => (
  <div className="min-w-0">
    <dt className="text-xs text-muted-foreground">{label}</dt>
    <dd className={cn("mt-1 break-words text-sm font-medium text-foreground", mono && "font-mono")}>
      {value}
      {code && code !== value && (
        <span
          className="block font-mono text-xs font-normal text-muted-foreground"
          data-testid="audit-code"
        >
          {code}
        </span>
      )}
    </dd>
  </div>
);

const FilterField = ({ label, children }: { label: string; children: React.ReactNode }) => (
  <FieldScope className="space-y-1.5">
    <Label className="text-xs">{label}</Label>
    {children}
  </FieldScope>
);

const ActionSummary = ({ item }: { item: AuditLogItem }) => {
  const { t } = useI18n();
  const name = auditName(t, "action", item.action);
  const message = item.message.trim();
  return (
    <div className="[overflow-wrap:anywhere]">
      <p className="font-medium">{name}</p>
      {message && message !== name && message !== item.action && (
        <p className="line-clamp-1 text-xs text-muted-foreground" title={message}>
          {message}
        </p>
      )}
    </div>
  );
};

const DetailDrawer = ({ item, onClose }: { item: AuditLogItem | null; onClose: () => void }) => {
  const { t } = useI18n();
  if (!item) return null;
  const namedField = (label: string, kind: string, code: string | null) => (
    <Field label={label} value={code ? auditName(t, kind, code) : "—"} code={code} />
  );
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

        <div className="mt-5 erp-surface min-w-0 divide-y divide-border/80 rounded-xl border border-border bg-card">
          <dl className="grid gap-x-6 gap-y-4 p-5 sm:grid-cols-2">
            <Field label={t("log.createdOn")} value={formatDate(item.createdAt)} />
            {namedField(t("log.action"), "action", item.action)}
            <div>
              <dt className="text-xs text-muted-foreground">{t("log.detail.status")}</dt>
              <dd className="mt-1">
                <StatusPill status={item.status} />
              </dd>
            </div>
            <Field label={t("log.detail.failureReason")} value={item.failureReason ?? "—"} />
            {namedField(t("log.detail.resourceType"), "resourceType", item.resourceType)}
            <Field label={t("log.detail.resourceId")} value={item.resourceId ?? "—"} mono />
            <Field label={t("log.actor")} value={item.actorPhone ?? "—"} />
            <Field
              label={t("log.detail.actorRole")}
              value={
                item.actorRole
                  ? personRole(
                      {
                        roleCode: item.actorRole,
                        roleName: item.actorRoleName,
                        roleLabelKey: item.actorRoleLabelKey,
                      },
                      t,
                    )
                  : "—"
              }
              code={item.actorRole}
            />
            {namedField(t("log.detail.actorType"), "actorType", item.actorType)}
            {namedField(t("log.detail.channel"), "channel", item.channel)}
            {namedField(t("log.detail.sourceSystem"), "system", item.sourceSystem)}
            {namedField(t("log.detail.targetSystem"), "system", item.targetSystem)}
            <Field label={t("log.ip")} value={item.ipAddress ?? "—"} mono />
            <Field label={t("log.detail.requestId")} value={item.requestId ?? "—"} mono />
            <Field label={t("log.detail.correlationId")} value={item.correlationId ?? "—"} mono />
            <Field label={t("log.detail.userAgent")} value={item.userAgent ?? "—"} />
          </dl>

          <div className="p-5">
            <div className="mb-1 text-xs font-medium text-muted-foreground">{t("log.message")}</div>
            <div className="whitespace-pre-wrap break-words text-sm">{item.message}</div>
          </div>

          {sections.map((s) =>
            s.value ? (
              <div className="min-w-0 p-5" key={s.label}>
                <div className="mb-1 text-xs font-medium text-muted-foreground">{s.label}</div>
                <pre className="overflow-x-auto rounded-md bg-muted/40 p-3 font-mono text-xs">
                  {s.value}
                </pre>
              </div>
            ) : null,
          )}
        </div>
      </SheetContent>
    </Sheet>
  );
};

const ActivityLog = () => {
  const { t, lang } = useI18n();
  const { toast } = useToast();
  const uiError = useUiError();
  const { has: hasPermission } = usePermissions();
  const canManageAudit = hasPermission("system.audit.manage");

  const [urlParams] = useSearchParams();
  const [from, setFrom] = useState(urlParams.get("from") ?? "");
  const [to, setTo] = useState("");
  const [ip, setIp] = useState("");
  const [actorPhone, setActorPhone] = useState("");
  const [actionFilter, setActionFilter] = useState(urlParams.get("action") ?? "");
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
  const [selected, setSelected] = useState<AuditLogItem | null>(null);

  const [retentionMinutes, setRetentionMinutes] = useState<number>(43200);
  const [retentionValue, setRetentionValue] = useState<number>(30);
  const [retentionUnit, setRetentionUnit] = useState<RetentionUnit>("days");
  const [savingConfig, setSavingConfig] = useState(false);

  // The sidebar link to this page keeps it mounted, so the filters follow the URL.
  useEffect(() => {
    setFrom(urlParams.get("from") ?? "");
    setActionFilter(urlParams.get("action") ?? "");
    setPage(1);
  }, [urlParams]);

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

  const actorCell = (l: AuditLogItem) =>
    l.actorPhone ? (
      <span className="font-medium">{l.actorPhone}</span>
    ) : (
      <span className="text-muted-foreground">{auditName(t, "actorType", l.actorType)}</span>
    );

  const codeFilter = (
    label: string,
    kind: string,
    codes: string[] = [],
    value: string,
    set: (value: string) => void,
  ) => {
    const options = codes
      .map((code) => ({ code, name: auditName(t, kind, code) }))
      .sort((a, b) => a.name.localeCompare(b.name, lang));
    return (
      <FilterField label={label}>
        <Select
          value={value || "__all__"}
          onValueChange={(value) => {
            set(value === "__all__" ? "" : value);
            setPage(1);
          }}
        >
          <FieldControl>
            <SelectTrigger>
              <SelectValue />
            </SelectTrigger>
          </FieldControl>
          <SelectContent className="max-w-[calc(100vw-2rem)] [overflow-wrap:anywhere]">
            <SelectItem value="__all__">{t("common.all")}</SelectItem>
            {options.map((option) => (
              <SelectItem key={option.code} value={option.code}>
                {option.name}
              </SelectItem>
            ))}
          </SelectContent>
        </Select>
      </FilterField>
    );
  };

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
                {codeFilter(
                  t("log.action"),
                  "action",
                  data?.actions,
                  actionFilter,
                  setActionFilter,
                )}
                {textFilter(t("log.actor"), actorPhone, setActorPhone, t("log.actorPlaceholder"))}
                {textFilter(t("log.ip"), ip, setIp)}
                {codeFilter(
                  t("log.detail.resourceType"),
                  "resourceType",
                  data?.resourceTypes,
                  resourceType,
                  setResourceType,
                )}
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
                          <div className="min-w-0 flex-1 space-y-1 text-sm">
                            <ActionSummary item={l} />
                            <div className="flex flex-wrap items-center gap-x-2 gap-y-1">
                              <StatusPill status={l.status} />
                              {actorCell(l)}
                            </div>
                            <p className="font-mono text-xs tabular-nums text-muted-foreground">
                              {formatDate(l.createdAt)}
                              {l.ipAddress ? ` · ${l.ipAddress}` : ""}
                            </p>
                          </div>
                          <div className="flex shrink-0 gap-1">
                            <Button
                              size="icon"
                              variant="ghost"
                              onClick={() => setSelected(l)}
                              aria-label={`${t("common.view")} · ${auditName(t, "action", l.action)}`}
                            >
                              <Eye className="h-4 w-4" />
                            </Button>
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
                    <thead className="border-b bg-workspace/90 text-left text-[11px] font-semibold text-muted-foreground">
                      <tr>
                        <th scope="col" className="px-4 py-2.5">
                          {t("log.createdOn")}
                        </th>
                        <th scope="col" className="px-4 py-2.5">
                          {t("log.detail.status")}
                        </th>
                        <th scope="col" className="w-full px-4 py-2.5">
                          {t("log.action")}
                        </th>
                        <th scope="col" className="whitespace-nowrap px-4 py-2.5">
                          {t("log.actor")} / {t("log.ip")}
                        </th>
                        <th scope="col" className="w-24 px-4 py-2.5">
                          <span className="sr-only">{t("common.actions")}</span>
                        </th>
                      </tr>
                    </thead>
                    <tbody className="divide-y">
                      {items.length === 0 && (
                        <tr>
                          <td colSpan={5} className="p-3">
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
                          <td className="whitespace-nowrap px-4 py-3 font-mono text-xs tabular-nums text-muted-foreground">
                            {formatDate(l.createdAt)}
                          </td>
                          <td className="px-4 py-3">
                            <StatusPill status={l.status} />
                          </td>
                          <td className="px-4 py-3">
                            <ActionSummary item={l} />
                          </td>
                          <td className="whitespace-nowrap px-4 py-3">
                            <div>{actorCell(l)}</div>
                            <div className="font-mono text-xs text-muted-foreground">
                              {l.ipAddress ?? "—"}
                            </div>
                          </td>
                          <td className="whitespace-nowrap px-4 py-2 text-right">
                            <div className="row-actions-reveal inline-flex items-center justify-end gap-0.5">
                              <Button
                                size="icon"
                                variant="ghost"
                                onClick={() => setSelected(l)}
                                aria-label={`${t("common.view")} · ${auditName(t, "action", l.action)}`}
                                title={t("common.view")}
                              >
                                <Eye className="h-4 w-4" />
                              </Button>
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
            className="erp-surface space-y-5 rounded-xl p-5"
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
              <Button
                variant={
                  toMinutes(retentionValue, retentionUnit) === retentionMinutes
                    ? "outline"
                    : "default"
                }
                onClick={onSaveConfig}
                disabled={savingConfig}
              >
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
          </section>
        )}
      </div>

      <DetailDrawer item={selected} onClose={() => setSelected(null)} />
    </AdminLayout>
  );
};

export default ActivityLog;
