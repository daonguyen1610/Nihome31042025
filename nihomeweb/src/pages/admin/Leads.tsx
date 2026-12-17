import { useUiError } from "@/hooks/useUiError";
import { getUiError } from "@/lib/apiError";
import { useConfirm } from "@/components/ui/confirmation";
import { FieldScope } from "@/components/ui/field-scope";
import { useCallback, useEffect, useMemo, useState } from "react";
import { Link, useParams } from "react-router-dom";
import { Plus, Search, Trash2, ArrowRight, RefreshCw, Pencil, Save } from "lucide-react";
import AdminLayout from "@/components/layout/AdminLayout";
import { ListPanel, ListTabs, PageHeader, statusTabs } from "@/components/admin/ListLayout";
import { PersonChip } from "@/components/admin/PersonChip";
import { DeletionImpactDialog } from "@/components/admin/DeletionImpactDialog";
import { useI18n } from "@/lib/i18n";
import { useListExport } from "@/hooks/useListExport";
import AdminExportButton from "@/components/admin/AdminExportButton";
import { cn, rowAction } from "@/lib/utils";
import { useToast } from "@/hooks/use-toast";
import { usePermissions } from "@/hooks/usePermissions";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { extractApiError, isConcurrencyConflict } from "@/lib/apiError";
import { validateContact } from "@/lib/validation";
import { personOption } from "@/lib/people";
import { leadActivityText } from "@/lib/leadActivity";
import { SearchableSelect } from "@/components/ui/searchable-select";
import {
  InlineWarning,
  PageLoading,
  PageError,
  PageNoMatches,
  ListSkeleton,
} from "@/components/PageState";
import { ActivityTimeline } from "@/components/admin/ActivityTimeline";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Textarea } from "@/components/ui/textarea";
import { Label } from "@/components/ui/label";
import { Badge } from "@/components/ui/badge";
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
import {
  adminApi,
  type CreateLeadRequest,
  type UpdateLeadRequest,
  type LeadListParams,
  type LeadResponse,
  type LeadStatus,
  type LeadActivityType,
  type MasterDataOption,
  type CustomerDuplicateDetail,
  type DeletionImpactResponse,
  type OpportunityOwnerOption,
} from "@/services/adminApi";
import { formatDate, formatDateTime, todayIsoDate } from "@/lib/displaySettings";
import { formatTime } from "@/lib/displaySettings";
import { groupNumber } from "@/lib/numberFormat";

const STATUSES: LeadStatus[] = [
  "New",
  "Contacted",
  "Interested",
  "NotInterested",
  "Converted",
  "Junk",
];
import { LEAD_STATUS_DOT, LEAD_STATUS_STYLES } from "@/lib/crmStatusStyles";

const ACTIVITY_TYPES: LeadActivityType[] = ["Call", "Email", "Meeting", "Note"];

const emptyCreate: CreateLeadRequest = {
  name: "",
  companyName: "",
  phone: "",
  email: "",
  sourceCode: "",
  segmentCode: "unclassified",
  note: "",
  responseDueDate: "",
};

const toLeadEditForm = (lead: LeadResponse): UpdateLeadRequest => ({
  rowVersion: lead.rowVersion,
  name: lead.name,
  companyName: lead.companyName ?? "",
  phone: lead.phone ?? "",
  email: lead.email ?? "",
  sourceCode: lead.sourceCode,
  segmentCode: lead.segmentCode,
  status: lead.status,
  ownerUserId: lead.ownerUserId ?? null,
  note: lead.note ?? "",
  responseDueDate: lead.responseDueDate ?? "",
});

const AdminLeads = () => {
  const uiError = useUiError();
  const confirmAction = useConfirm();
  const { t, lang } = useI18n();
  const { toast } = useToast();
  const { has } = usePermissions();

  const canConvert = has(ADMIN_PERMS.leadsConvert);
  const canSeeAll = has(ADMIN_PERMS.leadsViewAll);
  const canManage = has(ADMIN_PERMS.leadsManage);

  const [leads, setLeads] = useState<LeadResponse[]>([]);
  const [total, setTotal] = useState(0);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  const [sources, setSources] = useState<MasterDataOption[]>([]);
  const [segments, setSegments] = useState<MasterDataOption[]>([]);
  const [statusFilter, setStatusFilter] = useState<LeadStatus | "">("");
  const [sourceFilter, setSourceFilter] = useState<string>("");
  const [segmentFilter, setSegmentFilter] = useState<string>("");
  const [searchInput, setSearchInput] = useState("");
  const [search, setSearch] = useState("");
  const [page, setPage] = useState(1);
  // null until the first response: a count that is not known yet must not read as zero.
  const [tabCounts, setTabCounts] = useState<Record<string, number> | null>(null);
  const tabCount = tabCounts
    ? Object.values(tabCounts).reduce((sum, value) => sum + value, 0)
    : undefined;
  const [filtersOpen, setFiltersOpen] = useState(false);
  const pageSize = 20;

  // Debounce search input by 350ms so the list doesn't refetch on every keystroke.
  useEffect(() => {
    const handle = window.setTimeout(() => {
      setSearch(searchInput);
      setPage(1);
    }, 350);
    return () => window.clearTimeout(handle);
  }, [searchInput]);

  const [creating, setCreating] = useState(false);
  const [saving, setSaving] = useState(false);
  const [createForm, setCreateForm] = useState<CreateLeadRequest>(emptyCreate);
  const [createError, setCreateError] = useState<string | null>(null);
  const [ownerOptions, setOwnerOptions] = useState<OpportunityOwnerOption[]>([]);

  useEffect(() => {
    if (!creating) return;
    void adminApi
      .listLeadOwnerOptions()
      .then(({ data }) => setOwnerOptions(data))
      .catch((err) => setCreateError(uiError(err)));
  }, [creating, uiError]);

  const [detail, setDetail] = useState<LeadResponse | null>(null);
  const [detailLoading, setDetailLoading] = useState(false);
  const [editing, setEditing] = useState(false);
  const [editForm, setEditForm] = useState<UpdateLeadRequest | null>(null);
  const [editError, setEditError] = useState<string | null>(null);
  const [editSaving, setEditSaving] = useState(false);
  const [activityType, setActivityType] = useState<LeadActivityType>("Call");
  const [activityContent, setActivityContent] = useState("");
  const [addingActivity, setAddingActivity] = useState(false);
  const [convertOpen, setConvertOpen] = useState(false);
  const [converting, setConverting] = useState(false);
  const [convertTaxId, setConvertTaxId] = useState("");
  const [convertAddress, setConvertAddress] = useState("");
  const [convertRepresentative, setConvertRepresentative] = useState("");
  // Convert answers 409 with the clashing customer when the tax code or phone is
  // already taken. Without handling it the user is stuck: the convert errors out
  // with no way forward.
  const [duplicate, setDuplicate] = useState<CustomerDuplicateDetail | null>(null);
  const [unconverting, setUnconverting] = useState(false);

  // Lead notifications carry /admin/leads/{id} (LeadService.cs:490). Without this
  // the link landed on the 404 page.
  const { id: routeId } = useParams();
  const [handledRouteId, setHandledRouteId] = useState<number | null>(null);

  // The filters shared by the visible page and the export.
  const listFilters = useMemo(() => {
    const params: LeadListParams = {};
    if (statusFilter) params.status = statusFilter;
    if (sourceFilter) params.sourceCode = sourceFilter;
    if (segmentFilter) params.segmentCode = segmentFilter;
    if (search.trim()) params.search = search.trim();
    return params;
  }, [statusFilter, sourceFilter, segmentFilter, search]);

  const fetchList = useCallback(async () => {
    setLoading(true);
    setError(null);
    try {
      const { data } = await adminApi.listLeads({ ...listFilters, page, pageSize });
      setLeads(data.items);
      setTotal(data.total);
      setTabCounts(data.statusCounts ?? {});
    } catch (err) {
      setError(uiError(err));
    } finally {
      setLoading(false);
    }
  }, [page, listFilters, uiError]);

  useEffect(() => {
    void fetchList();
  }, [fetchList]);

  const [lookupFailed, setLookupFailed] = useState(false);
  const [lookupRevision, setLookupRevision] = useState(0);
  useEffect(() => {
    let cancelled = false;
    (async () => {
      setLookupFailed(false);
      try {
        const [sourceResponse, segmentResponse] = await Promise.all([
          adminApi.getMasterDataOptions("customer_source", lang),
          adminApi.getMasterDataOptions("lead_segment", lang),
        ]);
        if (!cancelled) {
          setSources(sourceResponse.data);
          setSegments(segmentResponse.data);
        }
      } catch {
        // The list still works; tell the user why source/segment pickers are empty.
        if (!cancelled) setLookupFailed(true);
      }
    })();
    return () => {
      cancelled = true;
    };
  }, [lang, lookupRevision]);

  const openDetail = async (id: number) => {
    setDetailLoading(true);
    setDetail(null);
    try {
      const { data } = await adminApi.getLead(id);
      setDetail(data);
      setEditForm(toLeadEditForm(data));
      setEditing(false);
    } catch (err) {
      toast({
        title: t("common.error"),
        description: uiError(err),
        variant: "destructive",
      });
    } finally {
      setDetailLoading(false);
    }
  };

  useEffect(() => {
    const parsed = Number(routeId);
    if (!Number.isInteger(parsed) || parsed <= 0) return;
    if (handledRouteId === parsed) return;
    setHandledRouteId(parsed);
    void openDetail(parsed);
    // openDetail is a plain function declared in the component body, so its
    // identity changes every render — listing it here would loop. handledRouteId
    // already stops the same record reopening.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [routeId, handledRouteId]);

  const closeDetail = () => {
    setDetail(null);
    setEditForm(null);
    setEditing(false);
    setEditError(null);
    setActivityContent("");
  };

  /** Names exactly the required fields still empty, in form order. */
  const missingRequired = (form: { name: string; sourceCode?: string; segmentCode?: string }) => {
    const missing = [
      !form.name.trim() && t("leads.field.name"),
      !form.sourceCode && t("leads.field.source"),
      !form.segmentCode && t("leads.field.segment"),
    ].filter(Boolean);
    return missing.length ? t("leads.validation.missing", { fields: missing.join(", ") }) : null;
  };

  const handleCreate = async () => {
    setCreateError(null);
    const missingCreate = missingRequired(createForm);
    if (missingCreate) {
      setCreateError(missingCreate);
      return;
    }
    const contactIssue = validateContact(createForm.phone, createForm.email);
    if (contactIssue) {
      setCreateError(
        t(
          contactIssue === "missing"
            ? "leads.field.contactRequired"
            : `validation.${contactIssue}.invalid`,
        ),
      );
      return;
    }
    if (!createForm.ownerUserId) {
      setCreateError(t("people.ownerRequired"));
      return;
    }
    setSaving(true);
    try {
      await adminApi.createLead({
        ownerUserId: createForm.ownerUserId,
        name: createForm.name.trim(),
        companyName: createForm.companyName?.trim() || undefined,
        phone: createForm.phone?.trim() || undefined,
        email: createForm.email?.trim() || undefined,
        sourceCode: createForm.sourceCode,
        segmentCode: createForm.segmentCode,
        note: createForm.note?.trim() || undefined,
        responseDueDate: createForm.responseDueDate || undefined,
      });
      toast({ title: t("leads.created") });
      setCreating(false);
      setCreateForm(emptyCreate);
      await fetchList();
    } catch (err) {
      setCreateError(uiError(err));
    } finally {
      setSaving(false);
    }
  };

  const handleUpdate = async () => {
    if (!detail || !editForm) return;
    setEditError(null);
    const missingEdit = missingRequired(editForm);
    if (missingEdit) {
      setEditError(missingEdit);
      return;
    }
    const contactIssue = validateContact(editForm.phone, editForm.email);
    if (contactIssue) {
      setEditError(
        t(
          contactIssue === "missing"
            ? "leads.field.contactRequired"
            : `validation.${contactIssue}.invalid`,
        ),
      );
      return;
    }
    setEditSaving(true);
    try {
      const { data } = await adminApi.updateLead(detail.id, {
        ...editForm,
        name: editForm.name.trim(),
        companyName: editForm.companyName?.trim() || undefined,
        phone: editForm.phone?.trim() || undefined,
        email: editForm.email?.trim() || undefined,
        note: editForm.note?.trim() || undefined,
        responseDueDate: editForm.responseDueDate || null,
      });
      setDetail(data);
      setEditForm(toLeadEditForm(data));
      setEditing(false);
      toast({ title: t("leads.updated") });
      await fetchList();
    } catch (err) {
      setEditError(uiError(err));
      if (isConcurrencyConflict(err)) await openDetail(detail.id);
    } finally {
      setEditSaving(false);
    }
  };

  const [deletingLead, setDeletingLead] = useState<LeadResponse | null>(null);
  const [deleteImpact, setDeleteImpact] = useState<DeletionImpactResponse | null>(null);
  const [deleteImpactLoading, setDeleteImpactLoading] = useState(false);
  const [deleteBusy, setDeleteBusy] = useState(false);
  const [deleteError, setDeleteError] = useState<string | null>(null);

  const handleDelete = async (id: number) => {
    const lead = detail?.id === id ? detail : leads.find((item) => item.id === id);
    if (!lead) return;
    setDeletingLead(lead);
    setDeleteImpact(null);
    setDeleteError(null);
    setDeleteImpactLoading(true);
    try {
      const response = await adminApi.getLeadDeletionImpact(id);
      setDeleteImpact(response.data);
    } catch (err) {
      setDeleteError(uiError(err));
    } finally {
      setDeleteImpactLoading(false);
    }
  };

  const confirmDelete = async (confirmation: string) => {
    if (!deletingLead || !deleteImpact) return null;
    setDeleteBusy(true);
    setDeleteError(null);
    try {
      const response = await adminApi.deleteLead(deletingLead.id, {
        planToken: deleteImpact.planToken,
        confirmation,
        rowVersion: deletingLead.rowVersion,
      });
      return response.status === 204 ? null : response.data;
    } catch (err) {
      setDeleteError(uiError(err));
      throw err;
    } finally {
      setDeleteBusy(false);
    }
  };

  const completeDelete = async () => {
    const deletedId = deletingLead?.id;
    setDeletingLead(null);
    setDeleteImpact(null);
    toast({ title: t("leads.deleted") });
    await fetchList();
    if (detail?.id === deletedId) closeDetail();
  };

  const handleAddActivity = async () => {
    if (!detail || !activityContent.trim()) return;
    setAddingActivity(true);
    try {
      await adminApi.addLeadActivity(detail.id, {
        type: activityType,
        content: activityContent.trim(),
      });
      setActivityContent("");
      await openDetail(detail.id);
    } catch (err) {
      toast({
        title: t("common.error"),
        description: uiError(err),
        variant: "destructive",
      });
    } finally {
      setAddingActivity(false);
    }
  };

  const handleConvert = async (linkToCustomerId?: number) => {
    if (!detail) return;
    setConverting(true);
    setDuplicate(null);
    try {
      await adminApi.convertLead(detail.id, {
        customerId: linkToCustomerId ?? null,
        taxId: convertTaxId.trim() || null,
        address: convertAddress.trim() || null,
        representativeName: convertRepresentative.trim() || null,
        rowVersion: detail.rowVersion,
      });
      toast({ title: t("leads.convert.done") });
      setConvertOpen(false);
      await openDetail(detail.id);
      await fetchList();
    } catch (err) {
      const response = (
        err as {
          response?: { status?: number; data?: CustomerDuplicateDetail };
        }
      ).response;
      if (response?.status === 409 && response.data) {
        setDuplicate(response.data);
        return;
      }
      toast({
        title: t("common.error"),
        description: uiError(err),
        variant: "destructive",
      });
      if (isConcurrencyConflict(err)) await openDetail(detail.id);
    } finally {
      setConverting(false);
    }
  };

  const handleUnconvert = async () => {
    if (!detail) return;
    if (!(await confirmAction(t("leads.unconvert.confirm"), { destructive: false }))) return;
    setUnconverting(true);
    try {
      const { data } = await adminApi.unconvertLead(detail.id, detail.rowVersion);
      toast({ title: t(`leads.unconvert.done.${data.outcome}`) });
      closeDetail();
      await fetchList();
    } catch (err) {
      toast({
        title: t("common.error"),
        description: uiError(err),
        variant: "destructive",
      });
      if (isConcurrencyConflict(err)) await openDetail(detail.id);
    } finally {
      setUnconverting(false);
    }
  };

  // A lead carrying a company name produces a Company customer. Tax id, address and
  // representative are optional now and can be completed before a contract is signed.
  const convertNeedsCompanyFields = Boolean(detail?.companyName?.trim());

  const openConvertDialog = () => {
    if (!detail) return;
    setConvertTaxId("");
    setConvertAddress("");
    setConvertRepresentative("");
    setDuplicate(null);
    setConvertOpen(true);
  };

  const sourceLabelByCode = useMemo(() => {
    const map = new Map<string, string>();
    sources.forEach((s) => map.set(s.code, s.name));
    return map;
  }, [sources]);

  const segmentLabelByCode = useMemo(() => {
    const map = new Map<string, string>();
    segments.forEach((segment) => map.set(segment.code, segment.name));
    return map;
  }, [segments]);

  const { exporting, exportList } = useListExport();
  const exportLeads = () =>
    exportList<LeadResponse>({
      filename: "leads",
      loadPage: (nextPage) => adminApi.listLeads({ ...listFilters, page: nextPage, pageSize: 100 }),
      columns: [
        { header: t("leads.field.name"), value: "name" },
        { header: t("leads.field.company"), value: (lead) => lead.companyName ?? "" },
        { header: t("leads.field.phone"), value: (lead) => lead.phone ?? "" },
        { header: t("leads.field.email"), value: (lead) => lead.email ?? "" },
        {
          header: t("leads.field.source"),
          value: (lead) => sourceLabelByCode.get(lead.sourceCode) ?? lead.sourceCode,
        },
        {
          header: t("leads.field.segment"),
          value: (lead) => segmentLabelByCode.get(lead.segmentCode) ?? lead.segmentCode,
        },
        { header: t("leads.field.status"), value: (lead) => t(`leads.status.${lead.status}`) },
        {
          header: t("leads.field.responseDueDate"),
          value: (lead) => (lead.responseDueDate ? formatDate(lead.responseDueDate) : ""),
        },
        { header: t("leads.field.owner"), value: (lead) => lead.ownerName ?? "" },
        { header: t("leads.field.createdAt"), value: (lead) => formatDate(lead.createdAt) },
      ],
    });

  return (
    <AdminLayout>
      <div className="space-y-4">
        <PageHeader
          title={t("leads.title")}
          count={tabCount}
          description={
            canSeeAll || !tabCounts
              ? t("leads.subtitle")
              : t("leads.myScopeCount").replace("{count}", groupNumber(total))
          }
          actions={
            <>
              <Button variant="outline" onClick={() => void fetchList()}>
                <RefreshCw className="mr-1.5 h-4 w-4" /> {t("common.refresh")}
              </Button>
              <AdminExportButton
                onClick={() => void exportLeads()}
                disabled={total === 0 || exporting}
                label={exporting ? t("common.exporting") : undefined}
              />
              {canManage && (
                <Button onClick={() => setCreating(true)}>
                  <Plus className="mr-1.5 h-4 w-4" /> {t("leads.new")}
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

        <ListTabs
          label={t("leads.filter.status")}
          tabs={statusTabs(t("common.all"), STATUSES, tabCounts, statusFilter, (value) =>
            t(`leads.status.${value}`),
          )}
          value={statusFilter}
          onChange={(next) => {
            setStatusFilter(next);
            setPage(1);
          }}
        />
        <ListPanel
          search={
            <>
              <div>
                <Label className="sr-only" htmlFor="lead-search">
                  {t("leads.filter.search")}
                </Label>
                <div className="relative">
                  <Search className="pointer-events-none absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-muted-foreground" />
                  <Input
                    id="lead-search"
                    value={searchInput}
                    onChange={(e) => setSearchInput(e.target.value)}
                    placeholder={t("leads.searchPlaceholder")}
                    className="pl-9"
                  />
                </div>
              </div>
            </>
          }
          filterCount={[sourceFilter !== "", segmentFilter !== ""].filter(Boolean).length}
          filtersOpen={filtersOpen}
          onFiltersOpenChange={setFiltersOpen}
          onClear={
            searchInput !== "" ||
            statusFilter !== "" ||
            [sourceFilter !== "", segmentFilter !== ""].some(Boolean)
              ? () => {
                  setSearchInput("");
                  setSearch("");
                  setStatusFilter("");
                  setSourceFilter("");
                  setSegmentFilter("");
                  setPage(1);
                }
              : undefined
          }
          filters={
            <>
              <FieldScope>
                <Label className="text-xs">{t("leads.filter.source")}</Label>
                <Select
                  value={sourceFilter || "__all"}
                  onValueChange={(v) => {
                    setPage(1);
                    setSourceFilter(v === "__all" ? "" : v);
                  }}
                >
                  <SelectTrigger>
                    <SelectValue />
                  </SelectTrigger>
                  <SelectContent>
                    <SelectItem value="__all">{t("leads.filter.all")}</SelectItem>
                    {sources.map((s) => (
                      <SelectItem key={s.code} value={s.code}>
                        {s.name}
                      </SelectItem>
                    ))}
                  </SelectContent>
                </Select>
              </FieldScope>
              <FieldScope>
                <Label className="text-xs">{t("leads.filter.segment")}</Label>
                <Select
                  value={segmentFilter || "__all"}
                  onValueChange={(value) => {
                    setPage(1);
                    setSegmentFilter(value === "__all" ? "" : value);
                  }}
                >
                  <SelectTrigger>
                    <SelectValue />
                  </SelectTrigger>
                  <SelectContent>
                    <SelectItem value="__all">{t("leads.filter.all")}</SelectItem>
                    {segments.map((segment) => (
                      <SelectItem key={segment.code} value={segment.code}>
                        {segment.name}
                      </SelectItem>
                    ))}
                  </SelectContent>
                </Select>
              </FieldScope>
            </>
          }
        >
          {loading ? (
            <div className="p-3">
              <ListSkeleton />
            </div>
          ) : error ? (
            <PageError message={error} onRetry={() => void fetchList()} />
          ) : leads.length === 0 && Object.keys(listFilters).length > 0 ? (
            <div className="p-3">
              <PageNoMatches
                onClear={() => {
                  setSearchInput("");
                  setSearch("");
                  setStatusFilter("");
                  setSourceFilter("");
                  setSegmentFilter("");
                  setPage(1);
                }}
              />
            </div>
          ) : leads.length === 0 ? (
            <div className="m-3 flex flex-col items-center gap-3 rounded-xl border border-dashed bg-blueprint-grid p-10 text-center text-sm text-muted-foreground">
              <div className="rounded-full bg-card p-3 shadow-xs ring-1 ring-border/70">
                <Search className="h-5 w-5 text-primary/70" aria-hidden />
              </div>
              <p>{t("leads.empty")}</p>
              {canManage && (
                <Button size="sm" variant="outline" onClick={() => setCreating(true)}>
                  <Plus className="mr-1.5 h-4 w-4" /> {t("leads.new")}
                </Button>
              )}
            </div>
          ) : (
            <div className="space-y-2">
              {/* Mobile / tablet card view (<lg) */}
              <div className="grid gap-3 p-3 xl:hidden">
                {leads.map((lead) => (
                  <article
                    key={lead.id}
                    className="erp-surface erp-surface-interactive cursor-pointer rounded-xl border border-border/80 bg-card p-3.5"
                    onClick={() => void openDetail(lead.id)}
                  >
                    <header className="flex items-start gap-2">
                      <div className="min-w-0 flex-1">
                        <h3 className="break-words text-sm font-semibold leading-tight">
                          {lead.name}
                        </h3>
                        {lead.companyName && (
                          <p className="mt-0.5 text-xs text-muted-foreground break-words">
                            {lead.companyName}
                          </p>
                        )}
                      </div>
                      <Badge
                        variant="outline"
                        className={cn(
                          "shrink-0 gap-1.5 whitespace-nowrap font-medium",
                          LEAD_STATUS_STYLES[lead.status],
                        )}
                      >
                        <span
                          className={cn("h-1.5 w-1.5 rounded-full", LEAD_STATUS_DOT[lead.status])}
                        />
                        {t(`leads.status.${lead.status}`)}
                      </Badge>
                      {lead.responseOverdue && (
                        <Badge variant="destructive" className="shrink-0 whitespace-nowrap">
                          {t("leads.responseOverdue")}
                        </Badge>
                      )}
                    </header>

                    <dl className="mt-3 grid grid-cols-2 gap-x-3 gap-y-2 text-xs">
                      {(lead.phone || lead.email) && (
                        <div className="col-span-2">
                          <dt className="text-muted-foreground">
                            {t("leads.field.phone")} / {t("leads.field.email")}
                          </dt>
                          <dd className="mt-0.5">
                            {lead.phone && <div className="font-medium">{lead.phone}</div>}
                            {lead.email && (
                              <div className="text-muted-foreground break-all">{lead.email}</div>
                            )}
                          </dd>
                        </div>
                      )}
                      <div>
                        <dt className="text-muted-foreground">{t("leads.field.source")}</dt>
                        <dd className="font-medium">
                          {sourceLabelByCode.get(lead.sourceCode) ?? lead.sourceCode}
                        </dd>
                      </div>
                      <div>
                        <dt className="text-muted-foreground">{t("leads.field.segment")}</dt>
                        <dd className="font-medium">
                          {segmentLabelByCode.get(lead.segmentCode) ?? lead.segmentCode}
                        </dd>
                      </div>
                      <div>
                        <dt className="text-muted-foreground">{t("leads.field.createdAt")}</dt>
                        <dd className="font-medium">{formatDate(lead.createdAt)}</dd>
                      </div>
                      {canSeeAll && lead.ownerName && (
                        <div className="col-span-2">
                          <dt className="text-muted-foreground">{t("leads.field.owner")}</dt>
                          <dd className="font-medium">{lead.ownerName}</dd>
                        </div>
                      )}
                    </dl>

                    <footer className="mt-3 flex items-center justify-end gap-1 border-t pt-2">
                      <Button
                        variant="ghost"
                        size="icon"
                        onClick={(e) => {
                          e.stopPropagation();
                          void handleDelete(lead.id);
                        }}
                        title={t("common.delete")}
                        aria-label={t("common.delete")}
                        className="text-muted-foreground hover:bg-destructive/10 hover:text-destructive"
                      >
                        <Trash2 className="h-4 w-4" />
                      </Button>
                    </footer>
                  </article>
                ))}
              </div>

              {/* Desktop table (lg+) */}
              <div
                role="region"
                tabIndex={0}
                aria-label={t("nav.leads")}
                className="hidden overflow-x-auto xl:block"
              >
                <table className="w-full divide-y text-sm">
                  <thead className="border-b bg-workspace/90 text-[11px] font-semibold text-muted-foreground">
                    <tr>
                      <th scope="col" className="whitespace-nowrap py-2.5 pl-3 pr-2 text-left">
                        {t("leads.field.name")}
                      </th>
                      <th scope="col" className="whitespace-nowrap px-2 py-2.5 text-left">
                        {t("leads.field.company")}
                      </th>
                      <th scope="col" className="whitespace-nowrap px-2 py-2.5 text-left">
                        {t("leads.field.phone")} / {t("leads.field.email")}
                      </th>
                      <th scope="col" className="whitespace-nowrap px-2 py-2.5 text-left">
                        {t("leads.field.source")}
                      </th>
                      <th scope="col" className="whitespace-nowrap px-2 py-2.5 text-left">
                        {t("leads.field.segment")}
                      </th>
                      <th scope="col" className="whitespace-nowrap px-2 py-2.5 text-left">
                        {t("leads.field.status")}
                      </th>
                      {canSeeAll && (
                        <th scope="col" className="whitespace-nowrap px-2 py-2.5 text-left">
                          {t("leads.field.owner")}
                        </th>
                      )}
                      <th scope="col" className="whitespace-nowrap px-2 py-2.5 text-left">
                        {t("leads.field.createdAt")}
                      </th>
                      <th scope="col" className="py-2.5 pl-1 pr-2">
                        <span className="sr-only">{t("common.actions")}</span>
                      </th>
                    </tr>
                  </thead>
                  <tbody className="divide-y divide-border/80">
                    {leads.map((lead) => (
                      <tr
                        key={lead.id}
                        className="group cursor-pointer transition-colors hover:bg-muted/35"
                        {...rowAction(() => void openDetail(lead.id))}
                      >
                        <td
                          className="max-w-[135px] truncate py-2.5 pl-3 pr-2 text-[13px] font-medium text-foreground"
                          title={lead.name}
                        >
                          {lead.name}
                        </td>
                        <td className="max-w-[140px] px-2 py-2.5 text-[13px] text-muted-foreground">
                          {lead.companyName ? (
                            <span className="inline-flex max-w-full items-center gap-1.5">
                              <span
                                className="inline-flex h-5 w-5 shrink-0 items-center justify-center rounded border border-border/80 bg-muted font-mono text-[11px] font-semibold text-muted-foreground"
                                aria-hidden
                              >
                                {lead.companyName.trim().slice(0, 1)}
                              </span>
                              <span className="truncate" title={lead.companyName}>
                                {lead.companyName}
                              </span>
                            </span>
                          ) : (
                            "—"
                          )}
                        </td>
                        <td className="whitespace-nowrap px-2 py-2.5 font-mono text-xs tabular-nums">
                          <div className="text-foreground/90">{lead.phone || "—"}</div>
                          {lead.email && (
                            <div
                              className="max-w-[140px] truncate text-[11px] text-muted-foreground"
                              title={lead.email}
                            >
                              {lead.email}
                            </div>
                          )}
                        </td>
                        <td className="whitespace-nowrap px-2 py-2.5 text-xs text-foreground/80">
                          {sourceLabelByCode.get(lead.sourceCode) ?? lead.sourceCode}
                        </td>
                        <td className="whitespace-nowrap px-2 py-2.5 text-xs text-foreground/80">
                          {segmentLabelByCode.get(lead.segmentCode) ?? lead.segmentCode}
                        </td>
                        <td className="whitespace-nowrap px-2 py-2.5">
                          <Badge
                            variant="outline"
                            className={cn(
                              "gap-1.5 whitespace-nowrap font-medium",
                              LEAD_STATUS_STYLES[lead.status],
                            )}
                          >
                            <span
                              className={cn(
                                "h-1.5 w-1.5 rounded-full",
                                LEAD_STATUS_DOT[lead.status],
                              )}
                            />
                            {t(`leads.status.${lead.status}`)}
                          </Badge>
                          {lead.responseOverdue && (
                            <Badge variant="destructive" className="ml-1 whitespace-nowrap">
                              {t("leads.responseOverdue")}
                            </Badge>
                          )}
                        </td>
                        {canSeeAll && (
                          <td className="max-w-[130px] whitespace-nowrap px-2 py-2.5 text-xs text-foreground/85">
                            <PersonChip name={lead.ownerName} size="xs" className="max-w-[120px]" />
                          </td>
                        )}
                        <td
                          className="whitespace-nowrap px-2 py-2.5 font-mono text-[11px] tabular-nums text-muted-foreground"
                          title={`${formatDate(lead.createdAt)} ${formatTime(lead.createdAt, lang, { hour: "2-digit", minute: "2-digit" })}`}
                        >
                          {formatDate(lead.createdAt)}
                        </td>
                        <td className="whitespace-nowrap py-2 pl-1 pr-2 text-right">
                          <div className="row-actions-reveal inline-flex justify-end">
                            <Button
                              variant="ghost"
                              size="icon"
                              onClick={(e) => {
                                e.stopPropagation();
                                void handleDelete(lead.id);
                              }}
                              title={t("common.delete")}
                              aria-label={t("common.delete")}
                              className="h-8 w-8 pointer-coarse:h-11 pointer-coarse:w-11 text-muted-foreground hover:bg-destructive/10 hover:text-destructive"
                            >
                              <Trash2 className="h-4 w-4" />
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

          {total > pageSize && (
            <div className="flex items-center justify-between border-t p-3 text-sm text-muted-foreground">
              <span>
                {groupNumber((page - 1) * pageSize + 1)}-
                {groupNumber(Math.min(page * pageSize, total))} / {groupNumber(total)}
              </span>
              <div className="flex gap-2">
                <Button
                  variant="outline"
                  size="sm"
                  onClick={() => setPage((p) => Math.max(1, p - 1))}
                  disabled={page === 1}
                >
                  ‹
                </Button>
                <Button
                  variant="outline"
                  size="sm"
                  onClick={() => setPage((p) => p + 1)}
                  disabled={page * pageSize >= total}
                >
                  ›
                </Button>
              </div>
            </div>
          )}
        </ListPanel>
      </div>

      {/* Create dialog */}
      <Dialog open={creating} onOpenChange={setCreating}>
        <DialogContent className="w-[95vw] max-w-lg max-h-[90vh] overflow-y-auto sm:w-full">
          <DialogHeader>
            <DialogTitle>{t("leads.new")}</DialogTitle>
            {/* The same sentence is the error when it fails, so show it once. */}
            <DialogDescription
              className={createError === t("leads.field.contactRequired") ? "sr-only" : undefined}
            >
              {t("leads.field.contactRequired")}
            </DialogDescription>
          </DialogHeader>
          <div className="space-y-3">
            <FieldScope>
              <Label>{t("leads.field.name")} *</Label>
              <Input
                value={createForm.name}
                onChange={(e) => setCreateForm({ ...createForm, name: e.target.value })}
                autoFocus
              />
            </FieldScope>
            <FieldScope>
              <Label>{t("leads.field.company")}</Label>
              <Input
                value={createForm.companyName ?? ""}
                onChange={(e) => setCreateForm({ ...createForm, companyName: e.target.value })}
              />
            </FieldScope>
            <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
              <FieldScope>
                <Label>{t("leads.field.phone")}</Label>
                <Input
                  value={createForm.phone ?? ""}
                  onChange={(e) => setCreateForm({ ...createForm, phone: e.target.value })}
                />
              </FieldScope>
              <FieldScope>
                <Label>{t("leads.field.email")}</Label>
                <Input
                  type="email"
                  value={createForm.email ?? ""}
                  onChange={(e) => setCreateForm({ ...createForm, email: e.target.value })}
                />
              </FieldScope>
            </div>
            <FieldScope>
              <Label>{t("leads.field.source")} *</Label>
              <Select
                value={createForm.sourceCode || undefined}
                onValueChange={(v) => setCreateForm({ ...createForm, sourceCode: v })}
              >
                <SelectTrigger>
                  <SelectValue />
                </SelectTrigger>
                <SelectContent>
                  {sources.map((s) => (
                    <SelectItem key={s.code} value={s.code}>
                      {s.name}
                    </SelectItem>
                  ))}
                </SelectContent>
              </Select>
            </FieldScope>
            <FieldScope>
              <Label>{t("leads.field.segment")} *</Label>
              <Select
                value={createForm.segmentCode}
                onValueChange={(value) => setCreateForm({ ...createForm, segmentCode: value })}
              >
                <SelectTrigger>
                  <SelectValue />
                </SelectTrigger>
                <SelectContent>
                  {segments.map((segment) => (
                    <SelectItem key={segment.code} value={segment.code}>
                      {segment.name}
                    </SelectItem>
                  ))}
                </SelectContent>
              </Select>
            </FieldScope>
            <FieldScope>
              <Label htmlFor="lead-create-response-due">{t("leads.field.responseDueDate")}</Label>
              <Input
                id="lead-create-response-due"
                type="date"
                min={todayIsoDate()}
                value={createForm.responseDueDate ?? ""}
                onChange={(e) => setCreateForm({ ...createForm, responseDueDate: e.target.value })}
                aria-describedby="lead-create-response-due-help"
              />
              <p id="lead-create-response-due-help" className="text-xs text-muted-foreground">
                {t("leads.field.responseDueDateHelp")}
              </p>
            </FieldScope>
            <FieldScope>
              <Label>{t("leads.field.owner")} *</Label>
              <SearchableSelect
                value={createForm.ownerUserId ? String(createForm.ownerUserId) : ""}
                onChange={(v) => setCreateForm({ ...createForm, ownerUserId: Number(v) })}
                ariaLabel={t("leads.field.owner")}
                placeholder={t("people.select")}
                options={ownerOptions.map((person) => personOption(person, t))}
              />
            </FieldScope>
            <FieldScope>
              <Label>{t("leads.field.note")}</Label>
              <Textarea
                value={createForm.note ?? ""}
                onChange={(e) => setCreateForm({ ...createForm, note: e.target.value })}
                rows={3}
              />
            </FieldScope>
            {createError && (
              <p
                role="alert"
                className="rounded bg-destructive/10 px-3 py-2 text-xs text-destructive"
              >
                {createError}
              </p>
            )}
          </div>
          <DialogFooter className="flex-col-reverse gap-2 sm:flex-row">
            <Button variant="outline" onClick={() => setCreating(false)} disabled={saving}>
              {t("common.cancel")}
            </Button>
            <Button onClick={() => void handleCreate()} disabled={saving}>
              {saving ? "…" : t("leads.save")}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>

      {/* Detail drawer (as wide dialog) */}
      <Dialog open={!!detail || detailLoading} onOpenChange={(open) => !open && closeDetail()}>
        <DialogContent className="w-[95vw] max-w-2xl max-h-[90vh] overflow-y-auto sm:w-full">
          {detailLoading ? (
            <>
              <DialogHeader>
                <DialogTitle className="sr-only">{t("leads.detail.title")}</DialogTitle>
                <DialogDescription className="sr-only">{t("common.loading")}</DialogDescription>
              </DialogHeader>
              <PageLoading />
            </>
          ) : detail ? (
            <>
              <DialogHeader>
                <DialogTitle className="flex flex-wrap items-center gap-2">
                  {detail.name}
                  <Badge
                    variant="outline"
                    className={cn(
                      "gap-1.5 whitespace-nowrap font-medium",
                      LEAD_STATUS_STYLES[detail.status],
                    )}
                  >
                    <span
                      className={cn("h-1.5 w-1.5 rounded-full", LEAD_STATUS_DOT[detail.status])}
                    />
                    {t(`leads.status.${detail.status}`)}
                  </Badge>
                </DialogTitle>
                <DialogDescription>
                  {detail.companyName ? `${detail.companyName} · ` : ""}
                  {sourceLabelByCode.get(detail.sourceCode) ?? detail.sourceCode}
                </DialogDescription>
              </DialogHeader>

              {editing && editForm ? (
                <div className="space-y-3 rounded-lg border bg-muted/20 p-3">
                  <div className="grid gap-3 sm:grid-cols-2">
                    <FieldScope>
                      <Label>{t("leads.field.name")} *</Label>
                      <Input
                        value={editForm.name}
                        onChange={(event) => setEditForm({ ...editForm, name: event.target.value })}
                      />
                    </FieldScope>
                    <FieldScope>
                      <Label>{t("leads.field.company")}</Label>
                      <Input
                        value={editForm.companyName ?? ""}
                        onChange={(event) =>
                          setEditForm({ ...editForm, companyName: event.target.value })
                        }
                      />
                    </FieldScope>
                    <FieldScope>
                      <Label>{t("leads.field.phone")}</Label>
                      <Input
                        value={editForm.phone ?? ""}
                        onChange={(event) =>
                          setEditForm({ ...editForm, phone: event.target.value })
                        }
                      />
                    </FieldScope>
                    <FieldScope>
                      <Label>{t("leads.field.email")}</Label>
                      <Input
                        type="email"
                        value={editForm.email ?? ""}
                        onChange={(event) =>
                          setEditForm({ ...editForm, email: event.target.value })
                        }
                      />
                    </FieldScope>
                    <FieldScope>
                      <Label>{t("leads.field.source")} *</Label>
                      <Select
                        value={editForm.sourceCode}
                        onValueChange={(value) => setEditForm({ ...editForm, sourceCode: value })}
                      >
                        <SelectTrigger>
                          <SelectValue />
                        </SelectTrigger>
                        <SelectContent>
                          {sources.map((source) => (
                            <SelectItem key={source.code} value={source.code}>
                              {source.name}
                            </SelectItem>
                          ))}
                        </SelectContent>
                      </Select>
                    </FieldScope>
                    <FieldScope>
                      <Label>{t("leads.field.segment")} *</Label>
                      <Select
                        value={editForm.segmentCode}
                        onValueChange={(value) => setEditForm({ ...editForm, segmentCode: value })}
                      >
                        <SelectTrigger>
                          <SelectValue />
                        </SelectTrigger>
                        <SelectContent>
                          {segments.map((segment) => (
                            <SelectItem key={segment.code} value={segment.code}>
                              {segment.name}
                            </SelectItem>
                          ))}
                        </SelectContent>
                      </Select>
                    </FieldScope>
                    <FieldScope>
                      <Label>{t("leads.field.status")}</Label>
                      <Select
                        value={editForm.status}
                        onValueChange={(value) =>
                          setEditForm({ ...editForm, status: value as LeadStatus })
                        }
                      >
                        <SelectTrigger>
                          <SelectValue />
                        </SelectTrigger>
                        <SelectContent>
                          {STATUSES.filter((status) => status !== "Converted").map((status) => (
                            <SelectItem key={status} value={status}>
                              {t(`leads.status.${status}`)}
                            </SelectItem>
                          ))}
                        </SelectContent>
                      </Select>
                    </FieldScope>
                    <FieldScope>
                      <Label htmlFor="lead-edit-response-due">
                        {t("leads.field.responseDueDate")}
                      </Label>
                      <Input
                        id="lead-edit-response-due"
                        type="date"
                        min={todayIsoDate()}
                        value={editForm.responseDueDate ?? ""}
                        onChange={(event) =>
                          setEditForm({ ...editForm, responseDueDate: event.target.value })
                        }
                        aria-describedby="lead-edit-response-due-help"
                      />
                      <p id="lead-edit-response-due-help" className="text-xs text-muted-foreground">
                        {t("leads.field.responseDueDateHelp")}
                      </p>
                    </FieldScope>
                    <FieldScope className="sm:col-span-2">
                      <Label>{t("leads.field.note")}</Label>
                      <Textarea
                        rows={3}
                        value={editForm.note ?? ""}
                        onChange={(event) => setEditForm({ ...editForm, note: event.target.value })}
                      />
                    </FieldScope>
                  </div>
                  {editError && (
                    <p role="alert" className="text-sm text-destructive">
                      {editError}
                    </p>
                  )}
                </div>
              ) : (
                <div className="grid grid-cols-2 gap-4 text-sm">
                  <div>
                    <div className="text-xs text-muted-foreground">{t("leads.field.phone")}</div>
                    <div>{detail.phone || "—"}</div>
                  </div>
                  <div>
                    <div className="text-xs text-muted-foreground">{t("leads.field.email")}</div>
                    <div>{detail.email || "—"}</div>
                  </div>
                  <div>
                    <div className="text-xs text-muted-foreground">{t("leads.field.owner")}</div>
                    <div>{detail.ownerName || `#${detail.ownerUserId ?? "—"}`}</div>
                  </div>
                  <div>
                    <div className="text-xs text-muted-foreground">{t("leads.field.segment")}</div>
                    <div>{segmentLabelByCode.get(detail.segmentCode) ?? detail.segmentCode}</div>
                  </div>
                  <div>
                    <div className="text-xs text-muted-foreground">
                      {t("leads.field.createdAt")}
                    </div>
                    <div>{formatDateTime(detail.createdAt)}</div>
                  </div>
                  {detail.responseDueDate && (
                    <div>
                      <div className="text-xs text-muted-foreground">
                        {t("leads.field.responseDueDate")}
                      </div>
                      <div className={cn(detail.responseOverdue && "font-medium text-destructive")}>
                        {formatDate(detail.responseDueDate)}
                        {detail.responseOverdue && ` · ${t("leads.responseOverdue")}`}
                      </div>
                    </div>
                  )}
                  {detail.note && (
                    <div className="col-span-2">
                      <div className="text-xs text-muted-foreground">{t("leads.field.note")}</div>
                      <div className="whitespace-pre-wrap">{detail.note}</div>
                    </div>
                  )}
                  {detail.status === "Converted" && (
                    <div className="col-span-2 space-y-2 rounded bg-muted p-2 text-xs text-muted-foreground">
                      <div>
                        {t("leads.convert.locked")}
                        {detail.convertedCustomerId != null && (
                          <>
                            {" · "}
                            <Link
                              className="underline"
                              to={`/admin/customers?open=${detail.convertedCustomerId}`}
                            >
                              {t("leads.convert.viewCustomer")}
                            </Link>
                          </>
                        )}
                        {detail.convertedOpportunityId != null && (
                          <>
                            {" · "}
                            <Link
                              className="underline"
                              to={`/admin/opportunities/${detail.convertedOpportunityId}`}
                            >
                              {t("leads.convert.viewOpportunity")}
                            </Link>
                          </>
                        )}
                      </div>
                      {canConvert && (
                        <Button
                          size="sm"
                          variant="outline"
                          onClick={() => void handleUnconvert()}
                          disabled={unconverting}
                        >
                          {unconverting ? "…" : t("leads.unconvert.action")}
                        </Button>
                      )}
                    </div>
                  )}
                </div>
              )}

              {/* Timeline */}
              <div className="mt-4">
                <h3 className="mb-2 text-sm font-medium">{t("leads.detail.timeline")}</h3>
                {detail.activities.length === 0 ? (
                  <p className="rounded border border-dashed p-4 text-center text-xs text-muted-foreground">
                    {t("leads.detail.noActivities")}
                  </p>
                ) : (
                  <ActivityTimeline
                    locale={lang}
                    todayLabel={t("common.today")}
                    entries={detail.activities.map((a) => ({
                      id: a.id,
                      typeLabel: t(`leads.activity.${a.type}`),
                      content: leadActivityText(a.content, t),
                      createdByName: a.createdByName,
                      at: a.createdAt,
                    }))}
                  />
                )}

                {detail.status !== "Converted" && (
                  <div className="mt-3 flex flex-col gap-2 rounded border p-3">
                    <div className="flex flex-col gap-2 sm:flex-row">
                      <Select
                        value={activityType}
                        onValueChange={(v) => setActivityType(v as LeadActivityType)}
                      >
                        <SelectTrigger
                          aria-label={t("a11yUi.activityType")}
                          className="w-full sm:w-[140px]"
                        >
                          <SelectValue />
                        </SelectTrigger>
                        <SelectContent>
                          {ACTIVITY_TYPES.map((tp) => (
                            <SelectItem key={tp} value={tp}>
                              {t(`leads.activity.${tp}`)}
                            </SelectItem>
                          ))}
                        </SelectContent>
                      </Select>
                      <Textarea
                        aria-label={t("a11yUi.activityContent")}
                        value={activityContent}
                        onChange={(e) => setActivityContent(e.target.value)}
                        placeholder={t("leads.detail.activityContent")}
                        rows={2}
                        className="flex-1"
                      />
                    </div>
                    <Button
                      size="sm"
                      onClick={() => void handleAddActivity()}
                      disabled={!activityContent.trim() || addingActivity}
                    >
                      {addingActivity ? "…" : t("leads.detail.addActivity")}
                    </Button>
                  </div>
                )}
              </div>

              <DialogFooter className="flex-col-reverse gap-2 sm:flex-row-reverse sm:justify-start">
                {canManage &&
                  detail.status !== "Converted" &&
                  (editing ? (
                    <>
                      <Button onClick={() => void handleUpdate()} disabled={editSaving}>
                        <Save className="mr-1.5 h-4 w-4" />
                        {t("common.save")}
                      </Button>
                      <Button
                        variant="outline"
                        onClick={() => {
                          setEditForm(toLeadEditForm(detail));
                          setEditing(false);
                          setEditError(null);
                        }}
                      >
                        {t("common.cancel")}
                      </Button>
                    </>
                  ) : (
                    <Button variant="outline" onClick={() => setEditing(true)}>
                      <Pencil className="mr-1.5 h-4 w-4" />
                      {t("common.edit")}
                    </Button>
                  ))}
                {canConvert &&
                  detail.status !== "Converted" &&
                  detail.status !== "Junk" &&
                  detail.status !== "NotInterested" && (
                    <Button onClick={openConvertDialog}>
                      <ArrowRight className="mr-1.5 h-4 w-4" /> {t("leads.convert.button")}
                    </Button>
                  )}
                <Button variant="outline" onClick={closeDetail}>
                  {t("common.close")}
                </Button>
              </DialogFooter>
            </>
          ) : null}
        </DialogContent>
      </Dialog>

      {/* Convert confirmation */}
      <Dialog open={convertOpen} onOpenChange={setConvertOpen}>
        <DialogContent className="w-[95vw] max-w-md sm:w-full">
          <DialogHeader>
            <DialogTitle>{t("leads.convert.confirmTitle")}</DialogTitle>
            <DialogDescription>{t("leads.convert.confirmBody")}</DialogDescription>
            <p className="text-sm text-muted-foreground">{t("leads.convert.willCreate")}</p>
          </DialogHeader>

          {convertNeedsCompanyFields && (
            <div className="space-y-3 py-2">
              <p className="rounded bg-muted p-2 text-xs text-muted-foreground">
                {t("leads.convert.companyNoticeOptional")}
              </p>
              <div className="space-y-1">
                <Label className="text-xs" htmlFor="convert-taxid">
                  {t("leads.convert.field.taxId")}
                </Label>
                <Input
                  id="convert-taxid"
                  value={convertTaxId}
                  onChange={(e) => setConvertTaxId(e.target.value)}
                />
              </div>
              <div className="space-y-1">
                <Label className="text-xs" htmlFor="convert-address">
                  {t("leads.convert.field.address")}
                </Label>
                <Input
                  id="convert-address"
                  value={convertAddress}
                  onChange={(e) => setConvertAddress(e.target.value)}
                />
              </div>
              <div className="space-y-1">
                <Label className="text-xs" htmlFor="convert-representative">
                  {t("leads.convert.field.representative")}
                </Label>
                <Input
                  id="convert-representative"
                  value={convertRepresentative}
                  onChange={(e) => setConvertRepresentative(e.target.value)}
                />
              </div>
            </div>
          )}

          {duplicate && (
            <div className="space-y-2 rounded border border-warning/40 bg-warning-soft p-3 text-sm">
              <p className="text-warning-strong">
                {t("leads.convert.duplicate.found")}{" "}
                <span className="font-medium">
                  {duplicate.existingCustomerName} (#{duplicate.existingCustomerId})
                </span>
              </p>
              <div className="flex flex-wrap gap-2">
                <Button
                  size="sm"
                  onClick={() => void handleConvert(duplicate.existingCustomerId)}
                  disabled={converting}
                >
                  {t("leads.convert.duplicate.linkExisting")}
                </Button>
                <Button size="sm" variant="outline" onClick={() => setDuplicate(null)}>
                  {t("common.cancel")}
                </Button>
              </div>
            </div>
          )}

          <DialogFooter className="flex-col-reverse gap-2 sm:flex-row">
            <Button variant="outline" onClick={() => setConvertOpen(false)} disabled={converting}>
              {t("common.cancel")}
            </Button>
            <Button
              onClick={() => void handleConvert()}
              disabled={converting || duplicate !== null}
            >
              {converting ? "…" : t("leads.convert.button")}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>

      <DeletionImpactDialog
        open={deletingLead != null}
        impact={deleteImpact}
        loading={deleteImpactLoading}
        deleting={deleteBusy}
        error={deleteError}
        onOpenChange={(open) => {
          if (!open && !deleteBusy) {
            setDeletingLead(null);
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

export default AdminLeads;
