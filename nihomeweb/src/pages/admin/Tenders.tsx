import { useUiError } from "@/hooks/useUiError";
import { STATUS_TONE_CLASSES } from "@/components/admin/StatusPill";
import { getUiError } from "@/lib/apiError";
import { collectLookupPages, emptyLookup } from "@/lib/pagination";
import { FieldScope } from "@/components/ui/field-scope";
import { personOption } from "@/lib/people";
import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import { useNavigate, useSearchParams } from "react-router-dom";
import { AlertTriangle, Loader2, Pencil, Plus, RefreshCcw, Search } from "lucide-react";
import {
  ArchivedBadge,
  RecordArchiveActions,
  RecordArchiveInfo,
  RecordArchiveViews,
} from "@/components/admin/RecordArchive";
import { tenderArchiveApi } from "@/services/admin/recordArchiveApi";
import AdminLayout from "@/components/layout/AdminLayout";
import { useI18n } from "@/lib/i18n";
import { useListExport } from "@/hooks/useListExport";
import AdminExportButton from "@/components/admin/AdminExportButton";
import { customerSelectOptions } from "@/lib/customerOptions";
import { focusFormField } from "@/lib/formFocus";
import { cn, rowAction } from "@/lib/utils";
import { groupNumber } from "@/lib/numberFormat";
import { useToast } from "@/hooks/use-toast";
import { usePermissions } from "@/hooks/usePermissions";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { extractApiError } from "@/lib/apiError";
import { ListPanel, PageHeader, PageTabs } from "@/components/admin/ListLayout";
import { PersonChip } from "@/components/admin/PersonChip";
import { RecordName } from "@/components/admin/RegisterTable";
import { ListPagination } from "@/components/admin/ListPagination";
import {
  InlineWarning,
  PageEmpty,
  PageError,
  PageLoading,
  PageNoMatches,
} from "@/components/PageState";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { Badge } from "@/components/ui/badge";
import { Textarea } from "@/components/ui/textarea";
import { Progress } from "@/components/ui/progress";
import TenderStatistics from "./TenderStatistics";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import { SearchableSelect } from "@/components/ui/searchable-select";
import {
  adminApi,
  TENDER_STATUSES,
  type CreateTenderRequest,
  type CustomerResponse,
  type OperationalProjectListItemResponse,
  type TenderListItemResponse,
  type TenderListParams,
  type TenderResponse,
  type TenderStatus,
  type TenderStatisticsParams,
} from "@/services/adminApi";
import {
  dateTimeLocalToIso,
  daysUntil,
  formatDate as formatDateInZone,
  toDate,
  toDateTimeLocalValue,
} from "@/lib/displaySettings";
import { TENDER_STATUS_STYLES as STATUS_BADGE_STYLES } from "@/lib/crmStatusStyles";

const ALL_VALUE = "__all__";
type TenderView = "list" | "statistics";

/** Fields with inline validation, in the order they appear. */
const TENDER_FIELDS = ["customer", "name", "openingDate", "deadline"] as const;
type TenderField = (typeof TENDER_FIELDS)[number];
type TenderFieldErrors = Partial<Record<TenderField, string>>;

const emptyCreate = (): CreateTenderRequest => ({
  name: "",
  customerId: 0,
  operationalProjectId: null,
  openingDate: null,
  invitationReceivedAt: "",
  submissionDeadline: "",
  note: "",
});

const formatDate = (iso?: string | null, lang: string = "vi") => {
  if (!iso) return "—";
  try {
    return formatDateInZone(iso, lang);
  } catch {
    return iso;
  }
};

const toDateInputValue = (iso?: string | null) => (iso ? iso.slice(0, 10) : "");

const AdminTenders = () => {
  const uiError = useUiError();
  const { t, lang } = useI18n();
  const { toast } = useToast();
  const { has } = usePermissions();
  const navigate = useNavigate();
  const [searchParams, setSearchParams] = useSearchParams();
  // The tab lives in the URL, so a reload or a shared link opens the same one.
  const view: TenderView = searchParams.get("view") === "statistics" ? "statistics" : "list";
  const showView = useCallback(
    (next: TenderView) =>
      setSearchParams(
        (current) => {
          const params = new URLSearchParams(current);
          if (next === "list") params.delete("view");
          else params.set("view", next);
          return params;
        },
        { replace: true },
      ),
    [setSearchParams],
  );
  const [filtersOpen, setFiltersOpen] = useState(false);
  const canManage = has(ADMIN_PERMS.tendersManage);
  const canViewCustomers = has(ADMIN_PERMS.customers);
  // Row-click / card-click on the list opens the NIH-97 detail page. The
  // previous quick-view dialog has been removed since the detail page now
  // covers the same read-only summary + the checklist + result workflow.
  const openDetail = useCallback((id: number) => navigate(`/admin/tenders/${id}`), [navigate]);

  // -------- list state --------
  const [rows, setRows] = useState<TenderListItemResponse[]>([]);
  const [total, setTotal] = useState(0);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [archived, setArchived] = useState(false);
  const [page, setPage] = useState(1);
  const pageSize = 20;

  const [statusFilter, setStatusFilter] = useState<TenderStatus | "">("");
  const [customerFilter, setCustomerFilter] = useState<number | null>(() => {
    const customerId = Number(searchParams.get("customerId"));
    return Number.isInteger(customerId) && customerId > 0 ? customerId : null;
  });
  const [searchInput, setSearchInput] = useState("");
  const [search, setSearch] = useState("");
  const [reportScope, setReportScope] = useState<TenderStatisticsParams | null>(null);
  const [statisticsRevision, setStatisticsRevision] = useState(0);
  const [reportCustomer, setReportCustomer] = useState<Pick<
    CustomerResponse,
    "id" | "name" | "archivedAt"
  > | null>(null);
  const inspectReport = useCallback(
    (params: TenderStatisticsParams | null, customer?: { id: number; name: string }) => {
      if (customer) setReportCustomer(customer);
      setReportScope(params);
      setPage(1);
      if (params) {
        setStatusFilter("");
        setCustomerFilter(params.customerId ?? null);
        setSearchInput("");
        setSearch("");
        showView("list");
      }
    },
    [showView],
  );

  useEffect(() => {
    const h = window.setTimeout(() => {
      setSearch(searchInput);
      setPage(1);
    }, 350);
    return () => window.clearTimeout(h);
  }, [searchInput]);

  // The filters shared by the visible page and the export.
  const listFilters = useMemo(() => {
    const params: TenderListParams = { archived: !reportScope && archived };
    if (reportScope) Object.assign(params, reportScope, { submittedOnly: true });
    if (statusFilter) params.status = statusFilter;
    if (customerFilter) params.customerId = customerFilter;
    if (search.trim()) params.search = search.trim();
    return params;
  }, [archived, reportScope, statusFilter, customerFilter, search]);

  const listRequest = useRef(0);
  const fetchList = useCallback(async () => {
    const requestId = ++listRequest.current;
    setLoading(true);
    setError(null);
    try {
      const { data } = await adminApi.listTenders({ ...listFilters, page, pageSize });
      if (requestId !== listRequest.current) return;
      setRows(data.items);
      setTotal(data.total);
    } catch (err) {
      if (requestId !== listRequest.current) return;
      setError(uiError(err));
    } finally {
      if (requestId === listRequest.current) setLoading(false);
    }
  }, [page, listFilters, uiError]);

  useEffect(() => {
    void fetchList();
  }, [fetchList]);

  // -------- customers for filter + form --------
  const [customers, setCustomers] = useState<CustomerResponse[]>([]);
  const filterCustomers =
    reportCustomer && !customers.some((item) => item.id === reportCustomer.id)
      ? [...customers, reportCustomer]
      : customers;
  const [projects, setProjects] = useState<OperationalProjectListItemResponse[]>([]);
  const [lookupFailed, setLookupFailed] = useState(false);
  const [lookupRevision, setLookupRevision] = useState(0);
  useEffect(() => {
    let cancelled = false;
    (async () => {
      setLookupFailed(false);
      try {
        const [customerResponse, projectResponse] = await Promise.all([
          canViewCustomers
            ? collectLookupPages((page) =>
                adminApi.listCustomers({ pageSize: 200, page, includeArchived: true }),
              )
            : emptyLookup(),
          collectLookupPages((page) => adminApi.listOperationalProjects({ pageSize: 200, page })),
        ]);
        if (!cancelled) {
          setCustomers(customerResponse.data.items);
          setProjects(projectResponse.data.items);
        }
      } catch {
        if (!cancelled) setLookupFailed(true);
      }
    })();
    return () => {
      cancelled = true;
    };
  }, [lookupRevision, canViewCustomers]);
  const customerOptions = useMemo(
    () =>
      customerSelectOptions(
        customers.filter((customer) => !customer.archivedAt),
        t("customers.field.taxId"),
      ),
    [customers, t],
  );

  // -------- create / edit dialog --------
  const [dialogOpen, setDialogOpen] = useState(false);
  const [editingDetail, setEditingDetail] = useState<TenderResponse | null>(null);
  const [form, setForm] = useState<CreateTenderRequest>(emptyCreate());
  const [saving, setSaving] = useState(false);
  const [formError, setFormError] = useState<string | null>(null);
  // Errors appear after the first save attempt and then follow the form as it is corrected.
  const [showFieldErrors, setShowFieldErrors] = useState(false);
  /** Marks a required control invalid and points it at its error text. */
  const invalid = (field: TenderField) =>
    fieldErrors[field]
      ? { "aria-invalid": true as const, "aria-describedby": `tender-${field}-error` }
      : {};
  const fieldError = (field: TenderField) =>
    fieldErrors[field] ? (
      <p id={`tender-${field}-error`} className="text-xs text-destructive">
        {fieldErrors[field]}
      </p>
    ) : null;
  const customerProjects = useMemo(
    () => projects.filter((project) => project.customerId === form.customerId),
    [form.customerId, projects],
  );
  const isEdit = !!editingDetail;
  const editLocked = isEdit && editingDetail!.status !== "Preparing";

  const openCreate = () => {
    setEditingDetail(null);
    setForm(emptyCreate());
    setFormError(null);
    setShowFieldErrors(false);
    setDialogOpen(true);
  };

  const openEditRef = useRef<(id: number) => Promise<void>>();
  const editId = Number(searchParams.get("edit"));
  // The tender page that sent the user here; closing the form goes back to it.
  const returnToRef = useRef<number | null>(null);
  useEffect(() => {
    if (!(editId > 0)) return;
    returnToRef.current = editId;
    void openEditRef.current?.(editId);
    setSearchParams(
      (params) => {
        params.delete("edit");
        return params;
      },
      { replace: true },
    );
  }, [editId, setSearchParams]);

  const openEdit = async (id: number) => {
    setSaving(true);
    try {
      const { data } = await adminApi.getTender(id);
      if (data.archivedAt) {
        openDetail(id);
        return;
      }
      setEditingDetail(data);
      setForm({
        name: data.name,
        customerId: data.customerId,
        operationalProjectId: data.operationalProjectId ?? null,
        openingDate: data.openingDate ?? null,
        invitationReceivedAt: data.invitationReceivedAt ?? "",
        submissionDeadline: data.submissionDeadline ?? "",
        note: data.note ?? "",
      });
      setFormError(null);
      setShowFieldErrors(false);
      setDialogOpen(true);
    } catch (err) {
      toast({
        title: t("common.error"),
        description: uiError(err),
        variant: "destructive",
      });
    } finally {
      setSaving(false);
    }
  };
  openEditRef.current = openEdit;

  const closeForm = () => {
    setDialogOpen(false);
    setEditingDetail(null);
    const returnTo = returnToRef.current;
    returnToRef.current = null;
    if (returnTo) navigate(`/admin/tenders/${returnTo}`, { replace: true });
  };

  const validateForm = useCallback((): TenderFieldErrors => {
    const errors: TenderFieldErrors = {};
    if (!form.name.trim()) errors.name = t("tenders.form.nameRequired");
    if (editLocked) return {};
    if (!form.customerId) errors.customer = t("tenders.form.customerRequired");
    const received = toDate(form.invitationReceivedAt ?? "");
    const deadline = toDate(form.submissionDeadline ?? "");
    if (
      form.openingDate &&
      received &&
      form.openingDate < toDateTimeLocalValue(received).slice(0, 10)
    )
      errors.openingDate = t("tenders.form.openingBeforeReceipt");
    if (!deadline && editingDetail?.submissionDeadline)
      errors.deadline = t("tenders.deadline.cannotClear");
    else if (deadline && received && received >= deadline)
      errors.deadline = t("tenders.form.invitationReceivedBeforeDeadline");
    else if (
      deadline &&
      deadline.toISOString() !== toDate(editingDetail?.submissionDeadline ?? "")?.toISOString() &&
      deadline.getTime() <= Date.now()
    )
      errors.deadline = t("tenders.form.deadlineRequired");
    return errors;
  }, [form, editingDetail, editLocked, t]);
  const fieldErrors = useMemo(
    () => (showFieldErrors ? validateForm() : {}),
    [showFieldErrors, validateForm],
  );

  const submitForm = async () => {
    setFormError(null);
    const errors = validateForm();
    setShowFieldErrors(true);
    const firstInvalid = TENDER_FIELDS.find((field) => errors[field]);
    if (firstInvalid) {
      focusFormField(firstInvalid);
      return;
    }
    setSaving(true);
    try {
      const details = {
        name: form.name.trim(),
        operationalProjectId: form.operationalProjectId ?? null,
        openingDate: form.openingDate || null,
        invitationReceivedAt: form.invitationReceivedAt || null,
        submissionDeadline: form.submissionDeadline || null,
        note: form.note?.trim() || null,
      };
      if (editingDetail) {
        await adminApi.updateTender(editingDetail.id, {
          rowVersion: editingDetail.rowVersion,
          note: details.note,
          ...(!editLocked && {
            name: details.name,
            operationalProjectId:
              details.operationalProjectId !== (editingDetail.operationalProjectId ?? null)
                ? details.operationalProjectId
                : undefined,
            openingDate: details.openingDate,
            invitationReceivedAt: details.invitationReceivedAt,
            submissionDeadline: details.submissionDeadline,
          }),
        });
        toast({ title: t("tenders.updated") });
      } else {
        await adminApi.createTender({ customerId: form.customerId, ...details });
        toast({ title: t("tenders.created") });
      }
      setStatisticsRevision((value) => value + 1);
      closeForm();
      await fetchList();
    } catch (err) {
      setFormError(uiError(err));
    } finally {
      setSaving(false);
    }
  };

  const statusLabel = (s: TenderStatus) => t(`tenders.status.${s}`);
  // The server flags passed deadlines too; say they are overdue instead of "near".
  const deadlineBadge = (deadline: string | null) => {
    if (!deadline) return null;
    const days = daysUntil(deadline);
    return days < 0
      ? t("tenders.detail.header.overdue").replace("{days}", groupNumber(-days))
      : t("tenders.badge.deadlineImminent");
  };

  const filterCount = [statusFilter, customerFilter].filter(Boolean).length;
  const hasFilter = Boolean(searchInput.trim() || filterCount || reportScope);
  const clearFilters = () => {
    setSearchInput("");
    setSearch("");
    setStatusFilter("");
    setCustomerFilter(null);
    setReportScope(null);
    setPage(1);
  };

  const { exporting, exportList } = useListExport();
  const exportTenders = () =>
    exportList<TenderListItemResponse>({
      filename: "tenders",
      loadPage: (nextPage) =>
        adminApi.listTenders({ ...listFilters, page: nextPage, pageSize: 100 }),
      columns: [
        { header: t("tenders.field.code"), value: "code" },
        { header: t("tenders.field.name"), value: "name" },
        { header: t("tenders.field.customer"), value: "customerName" },
        { header: t("tenders.field.invitationSource"), value: "invitationSource" },
        {
          header: t("tenders.field.invitationReceivedAt"),
          value: (r) => formatDate(r.invitationReceivedAt, lang),
        },
        {
          header: t("tenders.field.deadline"),
          value: (r) => formatDateInZone(toDate(r.submissionDeadline ?? ""), lang),
        },
        { header: t("tenders.field.status"), value: (r) => statusLabel(r.status) },
        { header: t("tenders.field.checklist"), value: (r) => `${r.checklistCompletionPercent}%` },
        { header: t("tenders.field.preparer"), value: (r) => r.preparerName ?? "" },
        { header: t("tenders.field.updatedAt"), value: (r) => formatDate(r.updatedAt, lang) },
      ],
    });

  const renderRowActions = (r: TenderListItemResponse) => (
    <>
      {canManage && !r.archivedAt && (
        <Button
          size="icon"
          variant="ghost"
          onClick={() => void openEdit(r.id)}
          title={t("common.edit")}
          aria-label={t("common.edit")}
        >
          <Pencil className="h-4 w-4" />
        </Button>
      )}
      <RecordArchiveActions
        record={r}
        name={r.name}
        api={tenderArchiveApi}
        canArchive={
          (r.status === "Preparing" || has(ADMIN_PERMS.tendersMarkResult)) &&
          has(ADMIN_PERMS.tendersArchive)
        }
        canRestore={
          (r.status === "Preparing" || has(ADMIN_PERMS.tendersMarkResult)) &&
          has(ADMIN_PERMS.tendersRestore)
        }
        canPurge={has(ADMIN_PERMS.tendersPurge)}
        showArchivedInfo={false}
        onChanged={(change) => {
          if (change === "purged") setStatisticsRevision((value) => value + 1);
          void fetchList();
        }}
      />
    </>
  );

  return (
    <AdminLayout>
      <div className="space-y-4 md:space-y-6">
        <PageHeader
          title={t("tenders.title")}
          count={total}
          description={t("tenders.subtitle")}
          actions={
            <>
              <Button
                aria-label={t("common.refresh")}
                variant="outline"
                onClick={() => {
                  setStatisticsRevision((value) => value + 1);
                  void fetchList();
                }}
                disabled={loading}
              >
                <RefreshCcw className={cn("h-4 w-4", loading && "animate-spin")} />
              </Button>
              <AdminExportButton
                onClick={() => void exportTenders()}
                disabled={total === 0 || exporting}
                label={exporting ? t("common.exporting") : undefined}
              />
              {canManage && (!archived || reportScope || view === "statistics") && (
                <Button onClick={openCreate}>
                  <Plus className="mr-2 h-4 w-4" />
                  {t("tenders.new")}
                </Button>
              )}
            </>
          }
        />

        {lookupFailed && (
          <InlineWarning
            message={t("common.lookupLoadFailed")}
            onRetry={() => setLookupRevision((value) => value + 1)}
          />
        )}

        <PageTabs<TenderView>
          label={t("tenders.title")}
          value={view}
          onChange={showView}
          tabs={[
            { value: "list", label: t("tenders.stats.list") },
            { value: "statistics", label: t("tenders.stats.title") },
          ]}
        />

        {/* Stays mounted, so the report period survives a look at the list. */}
        <div hidden={view !== "statistics"}>
          <TenderStatistics onInspect={inspectReport} refreshToken={statisticsRevision} />
        </div>

        {view === "list" && (
          <>
            {reportScope && (
              <div
                className="flex flex-wrap items-center justify-between gap-2 rounded-lg border border-primary/20 bg-primary/5 p-3 text-sm"
                role="status"
              >
                <span>
                  {t("tenders.stats.scoped")} {reportScope.fromDate} – {reportScope.toDate}
                </span>
                <Button variant="outline" size="sm" onClick={() => inspectReport(null)}>
                  {t("tenders.stats.clearScope")}
                </Button>
              </div>
            )}

            {!reportScope && (
              <RecordArchiveViews
                archived={archived}
                onChange={(next) => {
                  setPage(1);
                  setArchived(next);
                }}
              />
            )}
            <ListPanel
              search={
                <div className="relative">
                  <Search className="pointer-events-none absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-muted-foreground" />
                  <Input
                    aria-label={t("common.search")}
                    className="pl-9"
                    placeholder={t("tenders.filter.search")}
                    value={searchInput}
                    onChange={(e) => setSearchInput(e.target.value)}
                  />
                </div>
              }
              filterCount={filterCount}
              filtersOpen={filtersOpen}
              onFiltersOpenChange={setFiltersOpen}
              onClear={hasFilter ? clearFilters : undefined}
              filters={
                <>
                  <FieldScope>
                    <Label>{t("tenders.field.status")}</Label>
                    <Select
                      value={statusFilter || ALL_VALUE}
                      onValueChange={(v) => {
                        setStatusFilter(v === ALL_VALUE ? "" : (v as TenderStatus));
                        setPage(1);
                      }}
                    >
                      <SelectTrigger className="mt-1" aria-label={t("tenders.field.status")}>
                        <SelectValue placeholder={t("tenders.filter.allStatus")} />
                      </SelectTrigger>
                      <SelectContent>
                        <SelectItem value={ALL_VALUE}>{t("tenders.filter.allStatus")}</SelectItem>
                        {TENDER_STATUSES.map((s) => (
                          <SelectItem key={s} value={s}>
                            {statusLabel(s)}
                          </SelectItem>
                        ))}
                      </SelectContent>
                    </Select>
                  </FieldScope>
                  <FieldScope>
                    <Label>{t("tenders.field.customer")}</Label>
                    <Select
                      value={customerFilter ? String(customerFilter) : ALL_VALUE}
                      onValueChange={(v) => {
                        setReportScope(null);
                        setCustomerFilter(v === ALL_VALUE ? null : Number(v));
                        setPage(1);
                      }}
                    >
                      <SelectTrigger className="mt-1" aria-label={t("tenders.field.customer")}>
                        <SelectValue placeholder={t("tenders.filter.allCustomers")} />
                      </SelectTrigger>
                      <SelectContent className="max-h-64">
                        <SelectItem value={ALL_VALUE}>
                          {t("tenders.filter.allCustomers")}
                        </SelectItem>
                        {filterCustomers.map((c) => (
                          <SelectItem key={c.id} value={String(c.id)}>
                            {c.name}
                            <ArchivedBadge record={c} />
                          </SelectItem>
                        ))}
                      </SelectContent>
                    </Select>
                  </FieldScope>
                </>
              }
              footer={
                <ListPagination
                  page={page}
                  pageSize={pageSize}
                  total={total}
                  onPageChange={setPage}
                  disabled={loading}
                />
              }
            >
              {loading ? (
                <PageLoading />
              ) : error ? (
                <PageError message={error} onRetry={() => void fetchList()} />
              ) : rows.length === 0 ? (
                hasFilter ? (
                  <PageNoMatches onClear={clearFilters} />
                ) : (
                  <PageEmpty
                    message={t(archived ? "recordArchive.empty" : "tenders.empty")}
                    action={
                      canManage &&
                      !archived && (
                        <Button variant="outline" size="sm" onClick={openCreate}>
                          {t("tenders.emptyCta")}
                        </Button>
                      )
                    }
                  />
                )
              ) : (
                <>
                  {/* Mobile / tablet card view */}
                  <div className="divide-y xl:hidden" data-testid="tender-list-cards">
                    {rows.map((r) => {
                      return (
                        <article
                          key={r.id}
                          className="cursor-pointer p-3 hover:bg-muted/60"
                          onClick={() => openDetail(r.id)}
                        >
                          <header className="flex items-start justify-between gap-2">
                            <div className="flex min-w-0 items-start gap-2">
                              <div className="min-w-0">
                                <h3 className="break-words text-sm font-semibold leading-tight">
                                  {r.name}
                                </h3>
                                <ArchivedBadge record={r} />
                                <RecordArchiveInfo record={r} />
                                <p className="mt-0.5 break-words text-xs text-muted-foreground">
                                  {r.code} · {r.customerName}{" "}
                                  <ArchivedBadge archived={r.customerArchived} />
                                </p>
                              </div>
                            </div>
                            <Badge
                              className={cn(
                                "shrink-0 whitespace-nowrap",
                                STATUS_BADGE_STYLES[r.status],
                              )}
                              variant="outline"
                            >
                              {statusLabel(r.status)}
                            </Badge>
                          </header>

                          {r.isDeadlineImminent && (
                            <div className="mt-2 flex items-center gap-1 text-xs text-destructive">
                              <AlertTriangle className="h-3.5 w-3.5" />
                              <span>{deadlineBadge(r.submissionDeadline)}</span>
                            </div>
                          )}

                          <dl className="mt-3 grid grid-cols-2 gap-x-3 gap-y-2 text-xs">
                            <div>
                              <dt className="text-muted-foreground">
                                {t("tenders.field.deadline")}
                              </dt>
                              <dd
                                className={cn(
                                  "font-medium",
                                  r.isDeadlineImminent && "text-destructive",
                                )}
                              >
                                {formatDateInZone(toDate(r.submissionDeadline ?? ""), lang)}
                              </dd>
                            </div>
                            <div>
                              <dt className="text-muted-foreground">
                                {t("tenders.field.openingDate")}
                              </dt>
                              <dd className="font-medium">{formatDate(r.openingDate, lang)}</dd>
                            </div>
                            <div>
                              <dt className="text-muted-foreground">
                                {t("tenders.field.preparer")}
                              </dt>
                              <dd className="break-words font-medium">{r.preparerName ?? "—"}</dd>
                            </div>
                            <div>
                              <dt className="text-muted-foreground">
                                {t("tenders.field.checklist")}
                              </dt>
                              <dd>
                                <div className="flex items-center gap-2">
                                  <Progress
                                    aria-label={`${t("tenders.field.checklist")}: ${r.name}`}
                                    value={r.checklistCompletionPercent}
                                    className="h-1.5"
                                  />
                                  <span className="text-xs tabular-nums text-muted-foreground">
                                    {r.checklistCompletionPercent}%
                                  </span>
                                </div>
                              </dd>
                            </div>
                          </dl>

                          <footer
                            className="mt-2 flex flex-wrap items-center justify-between gap-1"
                            onClick={(e) => e.stopPropagation()}
                          >
                            <span className="text-xs text-muted-foreground">
                              {formatDate(r.updatedAt, lang)}
                            </span>
                            <div className="flex flex-wrap gap-1">{renderRowActions(r)}</div>
                          </footer>
                        </article>
                      );
                    })}
                  </div>

                  {/* Desktop table */}
                  <div
                    className="hidden max-w-full overflow-x-auto xl:block"
                    data-testid="tender-list-table"
                  >
                    <table className="w-full divide-y text-sm">
                      <thead className="bg-workspace/65 text-left text-xs text-muted-foreground">
                        <tr>
                          <th className="w-2/5 px-3 py-2.5 font-medium">
                            {t("tenders.field.name")}
                          </th>
                          <th className="whitespace-nowrap px-3 py-2.5 font-medium">
                            {t("tenders.field.deadline")}
                          </th>
                          <th className="whitespace-nowrap px-3 py-2.5 font-medium">
                            {t("tenders.field.status")}
                          </th>
                          <th className="whitespace-nowrap px-3 py-2.5 font-medium">
                            {t("tenders.field.checklist")}
                          </th>
                          <th className="whitespace-nowrap px-3 py-2.5 font-medium">
                            {t("tenders.field.preparer")}
                          </th>
                          <th className="w-24 px-2.5 py-2.5 text-right">
                            <span className="sr-only">{t("common.actions")}</span>
                          </th>
                        </tr>
                      </thead>
                      <tbody className="divide-y divide-border/80">
                        {rows.map((r) => {
                          return (
                            <tr
                              key={r.id}
                              className="cursor-pointer align-middle transition-colors hover:bg-workspace/50"
                              {...rowAction(() => openDetail(r.id))}
                            >
                              <td className="px-3 py-2.5">
                                <RecordName
                                  title={r.name}
                                  code={r.code}
                                  meta={[
                                    r.customerName,
                                    `${t("tenders.field.updatedAt")} ${formatDate(r.updatedAt, lang)}`,
                                  ]}
                                />
                                <ArchivedBadge archived={r.customerArchived} />
                                <ArchivedBadge record={r} />
                                <RecordArchiveInfo record={r} />
                              </td>
                              <td className="whitespace-nowrap px-3 py-2.5 font-mono text-xs tabular-nums">
                                <div
                                  className={cn(
                                    r.isDeadlineImminent && "font-semibold text-destructive",
                                  )}
                                >
                                  {formatDateInZone(toDate(r.submissionDeadline ?? ""), lang)}
                                </div>
                                {r.isDeadlineImminent && (
                                  <Badge
                                    variant="outline"
                                    className={cn("mt-1", STATUS_TONE_CLASSES.warning)}
                                  >
                                    {deadlineBadge(r.submissionDeadline)}
                                  </Badge>
                                )}
                              </td>
                              <td className="whitespace-nowrap px-3 py-2.5">
                                <Badge className={STATUS_BADGE_STYLES[r.status]} variant="outline">
                                  {statusLabel(r.status)}
                                </Badge>
                              </td>
                              <td className="whitespace-nowrap px-3 py-2.5">
                                <div className="flex items-center gap-2">
                                  <Progress
                                    aria-label={`${t("tenders.field.checklist")}: ${r.name}`}
                                    value={r.checklistCompletionPercent}
                                    className="h-1.5 w-16"
                                  />
                                  <span className="font-mono text-xs font-medium tabular-nums text-muted-foreground">
                                    {r.checklistCompletionPercent}%
                                  </span>
                                </div>
                              </td>
                              <td className="max-w-[160px] whitespace-nowrap px-3 py-2.5 text-xs text-foreground/85">
                                <PersonChip name={r.preparerName} size="xs" />
                              </td>
                              <td className="px-3 py-2" onClick={(e) => e.stopPropagation()}>
                                <div className="row-actions-reveal flex justify-end gap-1">
                                  {renderRowActions(r)}
                                </div>
                              </td>
                            </tr>
                          );
                        })}
                      </tbody>
                    </table>
                  </div>
                </>
              )}
            </ListPanel>
          </>
        )}
      </div>

      {/* Create / edit dialog */}
      <Dialog open={dialogOpen} onOpenChange={(v) => (v ? setDialogOpen(true) : closeForm())}>
        <DialogContent className="max-h-[calc(100dvh-2rem)] w-[calc(100vw-2rem)] max-w-2xl overflow-x-hidden overflow-y-auto sm:w-full">
          <DialogHeader>
            <DialogTitle>{isEdit ? editingDetail!.name : t("tenders.new")}</DialogTitle>
            <DialogDescription className="text-xs">
              {isEdit ? (
                <>
                  {editingDetail!.code} · {statusLabel(editingDetail!.status)}
                  {editLocked && ` · ${t("tenders.form.readOnlyAfterSubmit")}`}
                </>
              ) : (
                t("tenders.form.createRequiredHint")
              )}
            </DialogDescription>
          </DialogHeader>

          <div className="space-y-3">
            <FieldScope className="space-y-1" data-form-field="customer">
              <Label>{t("tenders.field.customer")} *</Label>
              {isEdit ? (
                <Input value={editingDetail!.customerName} disabled />
              ) : (
                <SearchableSelect
                  value={form.customerId ? String(form.customerId) : ""}
                  onChange={(v) =>
                    setForm({ ...form, customerId: Number(v) || 0, operationalProjectId: null })
                  }
                  options={customerOptions}
                  searchPlaceholder={t("customers.picker.search")}
                  placeholder={t("tenders.form.customerPlaceholder")}
                  {...invalid("customer")}
                />
              )}
              {fieldError("customer")}
            </FieldScope>

            <FieldScope className="space-y-1">
              <Label>{t("tenders.field.operationalProject")}</Label>
              <Select
                value={form.operationalProjectId ? String(form.operationalProjectId) : "none"}
                onValueChange={(value) =>
                  setForm({
                    ...form,
                    operationalProjectId: value === "none" ? null : Number(value),
                  })
                }
                disabled={editLocked || !form.customerId}
              >
                <SelectTrigger>
                  <SelectValue placeholder={t("tenders.form.projectPlaceholder")} />
                </SelectTrigger>
                <SelectContent className="max-h-64">
                  <SelectItem value="none">{t("tenders.form.projectNone")}</SelectItem>
                  {customerProjects.map((project) => (
                    <SelectItem key={project.id} value={String(project.id)}>
                      {project.code} · {project.name}
                    </SelectItem>
                  ))}
                </SelectContent>
              </Select>
            </FieldScope>

            <FieldScope className="space-y-1" data-form-field="name">
              <Label>{t("tenders.field.name")} *</Label>
              <Input
                value={form.name}
                onChange={(e) => setForm({ ...form, name: e.target.value })}
                disabled={editLocked}
                maxLength={300}
                {...invalid("name")}
              />
              {fieldError("name")}
            </FieldScope>

            <div className="grid gap-3 md:grid-cols-2">
              <FieldScope className="space-y-1">
                <Label>{t("tenders.field.invitationReceivedAt")}</Label>
                <Input
                  type="datetime-local"
                  value={toDateTimeLocalValue(form.invitationReceivedAt)}
                  onChange={(e) =>
                    setForm({ ...form, invitationReceivedAt: dateTimeLocalToIso(e.target.value) })
                  }
                  disabled={editLocked}
                  max={toDateTimeLocalValue(new Date())}
                />
              </FieldScope>
              <FieldScope className="space-y-1" data-form-field="openingDate">
                <Label>{t("tenders.field.openingDate")}</Label>
                <Input
                  type="date"
                  value={toDateInputValue(form.openingDate)}
                  onChange={(e) => setForm({ ...form, openingDate: e.target.value || null })}
                  disabled={editLocked}
                  {...invalid("openingDate")}
                />
                {fieldError("openingDate")}
              </FieldScope>
              <FieldScope className="space-y-1" data-form-field="deadline">
                <Label>{t("tenders.field.deadline")}</Label>
                <Input
                  type="datetime-local"
                  value={toDateTimeLocalValue(form.submissionDeadline)}
                  onChange={(e) =>
                    setForm({ ...form, submissionDeadline: dateTimeLocalToIso(e.target.value) })
                  }
                  disabled={editLocked}
                  {...invalid("deadline")}
                />
                <p className="text-xs text-muted-foreground">
                  {t("tenders.deadline.requiredForGateTwo")}
                </p>
                {fieldError("deadline")}
              </FieldScope>
            </div>

            <FieldScope className="space-y-1">
              <Label>{t("tenders.field.note")}</Label>
              <Textarea
                value={form.note ?? ""}
                onChange={(e) => setForm({ ...form, note: e.target.value })}
                rows={2}
              />
            </FieldScope>

            {formError && <p className="text-sm text-destructive">{formError}</p>}
          </div>

          <DialogFooter className="flex-col-reverse gap-2 sm:flex-row">
            <Button
              variant="ghost"
              onClick={closeForm}
              disabled={saving}
              className="w-full sm:w-auto"
            >
              {t("common.cancel")}
            </Button>
            <Button
              onClick={() => void submitForm()}
              disabled={saving || !canManage}
              className="w-full sm:w-auto"
            >
              {saving && <Loader2 className="mr-2 h-4 w-4 animate-spin" />}
              {t(isEdit ? "common.save" : "tenders.new")}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>
    </AdminLayout>
  );
};

export default AdminTenders;
