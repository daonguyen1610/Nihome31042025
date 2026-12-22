import { useUiError } from "@/hooks/useUiError";
import { getUiError } from "@/lib/apiError";
import { useRequestGuard } from "@/hooks/useRequestGuard";
import { collectLookupPages, emptyLookup } from "@/lib/pagination";
import { useDebouncedValue } from "@/hooks/useDebouncedValue";
import { FieldScope } from "@/components/ui/field-scope";
import { personOption, type PersonIdentity } from "@/lib/people";
import { useCallback, useEffect, useMemo, useState } from "react";
import { useNavigate, useSearchParams } from "react-router-dom";
import { Archive, Pencil, PenTool, Plus, RefreshCcw, Search, Trash2 } from "lucide-react";
import { ListPanel, ListTabs, PageHeader } from "@/components/admin/ListLayout";
import { PersonChip } from "@/components/admin/PersonChip";
import AdminLayout from "@/components/layout/AdminLayout";
import { useI18n } from "@/lib/i18n";
import { customerSelectOptions } from "@/lib/customerOptions";
import { datesFromContract } from "@/lib/designDossierDates";
import { cn, rowAction } from "@/lib/utils";
import { useToast } from "@/hooks/use-toast";
import { usePermissions } from "@/hooks/usePermissions";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { extractApiError } from "@/lib/apiError";
import { PageLoading, PageError } from "@/components/PageState";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { Textarea } from "@/components/ui/textarea";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import { SearchableSelect } from "@/components/ui/searchable-select";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import {
  adminApi,
  DESIGN_PROJECT_STAGES,
  DESIGN_PROJECT_STATUSES,
  type CreateDesignProjectRequest,
  type CustomerResponse,
  type DesignProjectListItemResponse,
  type OperationalProjectListItemResponse,
  type DesignProjectListParams,
  type DesignProjectResponse,
  type DesignProjectStage,
  type DesignProjectStatus,
  type UpdateDesignProjectRequest,
  type ContractResponse,
  type DeletionImpactResponse,
} from "@/services/adminApi";
import { DeletionImpactDialog } from "@/components/admin/DeletionImpactDialog";
import { formatDate as formatDateInZone } from "@/lib/displaySettings";
import { groupNumber } from "@/lib/numberFormat";

import {
  DESIGN_STAGE_BADGE as STAGE_BADGE,
  DESIGN_STATUS_BADGE as STATUS_BADGE,
} from "@/lib/designStatusStyles";

// ------------------------------- helpers -------------------------------

const formatDate = (iso?: string | null, lang: string = "vi"): string => {
  if (!iso) return "—";
  try {
    return formatDateInZone(iso, lang);
  } catch {
    return iso;
  }
};

const toDateInputValue = (iso?: string | null) => (iso ? iso.slice(0, 10) : "");

/** Turn a YYYY-MM-DD input into `${YYYY-MM-DD}T00:00:00.000Z`. Keeps the
 * chosen local calendar date intact across the UTC+7 boundary. */
const toUtcMidnight = (yyyyMmDd: string): string => (yyyyMmDd ? `${yyyyMmDd}T00:00:00.000Z` : "");

const emptyForm = (): UpdateDesignProjectRequest => ({
  name: "",
  customerId: 0,
  operationalProjectId: null,
  contractId: null,
  projectManagerUserId: null,
  designLeadUserId: null,
  startDate: null,
  deadline: null,
  note: "",
  status: "Active",
});

interface UserOption extends PersonIdentity {
  id: number;
  fullName: string;
}

// -------------------------------- page ---------------------------------

const AdminDesignProjects = () => {
  const uiError = useUiError();
  const { t, lang } = useI18n();
  const { toast } = useToast();
  const { has } = usePermissions();
  const navigate = useNavigate();
  const [searchParams] = useSearchParams();
  const canManage = has(ADMIN_PERMS.designProjectsManage);
  const canClose = has(ADMIN_PERMS.designProjectsClose);
  const canHardDelete = canManage && has(ADMIN_PERMS.designRecordsHardDelete);
  const canCreate =
    canManage && has(ADMIN_PERMS.operationalProjectsManage) && has(ADMIN_PERMS.opportunitiesManage);
  const canPickUser = has(ADMIN_PERMS.peopleDirectory);
  const canViewCustomers = has(ADMIN_PERMS.customers);
  const canViewContracts = has(ADMIN_PERMS.contracts);

  // list state
  const [rows, setRows] = useState<DesignProjectListItemResponse[]>([]);
  const [total, setTotal] = useState(0);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  // filters
  const [search, setSearch] = useState("");
  const settledSearch = useDebouncedValue(search);
  const [customerId, setCustomerId] = useState<number | null>(() => {
    const value = Number(searchParams.get("customerId"));
    return Number.isInteger(value) && value > 0 ? value : null;
  });
  const [pmId, setPmId] = useState<number | null>(null);
  const [leadId, setLeadId] = useState<number | null>(null);
  const [stage, setStage] = useState<DesignProjectStage | "">("");
  const [status, setStatus] = useState<DesignProjectStatus | "">("");
  const [page, setPage] = useState(1);
  const pageSize = 20;

  // lookups
  const [customers, setCustomers] = useState<CustomerResponse[]>([]);
  const [contracts, setContracts] = useState<ContractResponse[]>([]);
  // Projects the caller can see; a design flow always belongs to one.
  const [projects, setProjects] = useState<OperationalProjectListItemResponse[]>([]);
  const [users, setUsers] = useState<UserOption[]>([]);

  useEffect(() => {
    let cancelled = false;
    (async () => {
      try {
        const [custResp, ctrResp] = await Promise.all([
          canViewCustomers
            ? collectLookupPages((page) => adminApi.listCustomers({ pageSize: 200, page })).catch(
                emptyLookup,
              )
            : emptyLookup(),
          canViewContracts
            ? collectLookupPages((page) => adminApi.listContracts({ pageSize: 200, page })).catch(
                emptyLookup,
              )
            : emptyLookup(),
        ]);
        if (cancelled) return;
        setCustomers(custResp.data.items ?? []);
        setContracts(ctrResp.data.items ?? []);
        try {
          const { data } = await collectLookupPages((page) =>
            adminApi.listOperationalProjects({ pageSize: 100, page }),
          );
          if (!cancelled) setProjects(data.items ?? []);
        } catch {
          // no project access — the server explains the requirement on save
        }
        if (canPickUser) {
          try {
            const { data } = await adminApi.getPeopleDirectory();
            if (!cancelled) {
              setUsers(
                (data.items ?? []).map((u) => ({
                  ...u,
                  id: u.id,
                  fullName: u.fullName ?? u.email ?? `#${u.id}`,
                })),
              );
            }
          } catch {
            // no permission — dropdowns stay hidden
          }
        }
      } catch {
        // non-fatal; filters fall back to empty lists
      }
    })();
    return () => {
      cancelled = true;
    };
  }, [canPickUser, canViewCustomers, canViewContracts]);

  const startListRequest = useRequestGuard();
  const fetchList = useCallback(async () => {
    const isCurrent = startListRequest();
    setLoading(true);
    setError(null);
    try {
      const params: DesignProjectListParams = { page, pageSize };
      if (settledSearch.trim()) params.search = settledSearch.trim();
      if (customerId != null) params.customerId = customerId;
      if (pmId != null) params.projectManagerUserId = pmId;
      if (leadId != null) params.designLeadUserId = leadId;
      if (stage) params.stage = stage;
      if (status) params.status = status;
      const { data } = await adminApi.listDesignProjects(params);
      if (!isCurrent()) return;
      setRows(data.items ?? []);
      setTotal(data.total ?? 0);
    } catch (err) {
      if (!isCurrent()) return;
      setError(uiError(err));
      toast({
        title: t("common.error"),
        description: uiError(err),
        variant: "destructive",
      });
    } finally {
      if (isCurrent()) setLoading(false);
    }
  }, [
    startListRequest,
    page,
    settledSearch,
    customerId,
    pmId,
    leadId,
    stage,
    status,
    uiError,
    toast,
    t,
  ]);

  useEffect(() => {
    void fetchList();
  }, [fetchList]);

  const totalPages = Math.max(1, Math.ceil(total / pageSize));

  const hasActiveFilter =
    search.trim().length > 0 ||
    customerId != null ||
    pmId != null ||
    leadId != null ||
    stage !== "" ||
    status !== "";

  // Roles without customer access (Design Lead) still see the customer of the
  // projects they belong to, so picking a project fills a readable customer.
  const customerOptions = useMemo(() => {
    const options = customerSelectOptions(customers, t("customers.field.taxId"));
    const known = new Set(options.map((option) => option.value));
    for (const project of projects) {
      const value = String(project.customerId);
      if (!known.has(value)) {
        known.add(value);
        options.push({ value, label: project.customerName });
      }
    }
    return options;
  }, [customers, projects, t]);
  const userOptions = useMemo(() => users.map((u) => personOption(u, t)), [users, t]);

  const openDetail = (id: number) => navigate(`/admin/design-projects/${id}`);

  const [filtersOpen, setFiltersOpen] = useState(customerId != null);
  const filterCount = [status, customerId, pmId, leadId].filter(
    (value) => value !== "" && value != null,
  ).length;

  const resetFilters = () => {
    setSearch("");
    setCustomerId(null);
    setPmId(null);
    setLeadId(null);
    setStage("");
    setStatus("");
    setPage(1);
  };

  // -------- create / edit dialog --------
  const [dialogOpen, setDialogOpen] = useState(false);
  const [editingDetail, setEditingDetail] = useState<DesignProjectResponse | null>(null);
  const [form, setForm] = useState<UpdateDesignProjectRequest>(emptyForm());
  const [saving, setSaving] = useState(false);
  const [formError, setFormError] = useState<string | null>(null);
  const isEdit = !!editingDetail;
  const needsProject = !!editingDetail && editingDetail.operationalProjectId == null;

  // A filtered unique index on DesignProject.ContractId allows exactly one design
  // project per contract, and a contract spawns its own when it moves to
  // InProgress. So a contract that already has one must drop out of the picker —
  // whatever its status, since the index does not care about status.
  //
  // The currently selected contract is kept so editing an existing project does
  // not silently clear its own contract.
  //
  // Declared after `form` on purpose: the dependency array reads form.contractId
  // during render, so sitting above the useState threw before initialisation and
  // blanked the page.
  // Only the customer's own contracts carry design scope (never a supplier purchase
  // order), narrowed to the chosen customer like the project picker below.
  const selectableContracts = useMemo(
    () =>
      contracts.filter(
        (c) =>
          c.id === form.contractId ||
          (c.designProjectId == null &&
            c.direction === "Upstream" &&
            (!form.customerId || c.customerId === form.customerId)),
      ),
    [contracts, form.contractId, form.customerId],
  );
  // With a contract chosen the project comes from that contract; without one
  // (design first, contract later) the user picks the project directly.
  const selectedContract = contracts.find((c) => c.id === form.contractId);
  const projectFromContract = selectedContract?.operationalProjectId ?? null;
  const projectOptions = useMemo(
    () =>
      projects
        .filter((p) => !form.customerId || p.customerId === form.customerId)
        .map((p) => ({ value: String(p.id), label: `${p.code} · ${p.name}` })),
    [projects, form.customerId],
  );
  const contractOptions = useMemo(() => {
    const options = selectableContracts.map((c) => {
      const project = c.operationalProjectCode
        ? [c.operationalProjectCode, c.operationalProjectName].filter(Boolean).join(" · ")
        : null;
      return {
        value: String(c.id),
        label: c.contractNumber,
        // A second line, so the customer and project are read in full, not cut off.
        hint: [c.customerName, project].filter(Boolean).join(" — ") || undefined,
      };
    });
    // Staff without the contract list still see, and keep, the contract already linked.
    if (
      editingDetail?.contractId != null &&
      !selectableContracts.some((c) => c.id === editingDetail.contractId)
    ) {
      options.unshift({
        value: String(editingDetail.contractId),
        label: editingDetail.contractNumber ?? "",
        hint: undefined,
      });
    }
    return options;
  }, [selectableContracts, editingDetail]);

  const openCreate = () => {
    setEditingDetail(null);
    setForm(emptyForm());
    setFormError(null);
    setDialogOpen(true);
  };

  const openEdit = async (id: number) => {
    setSaving(true);
    try {
      const { data } = await adminApi.getDesignProject(id);
      setEditingDetail(data);
      setForm({
        name: data.name,
        customerId: data.customerId,
        operationalProjectId: data.operationalProjectId ?? null,
        contractId: data.contractId ?? null,
        projectManagerUserId: data.projectManagerUserId ?? null,
        designLeadUserId: data.designLeadUserId ?? null,
        startDate: data.startDate ?? null,
        deadline: data.deadline ?? null,
        note: data.note ?? "",
        status: data.status,
      });
      setFormError(null);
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

  const submitForm = async () => {
    setFormError(null);
    if (!form.name.trim()) {
      setFormError(t("designProjects.form.nameRequired"));
      return;
    }
    if (!form.customerId) {
      setFormError(t("designProjects.form.customerRequired"));
      return;
    }
    if (!isEdit && !form.operationalProjectId && !projectFromContract) {
      setFormError(t("designProjects.form.projectRequired"));
      return;
    }
    if (form.startDate && form.deadline && form.deadline < form.startDate) {
      setFormError(t("designProjects.form.deadlineBeforeStart"));
      return;
    }
    setSaving(true);
    try {
      if (isEdit) {
        const payload: UpdateDesignProjectRequest = {
          name: form.name.trim(),
          customerId: form.customerId,
          // A dossier with no Project can be attached once; an attached one is never moved.
          operationalProjectId: needsProject ? (form.operationalProjectId ?? undefined) : undefined,
          contractId: form.contractId ?? null,
          projectManagerUserId: form.projectManagerUserId ?? null,
          designLeadUserId: form.designLeadUserId ?? null,
          startDate: form.startDate || null,
          deadline: form.deadline || null,
          note: form.note?.trim() || null,
          status: form.status,
        };
        await adminApi.updateDesignProject(editingDetail!.id, payload);
        toast({ title: t("designProjects.updated") });
      } else {
        const payload: CreateDesignProjectRequest = {
          name: form.name.trim(),
          customerId: form.customerId,
          operationalProjectId: form.operationalProjectId ?? projectFromContract,
          contractId: form.contractId ?? null,
          projectManagerUserId: form.projectManagerUserId ?? null,
          designLeadUserId: form.designLeadUserId ?? null,
          startDate: form.startDate || null,
          deadline: form.deadline || null,
          note: form.note?.trim() || null,
        };
        await adminApi.createDesignProject(payload);
        toast({ title: t("designProjects.created") });
      }
      setDialogOpen(false);
      setEditingDetail(null);
      await fetchList();
    } catch (err) {
      const status = (err as { response?: { status?: number } }).response?.status;
      if (status === 409) {
        // Two people can still race past the filtered picker. Point at the project
        // that won instead of surfacing a raw conflict.
        const taken = contracts.find((c) => c.id === form.contractId);
        toast({
          title: t("designProjects.error.contractTaken"),
          description: taken?.designProjectCode ?? undefined,
          variant: "destructive",
        });
        if (taken?.designProjectId != null) {
          setDialogOpen(false);
          navigate(`/admin/design-projects/${taken.designProjectId}`);
        }
        return;
      }
      setFormError(uiError(err));
    } finally {
      setSaving(false);
    }
  };

  // -------- close a dossier (dossiers are never deleted) --------
  const [closing, setClosing] = useState<DesignProjectListItemResponse | null>(null);
  const [closeReason, setCloseReason] = useState("");
  const [closeBusy, setCloseBusy] = useState(false);
  const [closeError, setCloseError] = useState<string | null>(null);

  const openClose = (project: DesignProjectListItemResponse) => {
    setClosing(project);
    setCloseReason("");
    setCloseError(null);
  };

  const confirmClose = async () => {
    if (!closing) return;
    setCloseBusy(true);
    setCloseError(null);
    try {
      await adminApi.closeDesignProject(closing.id, closeReason.trim());
      toast({ title: t("designProjects.close.done") });
      setClosing(null);
      await fetchList();
    } catch (err) {
      setCloseError(uiError(err));
    } finally {
      setCloseBusy(false);
    }
  };

  // -------- permanent delete (impact preview, typed confirmation) --------
  const [deleting, setDeleting] = useState<DesignProjectListItemResponse | null>(null);
  const [deleteImpact, setDeleteImpact] = useState<DeletionImpactResponse | null>(null);
  const [deleteImpactLoading, setDeleteImpactLoading] = useState(false);
  const [deleteBusy, setDeleteBusy] = useState(false);
  const [deleteError, setDeleteError] = useState<string | null>(null);
  const showDeleteBlocked = () =>
    toast({ title: t("designProjects.delete.blocked"), variant: "destructive" });

  const openDelete = async (project: DesignProjectListItemResponse) => {
    setDeleting(project);
    setDeleteImpact(null);
    setDeleteError(null);
    setDeleteImpactLoading(true);
    try {
      const response = await adminApi.getDesignProjectDeletionImpact(project.id);
      setDeleteImpact(response.data);
    } catch (err) {
      setDeleteError(uiError(err));
    } finally {
      setDeleteImpactLoading(false);
    }
  };
  const confirmDelete = async (confirmation: string) => {
    if (!deleting || !deleteImpact) return null;
    setDeleteBusy(true);
    setDeleteError(null);
    try {
      const response = await adminApi.deleteDesignProject(deleting.id, {
        planToken: deleteImpact.planToken,
        confirmation,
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
    setDeleting(null);
    setDeleteImpact(null);
    toast({ title: t("designProjects.delete.done") });
    await fetchList();
  };
  // ----------------------------- render -----------------------------

  return (
    <AdminLayout>
      <div className="space-y-4">
        <PageHeader
          title={t("designProjects.title")}
          count={loading || error ? undefined : total}
          description={t("designProjects.subtitle")}
          actions={
            canCreate ? (
              <Button onClick={openCreate}>
                <Plus className="mr-1 h-4 w-4" />
                {t("designProjects.new")}
              </Button>
            ) : null
          }
        />

        <ListTabs<DesignProjectStage | "">
          label={t("designProjects.field.stage")}
          value={stage}
          onChange={(next) => {
            setStage(next);
            setPage(1);
          }}
          tabs={[
            { value: "", label: t("designProjects.filter.allStages") },
            ...DESIGN_PROJECT_STAGES.map((value) => ({
              value,
              label: t(`designProjects.stage.${value}`),
            })),
          ]}
        />

        <ListPanel
          search={
            <div className="relative">
              <Search className="pointer-events-none absolute left-2.5 top-1/2 h-4 w-4 -translate-y-1/2 text-muted-foreground" />
              <Input
                className="pl-8"
                value={search}
                onChange={(e) => {
                  setSearch(e.target.value);
                  setPage(1);
                }}
                aria-label={t("designProjects.filter.search")}
                placeholder={t("designProjects.filter.search")}
              />
            </div>
          }
          filtersOpen={filtersOpen}
          onFiltersOpenChange={setFiltersOpen}
          filterCount={filterCount}
          onClear={hasActiveFilter ? resetFilters : undefined}
          tools={
            <Button
              variant="outline"
              size="icon"
              onClick={() => void fetchList()}
              disabled={loading}
              aria-label={t("common.refresh")}
              title={t("common.refresh")}
            >
              <RefreshCcw className={cn("h-4 w-4", loading && "animate-spin")} />
            </Button>
          }
          filters={
            <>
              <FieldScope>
                <Label className="text-xs">{t("designProjects.field.status")}</Label>
                <Select
                  value={status}
                  onValueChange={(v) => {
                    setStatus(v === "__all__" ? "" : (v as DesignProjectStatus));
                    setPage(1);
                  }}
                >
                  <SelectTrigger className="mt-1 h-9">
                    <SelectValue placeholder={t("designProjects.filter.allStatuses")} />
                  </SelectTrigger>
                  <SelectContent>
                    <SelectItem value="__all__">
                      {t("designProjects.filter.allStatuses")}
                    </SelectItem>
                    {DESIGN_PROJECT_STATUSES.map((s) => (
                      <SelectItem key={s} value={s}>
                        {t(`designProjects.status.${s}`)}
                      </SelectItem>
                    ))}
                  </SelectContent>
                </Select>
              </FieldScope>
              {customerOptions.length > 0 ? (
                <FieldScope>
                  <Label className="text-xs">{t("designProjects.field.customer")}</Label>
                  <SearchableSelect
                    className="mt-1"
                    value={customerId != null ? String(customerId) : ""}
                    onChange={(v) => {
                      setCustomerId(v ? Number(v) : null);
                      setPage(1);
                    }}
                    options={[
                      { value: "", label: t("designProjects.filter.allCustomers") },
                      ...customerOptions,
                    ]}
                    placeholder={t("designProjects.filter.allCustomers")}
                    searchPlaceholder={t("customers.picker.search")}
                  />
                </FieldScope>
              ) : null}
              {canPickUser && userOptions.length > 0 ? (
                <>
                  <FieldScope>
                    <Label className="text-xs">{t("designProjects.field.pm")}</Label>
                    <SearchableSelect
                      ariaLabel={t("designProjects.field.pm")}
                      className="mt-1"
                      value={pmId != null ? String(pmId) : ""}
                      onChange={(v) => {
                        setPmId(v ? Number(v) : null);
                        setPage(1);
                      }}
                      options={[
                        { value: "", label: t("designProjects.filter.allPms") },
                        ...userOptions,
                      ]}
                      placeholder={t("designProjects.filter.allPms")}
                    />
                  </FieldScope>
                  <FieldScope>
                    <Label className="text-xs">{t("designProjects.field.designLead")}</Label>
                    <SearchableSelect
                      ariaLabel={t("designProjects.field.designLead")}
                      className="mt-1"
                      value={leadId != null ? String(leadId) : ""}
                      onChange={(v) => {
                        setLeadId(v ? Number(v) : null);
                        setPage(1);
                      }}
                      options={[
                        { value: "", label: t("designProjects.filter.allLeads") },
                        ...userOptions,
                      ]}
                      placeholder={t("designProjects.filter.allLeads")}
                    />
                  </FieldScope>
                </>
              ) : null}
            </>
          }
        >
          {loading ? (
            <PageLoading />
          ) : error ? (
            <PageError message={error} onRetry={() => void fetchList()} />
          ) : rows.length === 0 ? (
            <div className="p-10 text-center text-sm text-muted-foreground">
              <p>
                {hasActiveFilter ? t("designProjects.emptyFiltered") : t("designProjects.empty")}
              </p>
              {hasActiveFilter ? (
                <Button variant="outline" size="sm" className="mt-3" onClick={resetFilters}>
                  {t("common.reset")}
                </Button>
              ) : null}
            </div>
          ) : (
            <>
              {/* Mobile / tablet card view */}
              <div className="grid grid-cols-[minmax(0,1fr)] gap-3 p-3 xl:hidden">
                {rows.map((r) => {
                  const open = r.status !== "Cancelled";
                  const closable = canClose && open && r.status !== "Completed";
                  return (
                    <article
                      key={r.id}
                      className="cursor-pointer rounded-lg border bg-card p-3 hover:bg-muted/70"
                      onClick={() => openDetail(r.id)}
                    >
                      <header className="flex items-start justify-between gap-2">
                        <div className="flex min-w-0 items-start gap-2">
                          <div className="min-w-0">
                            <h3 className="break-words text-sm font-semibold leading-tight">
                              {r.name}
                            </h3>
                            <p className="mt-0.5 text-xs text-muted-foreground">
                              {r.projectCode}
                              {r.customerName ? ` · ${r.customerName}` : ""}
                            </p>
                          </div>
                        </div>
                        <div className="flex flex-col items-end gap-1">
                          <Badge
                            variant="outline"
                            className={cn("whitespace-nowrap", STAGE_BADGE[r.currentStage])}
                          >
                            {t(`designProjects.stage.${r.currentStage}`)}
                          </Badge>
                          <Badge
                            variant="outline"
                            className={cn("whitespace-nowrap", STATUS_BADGE[r.status])}
                          >
                            {t(`designProjects.status.${r.status}`)}
                          </Badge>
                        </div>
                      </header>
                      <dl className="mt-2 grid grid-cols-2 gap-2 text-xs">
                        <div>
                          <dt className="text-muted-foreground">{t("designProjects.field.pm")}</dt>
                          <dd className="font-medium">{r.projectManagerName ?? "—"}</dd>
                        </div>
                        <div>
                          <dt className="text-muted-foreground">
                            {t("designProjects.field.designLead")}
                          </dt>
                          <dd className="font-medium">{r.designLeadName ?? "—"}</dd>
                        </div>
                        <div>
                          <dt className="text-muted-foreground">
                            {t("designProjects.field.startDate")}
                          </dt>
                          <dd className="font-medium">{formatDate(r.startDate, lang)}</dd>
                        </div>
                        <div>
                          <dt className="text-muted-foreground">
                            {t("designProjects.field.deadline")}
                          </dt>
                          <dd className="font-medium">{formatDate(r.deadline, lang)}</dd>
                        </div>
                      </dl>
                      <div
                        className="mt-2 flex flex-wrap justify-end gap-1.5"
                        onClick={(e) => e.stopPropagation()}
                      >
                        {canManage && open ? (
                          <Button variant="ghost" size="sm" onClick={() => void openEdit(r.id)}>
                            <Pencil className="mr-1 h-3.5 w-3.5" />
                            {t("common.edit")}
                          </Button>
                        ) : null}
                        {closable ? (
                          <Button variant="ghost" size="sm" onClick={() => openClose(r)}>
                            <Archive className="mr-1 h-3.5 w-3.5" />
                            {t("designProjects.close.action")}
                          </Button>
                        ) : null}
                        <Button
                          variant="ghost"
                          size="sm"
                          aria-disabled={!canHardDelete}
                          className={cn(!canHardDelete && "opacity-60")}
                          onClick={() => (canHardDelete ? void openDelete(r) : showDeleteBlocked())}
                        >
                          <Trash2 className="mr-1 h-3.5 w-3.5" />
                          {t("designProjects.delete.action")}
                        </Button>
                      </div>
                    </article>
                  );
                })}
              </div>

              {/* Desktop table */}
              <div className="hidden overflow-x-auto xl:block">
                <table className="w-full divide-y text-sm">
                  <thead className="bg-workspace/65 text-left text-xs text-muted-foreground">
                    <tr>
                      <th className="whitespace-nowrap py-2.5 pl-3 pr-2 font-medium">
                        {t("designProjects.field.code")}
                      </th>
                      <th className="whitespace-nowrap px-2 py-2.5 font-medium">
                        {t("designProjects.field.name")}
                      </th>
                      <th className="whitespace-nowrap px-2 py-2.5 font-medium">
                        {t("designProjects.field.customer")}
                      </th>
                      <th className="whitespace-nowrap px-2 py-2.5 font-medium">
                        {t("designProjects.field.pm")}
                      </th>
                      <th className="whitespace-nowrap px-2 py-2.5 font-medium">
                        {t("designProjects.field.stage")}
                      </th>
                      <th className="whitespace-nowrap px-2 py-2.5 font-medium">
                        {t("designProjects.field.status")}
                      </th>
                      <th className="whitespace-nowrap px-2 py-2.5 font-medium">
                        {t("designProjects.field.deadline")}
                      </th>
                      <th className="whitespace-nowrap py-2.5 pl-1 pr-2 text-right font-medium">
                        {t("common.actions")}
                      </th>
                    </tr>
                  </thead>
                  <tbody className="divide-y divide-border/80">
                    {rows.map((r) => {
                      const open = r.status !== "Cancelled";
                      const closable = canClose && open && r.status !== "Completed";
                      return (
                        <tr
                          key={r.id}
                          className="cursor-pointer transition-colors hover:bg-workspace/50"
                          {...rowAction(() => openDetail(r.id))}
                        >
                          <td className="whitespace-nowrap py-2.5 pl-3 pr-2">
                            <span className="inline-flex rounded-md border border-indigo/30 bg-indigo/10 px-2 py-0.5 font-mono text-[11px] font-medium text-indigo">
                              {r.projectCode}
                            </span>
                          </td>
                          <td className="max-w-[165px] px-2 py-2.5 text-[13px] font-medium text-foreground">
                            <div className="flex items-center gap-1.5">
                              <PenTool className="h-3.5 w-3.5 shrink-0 text-indigo/80" />
                              <span className="truncate" title={r.name}>
                                {r.name}
                              </span>
                            </div>
                          </td>
                          <td
                            className="max-w-[130px] truncate px-2 py-2.5 text-[13px] text-muted-foreground"
                            title={r.customerName ?? undefined}
                          >
                            {r.customerName ?? "—"}
                          </td>
                          <td className="max-w-[125px] whitespace-nowrap px-2 py-2.5 text-xs text-foreground/85">
                            <PersonChip
                              name={r.projectManagerName}
                              size="xs"
                              className="max-w-[120px]"
                            />
                          </td>
                          <td className="whitespace-nowrap px-2 py-2.5">
                            <Badge
                              variant="outline"
                              className={cn("whitespace-nowrap", STAGE_BADGE[r.currentStage])}
                            >
                              {t(`designProjects.stage.${r.currentStage}`)}
                            </Badge>
                          </td>
                          <td className="whitespace-nowrap px-2 py-2.5">
                            <Badge
                              variant="outline"
                              className={cn("whitespace-nowrap", STATUS_BADGE[r.status])}
                            >
                              {t(`designProjects.status.${r.status}`)}
                            </Badge>
                          </td>
                          <td className="whitespace-nowrap px-2 py-2.5 font-mono text-[11px] tabular-nums text-foreground">
                            {formatDate(r.deadline, lang)}
                          </td>
                          <td
                            className="whitespace-nowrap py-2 pl-1 pr-2"
                            onClick={(e) => e.stopPropagation()}
                          >
                            <div className="row-actions-reveal flex justify-end gap-0.5">
                              {canManage && open ? (
                                <Button
                                  aria-label={t("common.edit")}
                                  title={t("common.edit")}
                                  variant="ghost"
                                  size="icon"
                                  className="h-8 w-8"
                                  onClick={() => void openEdit(r.id)}
                                >
                                  <Pencil className="h-4 w-4" />
                                </Button>
                              ) : null}
                              {closable ? (
                                <Button
                                  aria-label={t("designProjects.close.action")}
                                  title={t("designProjects.close.action")}
                                  variant="ghost"
                                  size="icon"
                                  className="h-8 w-8"
                                  onClick={() => openClose(r)}
                                >
                                  <Archive className="h-4 w-4" />
                                </Button>
                              ) : null}
                              <Button
                                aria-label={t("designProjects.delete.action")}
                                title={t("designProjects.delete.action")}
                                variant="ghost"
                                size="icon"
                                aria-disabled={!canHardDelete}
                                className={cn("h-8 w-8", !canHardDelete && "opacity-60")}
                                onClick={() =>
                                  canHardDelete ? void openDelete(r) : showDeleteBlocked()
                                }
                              >
                                <Trash2 className="h-4 w-4" />
                              </Button>
                            </div>
                          </td>
                        </tr>
                      );
                    })}
                  </tbody>
                </table>
              </div>

              {totalPages > 1 ? (
                <div className="flex items-center justify-between border-t p-3 text-sm text-muted-foreground">
                  <span>
                    {t("designProjects.paginationLabel")
                      .replace("{page}", groupNumber(page))
                      .replace("{totalPages}", groupNumber(totalPages))}
                  </span>
                  <div className="flex gap-1">
                    <Button
                      variant="outline"
                      size="sm"
                      onClick={() => setPage((p) => Math.max(1, p - 1))}
                      disabled={page <= 1}
                    >
                      {t("common.prev")}
                    </Button>
                    <Button
                      variant="outline"
                      size="sm"
                      onClick={() => setPage((p) => Math.min(totalPages, p + 1))}
                      disabled={page >= totalPages}
                    >
                      {t("common.next")}
                    </Button>
                  </div>
                </div>
              ) : null}
            </>
          )}
        </ListPanel>
      </div>

      {/* Create / edit dialog */}
      <Dialog open={dialogOpen} onOpenChange={setDialogOpen}>
        <DialogContent className="max-h-[90vh] w-[95vw] max-w-2xl overflow-y-auto sm:w-full">
          <DialogHeader>
            <DialogTitle>{isEdit ? t("designProjects.edit") : t("designProjects.new")}</DialogTitle>
            <DialogDescription>{t("designProjects.form.createHint")}</DialogDescription>
          </DialogHeader>
          {/* Fields shrink with the dialog, so a long value never pushes it off screen. */}
          <div className="grid min-w-0 gap-3 md:grid-cols-2 [&>*]:min-w-0">
            <FieldScope className="md:col-span-2">
              <Label>{t("designProjects.field.name")}</Label>
              <Input
                value={form.name}
                onChange={(e) => setForm((f) => ({ ...f, name: e.target.value }))}
                autoFocus
              />
            </FieldScope>
            <FieldScope className="md:col-span-2">
              <Label>{t("designProjects.field.customer")}</Label>
              <SearchableSelect
                className="mt-1"
                value={form.customerId ? String(form.customerId) : ""}
                onChange={(v) =>
                  setForm((f) => {
                    const customerId = v ? Number(v) : 0;
                    const contract = contracts.find((c) => c.id === f.contractId);
                    const project = projects.find((p) => p.id === f.operationalProjectId);
                    // A contract or project of another customer no longer fits.
                    const keepsContract =
                      !contract || !customerId || contract.customerId === customerId;
                    const keepsProject =
                      !project || !customerId || project.customerId === customerId;
                    return {
                      ...f,
                      customerId,
                      contractId: keepsContract ? f.contractId : null,
                      operationalProjectId: keepsProject ? f.operationalProjectId : null,
                    };
                  })
                }
                options={customerOptions}
                searchPlaceholder={t("customers.picker.search")}
                placeholder={t("designProjects.field.customer")}
              />
            </FieldScope>
            <FieldScope className="md:col-span-2">
              <Label>{t("designProjects.field.contract")}</Label>
              <SearchableSelect
                className="mt-1"
                value={form.contractId != null ? String(form.contractId) : ""}
                onChange={(v) =>
                  setForm((f) => {
                    const contract = v ? contracts.find((c) => c.id === Number(v)) : undefined;
                    const previous = contracts.find((c) => c.id === f.contractId);
                    return {
                      ...f,
                      contractId: v ? Number(v) : null,
                      // The contract decides the customer and the project.
                      customerId: contract?.customerId ?? f.customerId,
                      operationalProjectId: v ? null : f.operationalProjectId,
                      // Its dates replace empty ones and those of the contract chosen before;
                      // typed dates stay (NICON feedback row 33).
                      ...datesFromContract(f, previous, contract),
                    };
                  })
                }
                options={[
                  { value: "", label: t("designProjects.form.contractNone") },
                  ...contractOptions,
                ]}
                searchPlaceholder={t("designProjects.form.contractSearch")}
                placeholder={t("designProjects.form.contractNone")}
              />
            </FieldScope>
            {(!isEdit || needsProject) && (
              <FieldScope
                className="md:col-span-2"
                data-testid="design-project-operational-project"
              >
                <Label>
                  {t("designProjects.field.operationalProject")}
                  {!isEdit && " *"}
                </Label>
                {projectFromContract ? (
                  <p className="mt-1 text-sm text-muted-foreground">
                    {t("designProjects.form.projectFromContract", {
                      // Code and name, so the chosen contract reads in full next to its number.
                      project: (() => {
                        const project = projects.find((p) => p.id === projectFromContract);
                        return project
                          ? `${project.code} · ${project.name}`
                          : `#${projectFromContract}`;
                      })(),
                    })}
                  </p>
                ) : (
                  <>
                    <SearchableSelect
                      className="mt-1"
                      value={
                        form.operationalProjectId != null ? String(form.operationalProjectId) : ""
                      }
                      onChange={(v) => {
                        const project = projects.find((p) => p.id === Number(v));
                        setFormError(null);
                        setForm((f) => ({
                          ...f,
                          operationalProjectId: v ? Number(v) : null,
                          customerId: f.customerId || project?.customerId || 0,
                        }));
                      }}
                      options={projectOptions}
                      placeholder={t("designProjects.form.projectPlaceholder")}
                    />
                    <p className="mt-1 text-xs text-muted-foreground">
                      {projectOptions.length === 0
                        ? t("designProjects.form.noProjects")
                        : isEdit
                          ? t("designProjects.form.attachProjectHint")
                          : t("designProjects.form.projectHint")}
                    </p>
                  </>
                )}
              </FieldScope>
            )}
            {canPickUser ? (
              <>
                <FieldScope>
                  <Label>{t("designProjects.field.pm")}</Label>
                  <SearchableSelect
                    ariaLabel={t("designProjects.field.pm")}
                    className="mt-1"
                    value={
                      form.projectManagerUserId != null ? String(form.projectManagerUserId) : ""
                    }
                    onChange={(v) =>
                      setForm((f) => ({ ...f, projectManagerUserId: v ? Number(v) : null }))
                    }
                    options={[
                      { value: "", label: t("designProjects.form.designManagerNone") },
                      ...userOptions,
                    ]}
                    placeholder={t("designProjects.form.designManagerNone")}
                  />
                </FieldScope>
                <FieldScope>
                  <Label>{t("designProjects.field.designLead")}</Label>
                  <SearchableSelect
                    ariaLabel={t("designProjects.field.designLead")}
                    className="mt-1"
                    value={form.designLeadUserId != null ? String(form.designLeadUserId) : ""}
                    onChange={(v) =>
                      setForm((f) => ({ ...f, designLeadUserId: v ? Number(v) : null }))
                    }
                    options={[
                      { value: "", label: t("designProjects.form.leadNone") },
                      ...userOptions,
                    ]}
                    placeholder={t("designProjects.form.leadNone")}
                  />
                </FieldScope>
              </>
            ) : null}
            {selectedContract && (selectedContract.startDate || selectedContract.endDate) && (
              <p className="text-xs text-muted-foreground md:col-span-2">
                {t("designProjects.form.datesFromContract", {
                  code: selectedContract.contractNumber,
                })}
              </p>
            )}
            <FieldScope>
              <Label>{t("designProjects.field.startDate")}</Label>
              <Input
                type="date"
                value={toDateInputValue(form.startDate)}
                onChange={(e) =>
                  setForm((f) => ({ ...f, startDate: toUtcMidnight(e.target.value) || null }))
                }
              />
            </FieldScope>
            <FieldScope>
              <Label>{t("designProjects.field.deadline")}</Label>
              <Input
                type="date"
                value={toDateInputValue(form.deadline)}
                onChange={(e) =>
                  setForm((f) => ({ ...f, deadline: toUtcMidnight(e.target.value) || null }))
                }
              />
            </FieldScope>
            {isEdit ? (
              <FieldScope>
                <Label>{t("designProjects.field.status")}</Label>
                <Select
                  value={form.status ?? "Active"}
                  onValueChange={(v) =>
                    setForm((f) => ({ ...f, status: v as DesignProjectStatus }))
                  }
                >
                  <SelectTrigger className="mt-1 h-9">
                    <SelectValue />
                  </SelectTrigger>
                  <SelectContent>
                    {DESIGN_PROJECT_STATUSES.filter((s) => s !== "Cancelled").map((s) => (
                      <SelectItem key={s} value={s}>
                        {t(`designProjects.status.${s}`)}
                      </SelectItem>
                    ))}
                  </SelectContent>
                </Select>
              </FieldScope>
            ) : null}
            <FieldScope className="md:col-span-2">
              <Label>{t("designProjects.field.note")}</Label>
              <Textarea
                rows={3}
                value={form.note ?? ""}
                onChange={(e) => setForm((f) => ({ ...f, note: e.target.value }))}
              />
            </FieldScope>
          </div>
          {formError ? (
            <p
              className="text-sm text-destructive"
              role="alert"
              data-testid="design-project-form-error"
            >
              {formError}
            </p>
          ) : null}
          <DialogFooter>
            <Button variant="outline" onClick={() => setDialogOpen(false)} disabled={saving}>
              {t("common.cancel")}
            </Button>
            <Button onClick={() => void submitForm()} disabled={saving}>
              {t("common.save")}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>

      <Dialog
        open={closing !== null}
        onOpenChange={(next) => {
          if (!next && !closeBusy) setClosing(null);
        }}
      >
        <DialogContent className="sm:max-w-lg">
          <DialogHeader>
            <DialogTitle>{t("designProjects.close.title")}</DialogTitle>
            <DialogDescription>
              {closing ? `${closing.projectCode} · ${closing.name}. ` : ""}
              {t("designProjects.close.description")}
            </DialogDescription>
          </DialogHeader>
          <FieldScope>
            <Label>{t("designProjects.close.reason")} *</Label>
            <Textarea
              className="mt-1"
              rows={3}
              maxLength={1000}
              required
              value={closeReason}
              onChange={(event) => setCloseReason(event.target.value)}
            />
          </FieldScope>
          {closeError ? (
            <p role="alert" className="text-sm text-destructive">
              {closeError}
            </p>
          ) : null}
          <DialogFooter>
            <Button variant="outline" onClick={() => setClosing(null)} disabled={closeBusy}>
              {t("common.cancel")}
            </Button>
            <Button
              variant="destructive"
              onClick={() => void confirmClose()}
              disabled={closeBusy || !closeReason.trim()}
            >
              {t("designProjects.close.action")}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>
      <DeletionImpactDialog
        open={deleting !== null}
        impact={deleteImpact}
        loading={deleteImpactLoading}
        deleting={deleteBusy}
        error={deleteError}
        onOpenChange={(open) => {
          if (!open && !deleteBusy) {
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

export default AdminDesignProjects;
