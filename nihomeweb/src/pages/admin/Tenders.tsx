import { useUiError } from "@/hooks/useUiError";
import { STATUS_TONE_CLASSES } from "@/components/admin/StatusPill";
import { DEFAULT_REMINDER_DAYS, ReminderDaysField } from "@/components/admin/ReminderDaysField";
import { getUiError } from "@/lib/apiError";
import { collectLookupPages, emptyLookup } from "@/lib/pagination";
import { FieldScope } from "@/components/ui/field-scope";
import { useResponsibleOptions, withCurrentPerson } from "@/hooks/useResponsibleOptions";
import { personOption } from "@/lib/people";
import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import { useNavigate, useSearchParams } from "react-router-dom";
import { AlertTriangle, Loader2, Pencil, Plus, RefreshCcw, Search, Trash2 } from "lucide-react";
import AdminLayout from "@/components/layout/AdminLayout";
import { DeletionImpactDialog } from "@/components/admin/DeletionImpactDialog";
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
  type TenderBidPlanLeadOptions,
  type CustomerResponse,
  type DeletionImpactResponse,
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

/** Fields the tender form requires, in the order they appear. */
const TENDER_FIELDS = [
  "name",
  "customer",
  "project",
  "invitationReceivedAt",
  "invitationSource",
  "deadline",
  "preparer",
  "receiver",
] as const;
type TenderField = (typeof TENDER_FIELDS)[number];
type TenderFieldErrors = Partial<Record<TenderField, string>>;

const NO_BID_PLAN_LEAD = "none";
const emptyCreate = (): CreateTenderRequest => ({
  name: "",
  customerId: 0,
  operationalProjectId: null,
  openingDate: null,
  invitationReceivedAt: "",
  invitationReference: "",
  invitationSource: "",
  invitationPortalUrl: "",
  submissionDeadline: "",
  deadlineReminderDays: DEFAULT_REMINDER_DAYS,
  preparerUserId: null,
  infoSource: "",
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
  const personOptions = useResponsibleOptions(true);
  useEffect(() => {
    if (!canManage) return;
    adminApi
      .listBidPlanLeadOptions()
      .then(({ data }) => setBidPlanOptions(data))
      .catch((reason) =>
        toast({ title: t("common.error"), description: uiError(reason), variant: "destructive" }),
      );
  }, [canManage, t, toast, uiError]);
  const [bidPlanOptions, setBidPlanOptions] = useState<TenderBidPlanLeadOptions[]>([]);
  // Per department code: the picked lead's id, or NO_BID_PLAN_LEAD to hand that department nothing.
  const [bidPlanLeads, setBidPlanLeads] = useState<Record<string, string>>({});

  // Row-click / card-click on the list opens the NIH-97 detail page. The
  // previous quick-view dialog has been removed since the detail page now
  // covers the same read-only summary + the checklist + result workflow.
  const openDetail = useCallback((id: number) => navigate(`/admin/tenders/${id}`), [navigate]);

  // -------- list state --------
  const [rows, setRows] = useState<TenderListItemResponse[]>([]);
  const [total, setTotal] = useState(0);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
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
  const [reportCustomer, setReportCustomer] = useState<{ id: number; name: string } | null>(null);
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
    const params: TenderListParams = {};
    if (reportScope) Object.assign(params, reportScope, { submittedOnly: true });
    if (statusFilter) params.status = statusFilter;
    if (customerFilter) params.customerId = customerFilter;
    if (search.trim()) params.search = search.trim();
    return params;
  }, [reportScope, statusFilter, customerFilter, search]);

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
            ? collectLookupPages((page) => adminApi.listCustomers({ pageSize: 200, page }))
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
    () => customerSelectOptions(customers, t("customers.field.taxId")),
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
    setBidPlanLeads({});
    setForm(emptyCreate());
    setFormError(null);
    setShowFieldErrors(false);
    setDialogOpen(true);
  };

  const openEdit = async (id: number) => {
    setSaving(true);
    try {
      const { data } = await adminApi.getTender(id);
      setEditingDetail(data);
      setForm({
        name: data.name,
        customerId: data.customerId,
        operationalProjectId: data.operationalProjectId ?? null,
        openingDate: data.openingDate ?? null,
        invitationReceivedAt: data.invitationReceivedAt ?? "",
        invitationReference: data.invitationReference ?? "",
        invitationSource: data.invitationSource ?? "",
        invitationReceivedByUserId: data.invitationReceivedByUserId,
        invitationPortalUrl: data.invitationPortalUrl ?? "",
        submissionDeadline: data.submissionDeadline,
        deadlineReminderDays: data.deadlineReminderDays,
        preparerUserId: data.preparerUserId ?? null,
        infoSource: data.infoSource ?? "",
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

  const validateForm = useCallback((): TenderFieldErrors => {
    const errors: TenderFieldErrors = {};
    if (!form.name.trim()) errors.name = t("tenders.form.nameRequired");
    if (!form.customerId) errors.customer = t("tenders.form.customerRequired");
    if (!form.operationalProjectId) errors.project = t("tenders.form.projectRequired");
    const invitationReceivedAt = toDate(form.invitationReceivedAt ?? "");
    const submissionDeadline = toDate(form.submissionDeadline);
    if (!invitationReceivedAt)
      errors.invitationReceivedAt = t("tenders.form.invitationReceivedRequired");
    if (!form.invitationSource.trim())
      errors.invitationSource = t("tenders.form.invitationSourceRequired");
    if (!isEdit && !form.preparerUserId) errors.preparer = t("people.ownerRequired");
    if (!isEdit && !form.invitationReceivedByUserId) errors.receiver = t("people.receiverRequired");
    if (!submissionDeadline) errors.deadline = t("tenders.form.deadlineMissing");
    else if (invitationReceivedAt && invitationReceivedAt >= submissionDeadline)
      errors.deadline = t("tenders.form.invitationReceivedBeforeDeadline");
    // For create, deadline must be > now on the client too (server enforces).
    else if (!isEdit && submissionDeadline.getTime() <= Date.now())
      errors.deadline = t("tenders.form.deadlineRequired");
    return errors;
  }, [form, isEdit, t]);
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
      if (isEdit) {
        await adminApi.updateTender(editingDetail!.id, {
          name: form.name.trim(),
          operationalProjectId: form.operationalProjectId ?? null,
          openingDate: form.openingDate || null,
          invitationReceivedAt: form.invitationReceivedAt,
          invitationReference: form.invitationReference?.trim() || null,
          invitationSource: form.invitationSource.trim(),
          invitationReceivedByUserId: form.invitationReceivedByUserId ?? null,
          invitationPortalUrl: form.invitationPortalUrl?.trim() || null,
          submissionDeadline: form.submissionDeadline,
          deadlineReminderDays: form.deadlineReminderDays,
          preparerUserId: form.preparerUserId ?? null,
          infoSource: form.infoSource?.trim() || null,
          note: form.note?.trim() || null,
        });
        toast({ title: t("tenders.updated") });
      } else {
        const created = await adminApi.createTender({
          name: form.name.trim(),
          customerId: form.customerId,
          operationalProjectId: form.operationalProjectId ?? null,
          openingDate: form.openingDate || null,
          invitationReceivedAt: form.invitationReceivedAt,
          invitationReference: form.invitationReference?.trim() || null,
          invitationSource: form.invitationSource.trim(),
          invitationReceivedByUserId: form.invitationReceivedByUserId,
          bidPlanLeadUserIds: Object.fromEntries(
            Object.entries(bidPlanLeads)
              .filter(([, userId]) => userId !== NO_BID_PLAN_LEAD)
              .map(([code, userId]) => [code, Number(userId)]),
          ),
          invitationPortalUrl: form.invitationPortalUrl?.trim() || null,
          submissionDeadline: form.submissionDeadline,
          deadlineReminderDays: form.deadlineReminderDays,
          preparerUserId: form.preparerUserId ?? null,
          infoSource: form.infoSource?.trim() || null,
          note: form.note?.trim() || null,
        });
        // M-03: say which departments received their tender-plan package and which need one by hand.
        const plan = created.data.autoPlan?.departments ?? [];
        const department = (code: string) => t(`rbac.group.${code.toLowerCase()}`);
        const handed = plan.filter((item) => item.workPackageId);
        const skipped = plan.filter((item) => !item.workPackageId);
        toast({
          title: t("tenders.created"),
          description: [
            handed.length
              ? t("tenders.autoPlan.handed", {
                  count: handed.length,
                  departments: handed.map((item) => department(item.departmentCode)).join(", "),
                })
              : null,
            ...skipped.map((item) =>
              t("tenders.autoPlan.skipped", {
                department: department(item.departmentCode),
                reason: t(`tenders.autoPlan.reason.${item.skippedReason ?? "Rejected"}`),
              }),
            ),
          ]
            .filter(Boolean)
            .join(" "),
        });
      }
      setDialogOpen(false);
      setEditingDetail(null);
      setStatisticsRevision((value) => value + 1);
      await fetchList();
    } catch (err) {
      setFormError(uiError(err));
    } finally {
      setSaving(false);
    }
  };

  // -------- delete --------
  const [deleting, setDeleting] = useState<TenderListItemResponse | null>(null);
  const [deleteImpact, setDeleteImpact] = useState<DeletionImpactResponse | null>(null);
  const [deleteImpactLoading, setDeleteImpactLoading] = useState(false);
  const [busyDelete, setBusyDelete] = useState(false);
  const [deleteError, setDeleteError] = useState<string | null>(null);

  const openDelete = async (tender: TenderListItemResponse) => {
    setDeleting(tender);
    setDeleteImpact(null);
    setDeleteError(null);
    setDeleteImpactLoading(true);
    try {
      const response = await adminApi.getTenderDeletionImpact(tender.id);
      setDeleteImpact(response.data);
    } catch (err) {
      setDeleteError(uiError(err));
    } finally {
      setDeleteImpactLoading(false);
    }
  };

  const confirmDelete = async (confirmation: string) => {
    if (!deleting || !deleteImpact) return null;
    setBusyDelete(true);
    setDeleteError(null);
    try {
      const response = await adminApi.deleteTender(deleting.id, {
        planToken: deleteImpact.planToken,
        confirmation,
      });
      return response.status === 204 ? null : response.data;
    } catch (err) {
      setDeleteError(uiError(err));
      throw err;
    } finally {
      setBusyDelete(false);
    }
  };

  const completeDelete = async () => {
    setDeleting(null);
    setDeleteImpact(null);
    setDeleteError(null);
    toast({ title: t("tenders.deleted") });
    setStatisticsRevision((value) => value + 1);
    await fetchList();
  };

  const statusLabel = (s: TenderStatus) => t(`tenders.status.${s}`);
  // The server flags passed deadlines too; say they are overdue instead of "near".
  const deadlineBadge = (deadline: string) => {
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
          value: (r) => formatDateInZone(toDate(r.submissionDeadline), lang),
        },
        { header: t("tenders.field.status"), value: (r) => statusLabel(r.status) },
        { header: t("tenders.field.checklist"), value: (r) => `${r.checklistCompletionPercent}%` },
        { header: t("tenders.field.preparer"), value: (r) => r.preparerName ?? "" },
        { header: t("tenders.field.updatedAt"), value: (r) => formatDate(r.updatedAt, lang) },
      ],
    });

  const renderRowActions = (r: TenderListItemResponse) => (
    <>
      {canManage && (
        <>
          <Button
            size="icon"
            variant="ghost"
            onClick={() => void openEdit(r.id)}
            title={t("common.edit")}
            aria-label={t("common.edit")}
          >
            <Pencil className="h-4 w-4" />
          </Button>
          <Button
            size="icon"
            variant="ghost"
            className="text-destructive hover:bg-destructive/10 hover:text-destructive"
            onClick={() => void openDelete(r)}
            title={t("common.delete")}
            aria-label={t("common.delete")}
          >
            <Trash2 className="h-4 w-4" />
          </Button>
        </>
      )}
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
              {canManage && (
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
                    message={t("tenders.empty")}
                    action={
                      canManage && (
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
                                <p className="mt-0.5 break-words text-xs text-muted-foreground">
                                  {r.code} · {r.customerName}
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
                                {formatDateInZone(toDate(r.submissionDeadline), lang)}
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
                            className="mt-2 flex items-center justify-between gap-1"
                            onClick={(e) => e.stopPropagation()}
                          >
                            <span className="text-xs text-muted-foreground">
                              {formatDate(r.updatedAt, lang)}
                            </span>
                            <div className="flex gap-1">{renderRowActions(r)}</div>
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
                              </td>
                              <td className="whitespace-nowrap px-3 py-2.5 font-mono text-xs tabular-nums">
                                <div
                                  className={cn(
                                    r.isDeadlineImminent && "font-semibold text-destructive",
                                  )}
                                >
                                  {formatDateInZone(toDate(r.submissionDeadline), lang)}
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
      <Dialog
        open={dialogOpen}
        onOpenChange={(v) => (setDialogOpen(v), !v && setEditingDetail(null))}
      >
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
            <FieldScope className="space-y-1" data-form-field="name">
              <Label>{t("tenders.field.name")} *</Label>
              <Input
                value={form.name}
                onChange={(e) => setForm({ ...form, name: e.target.value })}
                disabled={editLocked}
                {...invalid("name")}
              />
              {fieldError("name")}
            </FieldScope>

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

            <FieldScope className="space-y-1" data-form-field="project">
              <Label>{t("tenders.field.operationalProject")} *</Label>
              <Select
                value={form.operationalProjectId ? String(form.operationalProjectId) : ""}
                onValueChange={(value) => setForm({ ...form, operationalProjectId: Number(value) })}
                disabled={editLocked || !form.customerId}
              >
                <SelectTrigger {...invalid("project")}>
                  <SelectValue placeholder={t("tenders.form.projectPlaceholder")} />
                </SelectTrigger>
                <SelectContent className="max-h-64">
                  {customerProjects.map((project) => (
                    <SelectItem key={project.id} value={String(project.id)}>
                      {project.code} · {project.name}
                    </SelectItem>
                  ))}
                </SelectContent>
              </Select>
              {form.customerId > 0 && customerProjects.length === 0 && (
                <p className="text-xs text-muted-foreground">{t("tenders.form.noProject")}</p>
              )}
              {fieldError("project")}
            </FieldScope>

            <div className="grid gap-3 md:grid-cols-2">
              <FieldScope className="space-y-1" data-form-field="invitationReceivedAt">
                <Label>{t("tenders.field.invitationReceivedAt")} *</Label>
                <Input
                  type="datetime-local"
                  value={toDateTimeLocalValue(form.invitationReceivedAt)}
                  onChange={(e) =>
                    setForm({
                      ...form,
                      invitationReceivedAt: dateTimeLocalToIso(e.target.value) ?? "",
                    })
                  }
                  disabled={editLocked}
                  max={toDateTimeLocalValue(new Date())}
                  {...invalid("invitationReceivedAt")}
                />
                {fieldError("invitationReceivedAt")}
              </FieldScope>
              <FieldScope className="space-y-1">
                <Label>{t("tenders.field.invitationReference")}</Label>
                <Input
                  value={form.invitationReference ?? ""}
                  onChange={(e) => setForm({ ...form, invitationReference: e.target.value })}
                  disabled={editLocked}
                  maxLength={120}
                />
              </FieldScope>
            </div>

            <div className="grid gap-3 md:grid-cols-2">
              <FieldScope className="space-y-1" data-form-field="invitationSource">
                <Label>{t("tenders.field.invitationSource")} *</Label>
                <Input
                  value={form.invitationSource}
                  onChange={(e) => setForm({ ...form, invitationSource: e.target.value })}
                  disabled={editLocked}
                  maxLength={200}
                  placeholder={t("tenders.form.invitationSourcePlaceholder")}
                  {...invalid("invitationSource")}
                />
                {fieldError("invitationSource")}
              </FieldScope>
              <FieldScope className="space-y-1">
                <Label>{t("tenders.field.invitationPortalUrl")}</Label>
                <Input
                  type="url"
                  value={form.invitationPortalUrl ?? ""}
                  onChange={(e) => setForm({ ...form, invitationPortalUrl: e.target.value })}
                  disabled={editLocked}
                  maxLength={1000}
                  placeholder="https://..."
                />
              </FieldScope>
            </div>

            <div className="grid gap-3 md:grid-cols-2">
              <FieldScope className="space-y-1">
                <Label>{t("tenders.field.openingDate")}</Label>
                <Input
                  type="date"
                  value={toDateInputValue(form.openingDate)}
                  onChange={(e) => setForm({ ...form, openingDate: e.target.value || null })}
                  disabled={editLocked}
                />
              </FieldScope>
              <FieldScope className="space-y-1" data-form-field="deadline">
                <Label>{t("tenders.field.deadline")} *</Label>
                <Input
                  type="datetime-local"
                  value={toDateTimeLocalValue(form.submissionDeadline)}
                  onChange={(e) =>
                    setForm({
                      ...form,
                      submissionDeadline: dateTimeLocalToIso(e.target.value) ?? "",
                    })
                  }
                  disabled={editLocked}
                  {...invalid("deadline")}
                />
                {fieldError("deadline")}
              </FieldScope>
              <FieldScope>
                <ReminderDaysField
                  id="tender-deadline-reminder-days"
                  value={form.deadlineReminderDays ?? DEFAULT_REMINDER_DAYS}
                  onChange={(days) => setForm({ ...form, deadlineReminderDays: days })}
                  disabled={editLocked}
                />
              </FieldScope>
            </div>

            <div className="grid gap-3 md:grid-cols-2">
              <FieldScope className="space-y-1" data-form-field="preparer">
                <Label>{t("tenders.field.preparer")} *</Label>
                <SearchableSelect
                  value={form.preparerUserId ? String(form.preparerUserId) : ""}
                  onChange={(v) => setForm({ ...form, preparerUserId: v ? Number(v) : null })}
                  disabled={editLocked}
                  ariaLabel={t("tenders.field.preparer")}
                  placeholder={t("people.select")}
                  options={withCurrentPerson(
                    personOptions,
                    editingDetail?.preparerUserId,
                    editingDetail?.preparerName,
                  )}
                />
                {fieldError("preparer")}
              </FieldScope>
              <FieldScope className="space-y-1" data-form-field="receiver">
                <Label>{t("tenders.field.invitationReceivedBy")} *</Label>
                <SearchableSelect
                  value={
                    form.invitationReceivedByUserId ? String(form.invitationReceivedByUserId) : ""
                  }
                  onChange={(v) => setForm({ ...form, invitationReceivedByUserId: Number(v) })}
                  disabled={editLocked}
                  ariaLabel={t("tenders.field.invitationReceivedBy")}
                  placeholder={t("people.select")}
                  options={withCurrentPerson(
                    personOptions,
                    editingDetail?.invitationReceivedByUserId,
                    editingDetail?.invitationReceivedByName,
                  )}
                />
                {fieldError("receiver")}
              </FieldScope>
              {!isEdit && form.operationalProjectId ? (
                <fieldset className="space-y-2 md:col-span-2">
                  <legend className="text-sm font-medium">{t("tenders.bidPlan.title")}</legend>
                  <p className="text-xs text-muted-foreground">{t("tenders.bidPlan.hint")}</p>
                  <div className="grid gap-3 md:grid-cols-2">
                    {bidPlanOptions.map((department) => {
                      const label = t(`rbac.group.${department.departmentCode.toLowerCase()}`);
                      return (
                        <FieldScope key={department.departmentCode} className="space-y-1">
                          <Label>{label}</Label>
                          {department.users.length ? (
                            <SearchableSelect
                              value={bidPlanLeads[department.departmentCode] ?? ""}
                              onChange={(v) =>
                                setBidPlanLeads({ ...bidPlanLeads, [department.departmentCode]: v })
                              }
                              ariaLabel={label}
                              placeholder={t("people.select")}
                              options={[
                                { value: NO_BID_PLAN_LEAD, label: t("tenders.bidPlan.none") },
                                ...department.users.map((person) => personOption(person, t)),
                              ]}
                            />
                          ) : (
                            <p className="text-xs text-muted-foreground">
                              {t("tenders.bidPlan.noCandidates")}
                            </p>
                          )}
                        </FieldScope>
                      );
                    })}
                  </div>
                </fieldset>
              ) : null}
              <FieldScope className="space-y-1">
                <Label>{t("tenders.field.infoSource")}</Label>
                <Input
                  value={form.infoSource ?? ""}
                  onChange={(e) => setForm({ ...form, infoSource: e.target.value })}
                  disabled={editLocked}
                />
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
              onClick={() => setDialogOpen(false)}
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

      <DeletionImpactDialog
        open={deleting != null}
        impact={deleteImpact}
        loading={deleteImpactLoading}
        deleting={busyDelete}
        error={deleteError}
        onOpenChange={(open) => {
          if (!open && !busyDelete) {
            setDeleting(null);
            setDeleteImpact(null);
            setDeleteError(null);
          }
        }}
        onConfirm={confirmDelete}
        onCompleted={completeDelete}
      />
    </AdminLayout>
  );
};

export default AdminTenders;
