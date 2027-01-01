import { quoteStatusLabelKey } from "@/lib/crmStatusStyles";
import { ArchivedBadge } from "@/components/admin/RecordArchive";
import { useUiError } from "@/hooks/useUiError";
import { getUiError } from "@/lib/apiError";
import { collectLookupPages } from "@/lib/pagination";
import { useListPage } from "@/hooks/useListPage";
import { ListPagination } from "@/components/admin/ListPagination";
import { FieldScope } from "@/components/ui/field-scope";
import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import { SearchableSelect } from "@/components/ui/searchable-select";
import { MoneyInput } from "@/components/ui/money-input";
import { ProjectSiteDetails } from "@/components/admin/ProjectSiteDetails";
import { useResponsibleOptions, withCurrentPerson } from "@/hooks/useResponsibleOptions";
import { Link, useNavigate, useParams, useSearchParams } from "react-router-dom";
import {
  ArrowDownToLine,
  ArrowLeft,
  ArrowUpFromLine,
  ArrowUpRight,
  Boxes,
  BriefcaseBusiness,
  Building2,
  CalendarClock,
  ChartNoAxesCombined,
  CircleDollarSign,
  ClipboardCheck,
  ExternalLink,
  FileText,
  Pencil,
  Plus,
  RefreshCcw,
  RotateCcw,
  Search,
  ShieldCheck,
  ShoppingCart,
  Trash2,
  Users,
} from "lucide-react";
import AdminLayout from "@/components/layout/AdminLayout";
import { cn } from "@/lib/utils";
import { DeletionImpactDialog } from "@/components/admin/DeletionImpactDialog";
import ProjectDocumentsPanel from "@/pages/admin/ProjectDocumentsPanel";
import { ProjectMasterSchedule } from "@/pages/admin/ProjectMasterSchedule";
import { ProjectMeetings } from "@/pages/admin/project-meetings/ProjectMeetings";
import { ProjectClosureSection } from "@/components/admin/ProjectClosureSection";
import { InfoTip } from "@/components/ui/info-tip";
import {
  OperationalProjectTeamPanel,
  ProjectTeamHistory,
} from "@/pages/admin/design/DesignProjectTeamTab";
import { ListPanel, PageHeader } from "@/components/admin/ListLayout";
import { KeyFigureStrip } from "@/components/admin/KeyFigureStrip";
import { PersonChip } from "@/components/admin/PersonChip";
import { StatusPill, type StatusTone } from "@/components/admin/StatusPill";
import { PageEmpty, PageError, PageLoading, PageNoMatches } from "@/components/PageState";
import {
  Accordion,
  AccordionContent,
  AccordionItem,
  AccordionTrigger,
} from "@/components/ui/accordion";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import BlockedNote from "@/components/admin/BlockedNote";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import { Textarea } from "@/components/ui/textarea";
import { usePermissions } from "@/hooks/usePermissions";
import { useToast } from "@/hooks/use-toast";
import { extractApiError } from "@/lib/apiError";
import { newIdempotencyKey } from "@/lib/api";
import { ProjectBoqSection } from "@/components/admin/ProjectBoqSection";
import { QuoteBoqLines } from "@/components/admin/QuoteBoqLines";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { HiddenProjectRecords } from "@/components/admin/HiddenProjectRecords";
import { useI18n } from "@/lib/i18n";
import { useListExport } from "@/hooks/useListExport";
import AdminExportButton from "@/components/admin/AdminExportButton";
import { customerSelectOptions } from "@/lib/customerOptions";
import {
  adminApi,
  OPERATIONAL_PROJECT_STATUSES,
  PROJECT_CONSTRUCTION_KINDS,
  type CustomerResponse,
  type MasterDataOption,
  type ProjectConstructionKind,
  type DeletionImpactResponse,
  type OperationalProjectListItemResponse,
  type OperationalProjectResponse,
  type OperationalProjectStatus,
  type OperationalProjectTimelineItem,
  type OperationalProjectTeamHistoryResponse,
  type PaymentMilestoneStatus,
  type CreateOperationalProjectRequest,
  type UpdateOperationalProjectRequest,
} from "@/services/adminApi";
import { formatDate as formatDateInZone, formatMoney, formatNumber } from "@/lib/displaySettings";
import { formatVnd, groupNumber } from "@/lib/numberFormat";
import {
  operationalProjectStatusClass,
  operationalProjectStatusTone,
} from "@/lib/operationalProjectStatus";

const milestoneStatusTone: Record<PaymentMilestoneStatus, StatusTone> = {
  Pending: "warning",
  Requested: "info",
  Paid: "success",
};

/** The page section a notification or link opens, by its tab name. */
const SECTION_BY_TAB: Record<string, string> = {
  schedule: "project-master-schedule",
  closure: "project-closure",
  meetings: "project-meetings",
};

type OperationalProjectForm = UpdateOperationalProjectRequest & {
  code: string;
  /** A date comes from signed sale contracts, so the form shows it read-only. */
  startFromContracts?: boolean;
  endFromContracts?: boolean;
};

const emptyForm = (): OperationalProjectForm => ({
  code: "",
  name: "",
  customerId: 0,
  projectManagerUserId: null,
  startDate: null,
  endDate: null,
  note: "",
  status: "Planning",
  siteAddress: "",
  constructionKind: null,
  businessSectorCode: null,
  siteAreaM2: null,
});

const dateInput = (value?: string | null) => value?.slice(0, 10) ?? "";
const apiDate = (value: string) => (value ? `${value}T00:00:00.000Z` : null);

const OperationalProjects = () => {
  const uiError = useUiError();
  const { id } = useParams();
  const [searchParams] = useSearchParams();
  const linkedSection = SECTION_BY_TAB[searchParams.get("tab") ?? ""];
  const navigate = useNavigate();
  const { t, lang } = useI18n();
  const { toast } = useToast();
  const { has } = usePermissions();
  const canManage = has(ADMIN_PERMS.operationalProjectsManage);
  const canDelete = has(ADMIN_PERMS.operationalProjectsDelete);
  const canRename = has(ADMIN_PERMS.operationalProjectsRename);
  const canCreate = canManage && has(ADMIN_PERMS.opportunitiesManage);
  const canViewContracts = has(ADMIN_PERMS.contracts);
  const canViewCustomers = has(ADMIN_PERMS.customers);
  const canManageWorkPackages = has(ADMIN_PERMS.workPackagesManage);
  // The server lets only people who see every project hand one to someone else.
  const canAssignOthers = has(ADMIN_PERMS.operationalProjectsViewAll);
  const managerOptions = useResponsibleOptions(canAssignOthers);
  const projectId = id && /^\d+$/.test(id) ? Number(id) : null;
  const currentProjectId = useRef(projectId);
  currentProjectId.current = projectId;
  const customerFilter = /^\d+$/.test(searchParams.get("customerId") ?? "")
    ? Number(searchParams.get("customerId"))
    : undefined;
  const openedFromQuery = useRef(false);

  const [rows, setRows] = useState<OperationalProjectListItemResponse[]>([]);
  const [total, setTotal] = useState(0);
  const [detail, setDetail] = useState<OperationalProjectResponse | null>(null);
  // Hide what the server would refuse to this person on this project.
  const canManageDetail = canManage && detail?.canManage !== false;
  const canRenameDetail = canRename && detail?.canManage !== false;
  const canAssignWork = canManageWorkPackages && detail?.canAssignWork !== false;
  const hiddenContractCount = canViewContracts ? 0 : (detail?.contractCount ?? 0);
  const [timeline, setTimeline] = useState<OperationalProjectTimelineItem[]>([]);
  const [openSections, setOpenSections] = useState([
    "team",
    "documents",
    "timeline",
    "opportunities",
    "quotes",
    "contracts",
  ]);
  const [teamHistory, setTeamHistory] = useState<{
    projectId: number;
    entries: OperationalProjectTeamHistoryResponse[];
  } | null>(null);
  const handleTeamHistoryChange = useCallback(
    (historyProjectId: number, entries: OperationalProjectTeamHistoryResponse[]) => {
      if (historyProjectId === currentProjectId.current)
        setTeamHistory({ projectId: historyProjectId, entries });
    },
    [],
  );
  const [customers, setCustomers] = useState<CustomerResponse[]>();
  const customerChoices = useMemo(
    () =>
      customerSelectOptions(
        (customers ?? []).filter(
          (customer) => !customer.archivedAt || customer.id === detail?.customerId,
        ),
        t("customers.field.taxId"),
        t("recordArchive.status.archived"),
      ),
    [customers, detail?.customerId, t],
  );
  // Loaded on its own (a user who may not read master data still gets customers and people),
  // switched-off sectors included so a project that keeps one still shows its name.
  const [sectors, setSectors] = useState<MasterDataOption[]>([]);
  useEffect(() => {
    let cancelled = false;
    adminApi
      .getMasterDataOptions("business_sector", lang, true)
      .then(({ data }) => {
        if (!cancelled) setSectors(data ?? []);
      })
      .catch(() => {
        // Without master data the picker is empty; the project card still names its sector.
      });
    return () => {
      cancelled = true;
    };
  }, [lang]);
  const sectorLabel = useCallback(
    (code?: string | null) => (code ? (sectors.find((s) => s.code === code)?.name ?? code) : ""),
    [sectors],
  );
  const [search, setSearch] = useState("");
  const [debouncedSearch, setDebouncedSearch] = useState("");
  const requestSequence = useRef(0);
  const [status, setStatus] = useState<OperationalProjectStatus | "">(
    () => OPERATIONAL_PROJECT_STATUSES.find((value) => value === searchParams.get("status")) ?? "",
  );
  const [filtersOpen, setFiltersOpen] = useState(false);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [dialogOpen, setDialogOpen] = useState(false);
  const [form, setForm] = useState<OperationalProjectForm>(emptyForm());
  const [formError, setFormError] = useState<string | null>(null);
  // An untouched suggestion may be a year or a number behind: the server allocates.
  const [codeTyped, setCodeTyped] = useState(false);
  const [saving, setSaving] = useState(false);
  const [deleteOpen, setDeleteOpen] = useState(false);
  // The project being deleted: the open detail, or a list row whose version is read on opening.
  const [deleteTarget, setDeleteTarget] = useState<{ id: number; rowVersion: string } | null>(null);
  const [deleteImpact, setDeleteImpact] = useState<DeletionImpactResponse | null>(null);
  const [deleteImpactLoading, setDeleteImpactLoading] = useState(false);
  const [deleteError, setDeleteError] = useState<string | null>(null);
  const [deleting, setDeleting] = useState(false);
  const [reopenOpen, setReopenOpen] = useState(false);
  const [reopenReason, setReopenReason] = useState("");
  const [reopenError, setReopenError] = useState<string | null>(null);
  const [reopening, setReopening] = useState(false);
  const [renameOpen, setRenameOpen] = useState(false);
  const [renameCode, setRenameCode] = useState("");
  const [renameReason, setRenameReason] = useState("");
  const [renameError, setRenameError] = useState<string | null>(null);
  const [renaming, setRenaming] = useState(false);
  const [creatingFolders, setCreatingFolders] = useState(false);

  useEffect(() => {
    if (!canViewCustomers) return;
    let cancelled = false;
    void collectLookupPages((page) =>
      adminApi.listCustomers({ pageSize: 200, page, includeArchived: true }),
    )
      .then((customerResponse) => {
        if (cancelled) return;
        setCustomers(customerResponse.data.items ?? []);
      })
      .catch(() => {
        // Lookup access is secondary; the main request reports its own error.
        if (!cancelled) setCustomers([]);
      });
    return () => {
      cancelled = true;
    };
  }, [canViewCustomers]);

  useEffect(() => {
    const timer = window.setTimeout(() => setDebouncedSearch(search), 300);
    return () => window.clearTimeout(timer);
  }, [search]);

  const [page, setPage] = useListPage(JSON.stringify([customerFilter, debouncedSearch, status]));
  // The filters shared by the visible list and the export.
  const listFilters = useMemo(
    () => ({
      customerId: customerFilter,
      search: debouncedSearch.trim() || undefined,
      status: status || undefined,
    }),
    [customerFilter, debouncedSearch, status],
  );

  const load = useCallback(async () => {
    const request = ++requestSequence.current;
    setLoading(true);
    setError(null);
    try {
      if (projectId != null) {
        const [detailResponse, timelineResponse] = await Promise.all([
          adminApi.getOperationalProject(projectId),
          adminApi.getOperationalProjectTimeline(projectId),
        ]);
        if (request !== requestSequence.current) return;
        setDetail(detailResponse.data);
        setTimeline(timelineResponse.data ?? []);
      } else {
        setDetail(null);
        setTimeline([]);
        const response = await adminApi.listOperationalProjects({
          ...listFilters,
          page,
          pageSize: 100,
        });
        if (request !== requestSequence.current) return;
        setRows(response.data.items ?? []);
        setTotal(response.data.total ?? 0);
      }
    } catch (reason) {
      if (request === requestSequence.current) setError(uiError(reason));
    } finally {
      if (request === requestSequence.current) setLoading(false);
    }
    // The language is a dependency: records come back with names in it (a sector, for example).
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [projectId, listFilters, page, uiError, lang]);

  const { exporting, exportList } = useListExport();
  const exportProjects = () =>
    exportList<OperationalProjectListItemResponse>({
      filename: "projects",
      loadPage: (nextPage) =>
        adminApi.listOperationalProjects({ ...listFilters, page: nextPage, pageSize: 100 }),
      columns: [
        { header: t("operationalProjects.field.customer"), value: "customerName" },
        { header: t("operationalProjects.field.code"), value: "code" },
        { header: t("operationalProjects.field.name"), value: "name" },
        { header: t("operationalProjects.field.siteAddress"), value: (p) => p.siteAddress ?? "" },
        {
          header: t("operationalProjects.field.constructionKind"),
          value: (p) =>
            p.constructionKind
              ? t(`operationalProjects.constructionKind.${p.constructionKind}`)
              : "",
        },
        {
          header: t("operationalProjects.field.businessSector"),
          value: (p) => sectorLabel(p.businessSectorCode),
        },
        {
          header: t("operationalProjects.field.siteArea"),
          value: (p) => (p.siteAreaM2 != null ? formatNumber(p.siteAreaM2) : ""),
        },
        {
          header: t("operationalProjects.field.manager"),
          value: (p) => p.projectManagerName ?? "",
        },
        {
          header: t("operationalProjects.field.status"),
          value: (p) => t(`operationalProjects.status.${p.status}`),
        },
        {
          header: t("operationalProjects.field.startDate"),
          value: (p) => (p.startDate ? formatDateInZone(p.startDate, lang) : ""),
        },
        {
          header: t("operationalProjects.field.endDate"),
          value: (p) => (p.endDate ? formatDateInZone(p.endDate, lang) : ""),
        },
        { header: t("operationalProjects.count.opportunities"), value: "opportunityCount" },
        { header: t("operationalProjects.count.quotes"), value: "quoteCount" },
        { header: t("operationalProjects.count.contracts"), value: "contractCount" },
        {
          header: t("operationalProjects.field.updatedAt"),
          value: (p) => formatDateInZone(p.updatedAt, lang),
        },
      ],
    });

  useEffect(() => {
    const sequence = requestSequence;
    void load();
    return () => {
      sequence.current++;
    };
  }, [load]);

  useEffect(() => {
    if (!detail || !linkedSection) return;
    const frame = window.requestAnimationFrame(() => {
      document
        .getElementById(linkedSection)
        ?.scrollIntoView({ behavior: "smooth", block: "start" });
    });
    return () => window.cancelAnimationFrame(frame);
  }, [detail, linkedSection]);

  const openCreate = useCallback(async () => {
    const customer = customers?.find((c) => c.id === customerFilter && !c.archivedAt);
    setForm({ ...emptyForm(), customerId: customer?.id ?? 0 });
    setFormError(null);
    setCodeTyped(false);
    setDialogOpen(true);
    try {
      const response = await adminApi.suggestOperationalProjectCode();
      setForm((current) => (current.code ? current : { ...current, code: response.data.code }));
    } catch (reason) {
      setFormError(uiError(reason));
    }
  }, [customerFilter, customers, uiError]);

  useEffect(() => {
    if (openedFromQuery.current || searchParams.get("create") !== "1" || !canCreate) return;
    if (customerFilter && canViewCustomers && !customers) return;
    openedFromQuery.current = true;
    void openCreate();
  }, [searchParams, canCreate, openCreate, customerFilter, canViewCustomers, customers]);

  const openEdit = (project: OperationalProjectResponse) => {
    setForm({
      code: project.code,
      name: project.name,
      customerId: project.customerId,
      projectManagerUserId: project.projectManagerUserId ?? null,
      startDate: dateInput(project.startDate),
      endDate: dateInput(project.endDate),
      note: project.note ?? "",
      status: project.status,
      rowVersion: project.rowVersion,
      siteAddress: project.siteAddress ?? "",
      constructionKind: project.constructionKind ?? null,
      businessSectorCode: project.businessSectorCode ?? null,
      siteAreaM2: project.siteAreaM2 ?? null,
      startFromContracts: project.startFromContracts,
      endFromContracts: project.endFromContracts,
    });
    setFormError(null);
    setDialogOpen(true);
  };

  const cancelling = !!detail && form.status === "Cancelled" && detail.status !== "Cancelled";

  const validate = () => {
    if (cancelling && (form.reason?.trim().length ?? 0) < 3) {
      return t("operationalProjects.cancel.reasonRequired");
    }
    if (form.customerId < 1) return t("operationalProjects.validation.customer");
    if (!detail && !/^[A-Za-z0-9][A-Za-z0-9_-]{1,39}$/.test(form.code.trim())) {
      return t("operationalProjects.validation.code");
    }
    const name = form.name.trim();
    if (!name || name.length > 300) return t("operationalProjects.validation.name");
    if (form.startDate && form.endDate && form.endDate < form.startDate) {
      return t("operationalProjects.validation.dateRange");
    }
    if ((form.note?.length ?? 0) > 4000) return t("operationalProjects.validation.note");
    // NICON keeps these for every project (feedback row 27).
    if (!form.projectManagerUserId) return t("people.managerRequired");
    if (!form.siteAddress?.trim()) return t("operationalProjects.validation.siteAddress");
    if (!form.constructionKind) return t("operationalProjects.validation.constructionKind");
    if (!form.businessSectorCode) return t("operationalProjects.validation.businessSector");
    if (!form.siteAreaM2 || form.siteAreaM2 <= 0)
      return t("operationalProjects.validation.siteArea");
    return null;
  };

  const save = async () => {
    const validation = validate();
    if (validation) {
      setFormError(validation);
      return;
    }
    setSaving(true);
    setFormError(null);
    try {
      const commonPayload = {
        name: form.name.trim(),
        customerId: form.customerId,
        projectManagerUserId: form.projectManagerUserId,
        note: form.note?.trim() || null,
        startDate: apiDate(dateInput(form.startDate)),
        endDate: apiDate(dateInput(form.endDate)),
        siteAddress: form.siteAddress?.trim() || null,
        constructionKind: form.constructionKind,
        businessSectorCode: form.businessSectorCode,
        siteAreaM2: form.siteAreaM2,
      };
      const response = detail
        ? await adminApi.updateOperationalProject(detail.id, {
            ...commonPayload,
            status: form.status,
            rowVersion: form.rowVersion,
            reason: cancelling ? form.reason?.trim() : null,
          })
        : await adminApi.createOperationalProject({
            ...commonPayload,
            code: codeTyped ? form.code.trim().toUpperCase() : null,
          } satisfies CreateOperationalProjectRequest);
      setDialogOpen(false);
      toast({ title: t(detail ? "operationalProjects.updated" : "operationalProjects.created") });
      // Editing stays on the same page, so navigating would not reload it: show the saved
      // project (name, customer, status) and its history at once.
      if (detail) {
        void load();
        return;
      }
      navigate(`/admin/operational-projects/${response.data.id}`);
    } catch (reason) {
      setFormError(uiError(reason));
    } finally {
      setSaving(false);
    }
  };

  const showDeleteBlocked = () =>
    toast({
      title: t("operationalProjects.delete.noPermission"),
      variant: "destructive",
    });

  const openDelete = async (projectId: number) => {
    setDeleteOpen(true);
    setDeleteImpact(null);
    setDeleteError(null);
    setDeleteImpactLoading(true);
    try {
      const rowVersion =
        detail?.id === projectId
          ? detail.rowVersion
          : (await adminApi.getOperationalProject(projectId)).data.rowVersion;
      setDeleteTarget({ id: projectId, rowVersion });
      const response = await adminApi.getOperationalProjectDeletionImpact(projectId);
      setDeleteImpact(response.data);
    } catch (reason) {
      setDeleteError(uiError(reason));
    } finally {
      setDeleteImpactLoading(false);
    }
  };

  const remove = async (confirmation: string) => {
    if (!deleteTarget || !deleteImpact) return null;
    setDeleting(true);
    setDeleteError(null);
    try {
      const response = await adminApi.deleteOperationalProject(deleteTarget.id, {
        planToken: deleteImpact.planToken,
        confirmation,
        rowVersion: deleteTarget.rowVersion,
      });
      return response.status === 204 ? null : response.data;
    } catch (reason) {
      setDeleteError(uiError(reason));
      throw reason;
    } finally {
      setDeleting(false);
    }
  };

  const completeDelete = () => {
    toast({ title: t("operationalProjects.deleted") });
    setDeleteOpen(false);
    setDeleteTarget(null);
    if (detail) navigate("/admin/operational-projects");
    else void load();
  };

  const reopen = async () => {
    if (!detail) return;
    if (reopenReason.trim().length < 3) {
      setReopenError(t("operationalProjects.reopen.validation"));
      return;
    }
    setReopening(true);
    setReopenError(null);
    try {
      const response = await adminApi.reopenOperationalProject(
        detail.id,
        {
          rowVersion: detail.rowVersion,
          reason: reopenReason.trim(),
        },
        newIdempotencyKey(),
      );
      setDetail(response.data);
      setReopenOpen(false);
      setReopenReason("");
      toast({ title: t("operationalProjects.reopen.success") });
    } catch (reason) {
      setReopenError(uiError(reason));
    } finally {
      setReopening(false);
    }
  };

  const formatDate = (value?: string | null) => (value ? formatDateInZone(value, lang) : "—");

  const renameProject = async () => {
    if (!detail) return;
    const normalizedCode = renameCode.trim().toUpperCase();
    if (!/^[A-Z0-9][A-Z0-9_-]{1,39}$/.test(normalizedCode)) {
      setRenameError(t("operationalProjects.validation.code"));
      return;
    }
    if (normalizedCode === detail.code || renameReason.trim().length < 3) {
      setRenameError(t("operationalProjects.rename.validation"));
      return;
    }
    setRenaming(true);
    setRenameError(null);
    try {
      const response = await adminApi.renameOperationalProject(
        detail.id,
        { newCode: normalizedCode, reason: renameReason.trim(), rowVersion: detail.rowVersion },
        newIdempotencyKey(),
      );
      setDetail(response.data);
      setRenameOpen(false);
      toast({ title: t("operationalProjects.rename.success") });
    } catch (reason) {
      setRenameError(uiError(reason));
    } finally {
      setRenaming(false);
    }
  };

  const retryDriveRename = async () => {
    if (!detail) return;
    try {
      const response = await adminApi.retryOperationalProjectDriveRename(
        detail.id,
        newIdempotencyKey(),
      );
      setDetail(response.data);
      toast({ title: t("operationalProjects.rename.retryQueued") });
    } catch (reason) {
      toast({ title: uiError(reason), variant: "destructive" });
    }
  };

  const ensureDriveFolders = async () => {
    if (!detail) return;
    setCreatingFolders(true);
    try {
      const response = await adminApi.ensureOperationalProjectDriveFolders(detail.id);
      setDetail(response.data);
      toast({ title: t("operationalProjects.driveFolders.created") });
    } catch (reason) {
      toast({ title: uiError(reason), variant: "destructive" });
    } finally {
      setCreatingFolders(false);
    }
  };

  return (
    <AdminLayout>
      {projectId != null && loading ? (
        <PageLoading />
      ) : projectId != null && error ? (
        <PageError message={error} onRetry={() => void load()} />
      ) : projectId != null && detail ? (
        <div className="space-y-4">
          {/* Unified Procore-style Project Record Header Sheet */}
          <section className="overflow-hidden rounded-xl border border-border/80 border-t-[3px] border-t-info bg-card erp-surface">
            <div className="p-4 sm:p-5">
              <div className="flex flex-wrap items-start justify-between gap-3">
                <div className="min-w-0">
                  <Button
                    variant="ghost"
                    size="sm"
                    className="mb-1.5 -ml-2.5 h-7 text-muted-foreground"
                    asChild
                  >
                    <Link to="/admin/operational-projects">
                      <ArrowLeft className="mr-1.5 h-3.5 w-3.5" />
                      {t("operationalProjects.back")}
                    </Link>
                  </Button>
                  <p className="mb-1.5 flex items-center gap-1.5 text-[13px] text-muted-foreground">
                    <Building2 className="h-3.5 w-3.5 shrink-0" aria-hidden />
                    <span className="font-medium text-foreground/85">
                      {detail.customerName} <ArchivedBadge archived={detail.customerArchived} />
                    </span>
                  </p>
                  <div className="flex flex-wrap items-center gap-2.5">
                    <h1 className="text-xl font-semibold tracking-tight sm:text-2xl flex flex-wrap items-center gap-2.5 text-foreground">
                      <span className="rounded-md border border-border bg-workspace px-2 py-0.5 font-mono text-xs font-medium tracking-normal text-foreground">
                        {detail.code}
                      </span>
                      <span className="min-w-0 [overflow-wrap:anywhere]">{detail.name}</span>
                    </h1>
                    <StatusPill tone={operationalProjectStatusTone[detail.status]}>
                      {t(`operationalProjects.status.${detail.status}`)}
                    </StatusPill>
                  </div>
                </div>
                {(canManage || canManageWorkPackages || canRename) && (
                  <div className="flex flex-wrap gap-2">
                    {canAssignWork ? (
                      <Button asChild>
                        <Link to={`/admin/work-packages?create=1&projectId=${detail.id}`}>
                          <Plus className="mr-2 h-4 w-4" />
                          {t("workPackages.action.assignDepartment")}
                        </Link>
                      </Button>
                    ) : (
                      canManageWorkPackages && (
                        <Button disabled>
                          <Plus className="mr-2 h-4 w-4" />
                          {t("workPackages.action.assignDepartment")}
                        </Button>
                      )
                    )}
                    <Button variant="outline" asChild>
                      <Link to={`/admin/work-packages?kind=Project&projectId=${detail.id}`}>
                        {t("workPackages.action.viewProjectWork")}
                      </Link>
                    </Button>
                    {has(ADMIN_PERMS.projectClosureApprove) &&
                      detail.status === "Completed" &&
                      (detail.customerArchived ? (
                        <span className="self-center text-sm text-muted-foreground">
                          {t("customers.archive.error.parent")}
                        </span>
                      ) : (
                        <Button
                          variant="outline"
                          onClick={() => {
                            setReopenReason("");
                            setReopenError(null);
                            setReopenOpen(true);
                          }}
                        >
                          <RotateCcw className="mr-2 h-4 w-4" />
                          {t("operationalProjects.reopen.action")}
                        </Button>
                      ))}
                    {canManage && (
                      <Button
                        variant="outline"
                        disabled={!canManageDetail || detail.status === "Completed"}
                        onClick={() => openEdit(detail)}
                      >
                        <Pencil className="mr-2 h-4 w-4" />
                        {t("common.edit")}
                      </Button>
                    )}
                    <Button
                      variant="destructiveOutline"
                      aria-disabled={!canDelete}
                      className={cn(!canDelete && "opacity-60")}
                      onClick={() => (canDelete ? void openDelete(detail.id) : showDeleteBlocked())}
                    >
                      <Trash2 className="mr-2 h-4 w-4" />
                      {t("common.delete")}
                    </Button>
                    {canRename && (
                      <Button
                        variant="outline"
                        disabled={
                          detail.codeLocked || !canRenameDetail || detail.status === "Completed"
                        }
                        aria-describedby={detail.codeLocked ? "project-code-locked" : undefined}
                        onClick={() => {
                          setRenameCode(detail.code);
                          setRenameReason("");
                          setRenameError(null);
                          setRenameOpen(true);
                        }}
                      >
                        {t("operationalProjects.rename.action")}
                      </Button>
                    )}
                    {detail.status === "Completed" && (
                      <p className="basis-full text-xs text-muted-foreground">
                        {t("projectClosure.close.closedReadOnly")}
                      </p>
                    )}
                    {canRenameDetail && detail.codeLocked && detail.status !== "Completed" && (
                      <p
                        id="project-code-locked"
                        className="basis-full text-xs text-muted-foreground"
                      >
                        {t("operationalProjects.rename.locked")}
                      </p>
                    )}
                    {(detail.canManage === false || (canManageWorkPackages && !canAssignWork)) && (
                      <BlockedNote reason="notTeam" />
                    )}
                  </div>
                )}
              </div>
            </div>
            <div className="border-t border-border/80 bg-workspace/55">
              <KeyFigureStrip
                columns={4}
                className="rounded-none border-0 bg-transparent"
                items={[
                  {
                    label: t("operationalProjects.field.manager"),
                    value: <PersonChip name={detail.projectManagerName} size="xs" />,
                    valueClassName: "text-[13px] font-semibold",
                  },
                  {
                    label: t("operationalProjects.field.period"),
                    value: `${formatDate(detail.startDate)} – ${formatDate(detail.endDate)}`,
                    valueClassName: "font-mono text-[13px] font-medium",
                  },
                  {
                    label: t("operationalProjects.field.designProject"),
                    value: detail.designProjects?.length ? (
                      <ul className="space-y-0.5 text-[13px] font-medium">
                        {detail.designProjects.map((design) => (
                          <li key={design.id}>
                            <Link
                              className="break-words text-brand underline-offset-4 hover:underline"
                              to={`/admin/design-projects/${design.id}`}
                            >
                              <span className="font-mono text-xs">{design.projectCode}</span> ·{" "}
                              {design.name}
                            </Link>
                          </li>
                        ))}
                      </ul>
                    ) : (
                      "—"
                    ),
                    valueClassName: "text-[13px] font-semibold",
                  },
                  {
                    label: t("operationalProjects.field.updatedAt"),
                    value: formatDate(detail.updatedAt),
                    valueClassName: "font-mono text-[13px] font-medium",
                  },
                ]}
              />
            </div>
          </section>

          {/* Unified CM control workspace dock (Autodesk/Procore style, permission-gated) */}
          {(() => {
            const cmTools = [
              {
                show:
                  has(ADMIN_PERMS.constructionCmPreparation) ||
                  has(ADMIN_PERMS.constructionTasksManage) ||
                  has(ADMIN_PERMS.constructionTasks),
                to: `/admin/construction/cm/schedule?projectId=${detail.id}`,
                label: t("construction.cm.area.schedule"),
                icon: ChartNoAxesCombined,
                accent: "bg-info-soft text-info-strong ring-info/30",
              },
              {
                show:
                  has(ADMIN_PERMS.constructionResourceRequestsReview) ||
                  has(ADMIN_PERMS.constructionQsReview) ||
                  has(ADMIN_PERMS.constructionQs),
                to: `/admin/construction/cm/commercial?projectId=${detail.id}`,
                label: t("construction.cm.area.quantityCost"),
                icon: Boxes,
                accent: "bg-warning-soft text-warning-strong ring-warning/30",
              },
              {
                show:
                  has(ADMIN_PERMS.constructionQaQcReview) ||
                  has(ADMIN_PERMS.constructionPunchVerify) ||
                  has(ADMIN_PERMS.constructionQaQc),
                to: `/admin/construction/cm/quality?projectId=${detail.id}`,
                label: t("construction.cm.area.quality"),
                icon: ClipboardCheck,
                accent: "bg-success-soft text-success-strong ring-success/30",
              },
              {
                show:
                  has(ADMIN_PERMS.constructionHseConfirm) ||
                  has(ADMIN_PERMS.constructionHseClose) ||
                  has(ADMIN_PERMS.constructionHse),
                to: `/admin/construction/cm/safety?projectId=${detail.id}`,
                label: t("construction.cm.area.safety"),
                icon: ShieldCheck,
                accent: "bg-warning-soft text-warning-strong ring-warning/30",
              },
              {
                show: has(ADMIN_PERMS.contracts),
                to: `/admin/construction/cm/contracts?projectId=${detail.id}`,
                label: t("construction.cm.area.contracts"),
                icon: FileText,
                accent: "bg-indigo/10 text-indigo ring-indigo/30",
              },
            ].filter((tool) => tool.show);
            if (cmTools.length === 0) return null;
            return (
              <div
                className="grid grid-cols-2 divide-y divide-border/80 overflow-hidden rounded-xl border border-border/80 bg-card sm:grid-cols-3 sm:divide-x sm:divide-y-0 lg:grid-cols-5 erp-surface"
                aria-label={t("nav.constructionCm")}
              >
                {cmTools.map((tool) => {
                  const Icon = tool.icon;
                  return (
                    <Link
                      key={tool.to}
                      to={tool.to}
                      className="group flex items-center justify-between gap-2 px-3.5 py-2.5 text-[13px] font-medium text-foreground transition-colors hover:bg-info-soft focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-inset focus-visible:ring-ring"
                    >
                      <span className="flex min-w-0 items-center gap-2.5">
                        <span
                          className={cn(
                            "flex h-7 w-7 shrink-0 items-center justify-center rounded-lg ring-1 ring-inset transition-transform group-hover:scale-105",
                            tool.accent,
                          )}
                        >
                          <Icon className="h-3.5 w-3.5" aria-hidden />
                        </span>
                        <span className="min-w-0 truncate leading-snug">{tool.label}</span>
                      </span>
                      <ArrowUpRight
                        className="h-3.5 w-3.5 shrink-0 text-muted-foreground transition-transform group-hover:-translate-y-0.5 group-hover:translate-x-0.5 group-hover:text-info-strong"
                        aria-hidden
                      />
                    </Link>
                  );
                })}
              </div>
            );
          })()}

          {/* 2-Column Enterprise Project Workspace (DESIGN.md Record Detail Anatomy) */}
          <div className="grid grid-cols-1 items-start gap-5 xl:grid-cols-[minmax(0,1fr)_360px]">
            {/* Left primary working column */}
            <div className="order-2 min-w-0 space-y-5 xl:order-1">
              <nav
                aria-label={t("operationalProjects.title")}
                className="flex flex-wrap gap-1 shadow-[inset_0_-1px_0_hsl(var(--border))]"
              >
                {[
                  {
                    href: "#project-master-schedule",
                    label: t("operationalProjects.field.period"),
                  },
                  ...(has(ADMIN_PERMS.projectMeetingsView)
                    ? [{ href: "#project-meetings", label: t("meetings.section") }]
                    : []),
                  { href: "#project-team", label: t("designProjects.detail.tab.team") },
                  { href: "#project-documents", label: t("operationalProjects.documents.title") },
                  {
                    href: "#project-timeline",
                    label: `${t("operationalProjects.timeline.title")} (${groupNumber(timeline.length)})`,
                  },
                  {
                    href: "#project-contracts",
                    label: `${t("operationalProjects.related.contracts")} (${groupNumber(detail.contractCount)})`,
                  },
                ].map((anchor) => (
                  <a
                    key={anchor.href}
                    href={anchor.href}
                    className="max-w-full break-words border-b-2 border-transparent px-3 py-2 text-sm font-medium text-muted-foreground transition-colors hover:border-primary/50 hover:text-foreground focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-inset focus-visible:ring-ring pointer-coarse:min-h-11"
                  >
                    {anchor.label}
                  </a>
                ))}
              </nav>

              {detail.latestCodeChange && detail.latestCodeChange.status !== "NotRequired" && (
                <div className="rounded-lg border border-border bg-card p-3.5 text-sm">
                  <div className="flex flex-wrap items-center justify-between gap-2">
                    <span>
                      {t("operationalProjects.rename.driveStatus")}:{" "}
                      {t(`operationalProjects.rename.status.${detail.latestCodeChange.status}`)}
                    </span>
                    {detail.latestCodeChange.status === "Failed" && canRenameDetail && (
                      <Button size="sm" variant="outline" onClick={() => void retryDriveRename()}>
                        <RefreshCcw className="mr-2 h-4 w-4" />
                        {t("common.retry")}
                      </Button>
                    )}
                  </div>
                  {detail.latestCodeChange.error && (
                    <p className="mt-1 text-destructive">{detail.latestCodeChange.error}</p>
                  )}
                </div>
              )}

              {detail.driveFoldersReady === false && canManageDetail && (
                <div className="flex flex-wrap items-center justify-between gap-2 rounded-lg border border-border bg-card p-3.5 text-sm">
                  <span>
                    {t(
                      detail.driveFoldersDeleted
                        ? "operationalProjects.driveFolders.deleted"
                        : "operationalProjects.driveFolders.missing",
                    )}
                  </span>
                  <Button
                    size="sm"
                    variant="outline"
                    disabled={creatingFolders}
                    onClick={() => void ensureDriveFolders()}
                  >
                    <RefreshCcw className="mr-2 h-4 w-4" />
                    {t(
                      detail.driveFoldersDeleted
                        ? "operationalProjects.driveFolders.recreate"
                        : "operationalProjects.driveFolders.create",
                    )}
                  </Button>
                </div>
              )}

              <ProjectMasterSchedule
                projectId={detail.id}
                projectStart={detail.startDate}
                projectEnd={detail.endDate}
              />

              <ProjectMeetings key={detail.id} projectId={detail.id} />

              {has(ADMIN_PERMS.procurement) && <ProjectBoqSection projectId={detail.id} />}

              <Accordion
                type="multiple"
                value={openSections}
                onValueChange={setOpenSections}
                className="erp-surface rounded-xl border border-border bg-card"
              >
                <AccordionItem
                  id="project-team"
                  value="team"
                  className="scroll-mt-20 last:border-b-0 px-5"
                >
                  <AccordionTrigger className="py-4 hover:no-underline">
                    <div className="flex items-center gap-3">
                      <Users className="h-4 w-4 text-muted-foreground" />
                      <span className="font-semibold">{t("designProjects.detail.tab.team")}</span>
                    </div>
                  </AccordionTrigger>
                  <AccordionContent
                    forceMount
                    className={openSections.includes("team") ? "pb-4" : "hidden"}
                  >
                    <OperationalProjectTeamPanel
                      operationalProjectId={detail.id}
                      refreshKey={detail.code}
                      onHistoryChange={handleTeamHistoryChange}
                    />
                  </AccordionContent>
                </AccordionItem>
                <AccordionItem
                  id="project-documents"
                  value="documents"
                  className="scroll-mt-4 last:border-b-0 px-5"
                >
                  <AccordionTrigger
                    className="py-4 hover:no-underline"
                    data-testid="project-documents-trigger"
                  >
                    <div className="flex items-center gap-3">
                      <FileText className="h-4 w-4 text-muted-foreground" />
                      <span className="font-semibold">
                        {t("operationalProjects.documents.title")}
                      </span>
                      <InfoTip inTrigger>{t("operationalProjects.documents.description")}</InfoTip>
                    </div>
                  </AccordionTrigger>
                  <AccordionContent className="pb-4">
                    <ProjectDocumentsPanel
                      showDescription={false}
                      projectId={detail.id}
                      canManage={canManageDetail}
                      canVerify={canManage}
                    />
                  </AccordionContent>
                </AccordionItem>

                <AccordionItem
                  id="project-timeline"
                  value="timeline"
                  className="scroll-mt-20 last:border-b-0 px-5"
                >
                  <AccordionTrigger className="py-4 hover:no-underline">
                    <div className="flex items-center gap-3">
                      <CalendarClock className="h-4 w-4 text-muted-foreground" />
                      <span className="font-semibold">
                        {t("operationalProjects.timeline.title")}
                      </span>
                      <InfoTip inTrigger>{t("operationalProjects.timeline.description")}</InfoTip>
                      <Badge variant="secondary" className="ml-1 tabular-nums">
                        {groupNumber(timeline.length)}
                      </Badge>
                    </div>
                  </AccordionTrigger>
                  <AccordionContent className="pb-4">
                    {timeline.length === 0 ? (
                      <p className="rounded-md border border-dashed p-5 text-center text-sm text-muted-foreground">
                        {hiddenContractCount > 0
                          ? t("operationalProjects.cancel.hiddenContracts", {
                              count: hiddenContractCount,
                            })
                          : t("operationalProjects.timeline.empty")}
                      </p>
                    ) : (
                      <div className="divide-y border-t">
                        {timeline.map((item) => (
                          <article key={item.id} className="py-4 first:pt-3 last:pb-0">
                            <div className="flex flex-wrap items-start justify-between gap-3">
                              <div className="min-w-0 flex-1">
                                <div className="flex flex-wrap items-center gap-2">
                                  <h3 className="break-words font-medium">{item.name}</h3>
                                  <StatusPill tone={milestoneStatusTone[item.status]}>
                                    {t(`contracts.milestoneStatus.${item.status}`)}
                                  </StatusPill>
                                </div>
                                {canViewContracts ? (
                                  <Link
                                    to={`/admin/contracts/${item.contractId}`}
                                    className="mt-1 inline-flex items-center gap-1 break-all font-mono text-sm text-primary hover:underline"
                                  >
                                    {item.contractNumber}
                                    <ExternalLink className="h-3.5 w-3.5 shrink-0" />
                                  </Link>
                                ) : (
                                  <p className="mt-1 break-all font-mono text-sm text-muted-foreground">
                                    {item.contractNumber}
                                  </p>
                                )}
                              </div>
                              <p className="shrink-0 font-semibold text-primary">
                                {formatMoney(item.amount, item.currency)}
                              </p>
                            </div>
                            <dl className="mt-4 grid gap-3 text-sm sm:grid-cols-2 lg:grid-cols-4">
                              <div>
                                <dt className="text-xs text-muted-foreground">
                                  {t("operationalProjects.timeline.plannedDate")}
                                </dt>
                                <dd>{formatDate(item.plannedDate)}</dd>
                              </div>
                              <div>
                                <dt className="text-xs text-muted-foreground">
                                  {t("operationalProjects.timeline.actualDate")}
                                </dt>
                                <dd>{formatDate(item.actualDate)}</dd>
                              </div>
                              <div>
                                <dt className="text-xs text-muted-foreground">
                                  {t("operationalProjects.timeline.updatedAt")}
                                </dt>
                                <dd>{formatDate(item.updatedAt)}</dd>
                              </div>
                              <div>
                                <dt className="text-xs text-muted-foreground">
                                  {t("operationalProjects.timeline.source")}
                                </dt>
                                <dd>{t(`operationalProjects.timeline.source.${item.source}`)}</dd>
                              </div>
                            </dl>
                            <p className="mt-3 text-xs text-muted-foreground">
                              {t("operationalProjects.timeline.percent", {
                                percent: item.percentValue,
                              })}
                            </p>
                            {item.note && (
                              <p className="mt-3 whitespace-pre-wrap break-words border-t pt-3 text-sm text-muted-foreground">
                                {item.note}
                              </p>
                            )}
                          </article>
                        ))}
                      </div>
                    )}
                  </AccordionContent>
                </AccordionItem>

                <AccordionItem value="opportunities" className="last:border-b-0 px-5">
                  <AccordionTrigger className="hover:no-underline py-4">
                    <div className="flex items-center gap-3">
                      <BriefcaseBusiness className="h-4 w-4 text-muted-foreground" />
                      <span className="font-semibold">
                        {t("operationalProjects.related.opportunities")}
                      </span>
                      <Badge variant="secondary" className="ml-1">
                        {groupNumber(detail.opportunityCount)}
                      </Badge>
                    </div>
                  </AccordionTrigger>
                  <AccordionContent className="pb-4">
                    {!has(ADMIN_PERMS.opportunities) ? (
                      <HiddenProjectRecords kind="opportunities" />
                    ) : detail.opportunities.length === 0 ? (
                      <p className="py-2 text-sm text-muted-foreground">
                        {t("operationalProjects.related.empty")}
                      </p>
                    ) : (
                      <div className="divide-y border-t">
                        {detail.opportunities.map((item) => (
                          <div key={item.id} className="py-4 first:pt-3 last:pb-0">
                            <div className="flex items-start justify-between gap-3">
                              <div className="min-w-0 flex-1 space-y-2">
                                <div className="flex items-center gap-2">
                                  <p className="font-medium">{item.name}</p>
                                  <Badge variant="outline" className="text-xs">
                                    {t(`opportunities.stage.${item.stage}`)}
                                  </Badge>
                                </div>
                                <dl className="grid grid-cols-2 gap-x-4 gap-y-1 text-sm">
                                  <div className="flex gap-2">
                                    <dt className="text-muted-foreground">
                                      {t("opportunities.field.estimatedValue")}:
                                    </dt>
                                    <dd className="whitespace-nowrap font-medium">
                                      {formatMoney(item.estimatedValue, item.currency)}
                                    </dd>
                                  </div>
                                  <div className="flex gap-2">
                                    <dt className="text-muted-foreground">
                                      {t("opportunities.field.winProbability")}:
                                    </dt>
                                    <dd className="font-medium">
                                      {groupNumber(item.winProbability)}%
                                    </dd>
                                  </div>
                                  {item.expectedCloseDate && (
                                    <div className="flex gap-2">
                                      <dt className="text-muted-foreground">
                                        {t("opportunities.field.expectedCloseDate")}:
                                      </dt>
                                      <dd>{formatDate(item.expectedCloseDate)}</dd>
                                    </div>
                                  )}
                                  {item.ownerName && (
                                    <div className="flex gap-2">
                                      <dt className="text-muted-foreground">
                                        {t("opportunities.field.owner")}:
                                      </dt>
                                      <dd>{item.ownerName}</dd>
                                    </div>
                                  )}
                                  {item.lostReasonCode && (
                                    <div className="col-span-2 flex gap-2">
                                      <dt className="text-muted-foreground">
                                        {t("opportunities.field.lostReason")}:
                                      </dt>
                                      <dd>{item.lostReasonCode}</dd>
                                    </div>
                                  )}
                                </dl>
                              </div>
                              <Button variant="ghost" size="sm" asChild>
                                <Link
                                  to={`/admin/opportunities/${item.id}`}
                                  aria-label={t("common.view")}
                                >
                                  <ExternalLink className="h-4 w-4" />
                                </Link>
                              </Button>
                            </div>
                          </div>
                        ))}
                      </div>
                    )}
                  </AccordionContent>
                </AccordionItem>

                <AccordionItem value="quotes" className="last:border-b-0 px-5">
                  <AccordionTrigger className="hover:no-underline py-4">
                    <div className="flex items-center gap-3">
                      <FileText className="h-4 w-4 text-muted-foreground" />
                      <span className="font-semibold">
                        {t("operationalProjects.related.quotes")}
                      </span>
                      <Badge variant="secondary" className="ml-1">
                        {groupNumber(detail.quoteCount)}
                      </Badge>
                    </div>
                  </AccordionTrigger>
                  <AccordionContent className="pb-4">
                    {!has(ADMIN_PERMS.quotes) ? (
                      <HiddenProjectRecords kind="quotes" />
                    ) : detail.quotes.length === 0 ? (
                      <p className="py-2 text-sm text-muted-foreground">
                        {t("operationalProjects.related.empty")}
                      </p>
                    ) : (
                      <div className="divide-y border-t">
                        {detail.quotes.map((item) => (
                          <div key={item.id} className="py-4 first:pt-3 last:pb-0">
                            <div className="flex items-start justify-between gap-3 mb-3">
                              <div className="flex items-center gap-2 flex-wrap">
                                <p className="font-medium font-mono">{item.code}</p>
                                <Badge variant="outline" className="text-xs">
                                  {t(quoteStatusLabelKey(item.status))}
                                </Badge>
                                {item.isExpired && (
                                  <Badge variant="destructive" className="text-xs">
                                    {t("quotes.expired")}
                                  </Badge>
                                )}
                                <span className="text-xs text-muted-foreground">
                                  v{item.version}
                                </span>
                              </div>
                              <Button variant="ghost" size="sm" asChild>
                                <Link to={`/admin/quotes/${item.id}`} aria-label={t("common.view")}>
                                  <ExternalLink className="h-4 w-4" />
                                </Link>
                              </Button>
                            </div>

                            <dl className="grid grid-cols-2 gap-x-4 gap-y-2 text-sm mb-3">
                              <div>
                                <dt className="text-muted-foreground text-xs">
                                  {t("quotes.field.method")}
                                </dt>
                                <dd>{t(`quotes.method.${item.method}`)}</dd>
                              </div>
                              {item.method === "UnitCost" && item.areaSqm && (
                                <div>
                                  <dt className="text-muted-foreground text-xs">
                                    {t("quotes.field.area")}
                                  </dt>
                                  <dd>{groupNumber(item.areaSqm)} m²</dd>
                                </div>
                              )}
                              {item.method === "UnitCost" && item.unitPricePerSqm && (
                                <div>
                                  <dt className="text-muted-foreground text-xs">
                                    {t("quotes.field.unitPrice")}
                                  </dt>
                                  <dd>{formatMoney(item.unitPricePerSqm, item.currency)}/m²</dd>
                                </div>
                              )}
                              <div>
                                <dt className="text-muted-foreground text-xs">
                                  {t("quotes.field.subtotal")}
                                </dt>
                                <dd>{formatMoney(item.subtotal, item.currency)}</dd>
                              </div>
                              {item.discountPercent > 0 && (
                                <div>
                                  <dt className="text-muted-foreground text-xs">
                                    {t("quotes.field.discount")}
                                  </dt>
                                  <dd>-{item.discountPercent}%</dd>
                                </div>
                              )}
                              <div>
                                <dt className="text-muted-foreground text-xs">
                                  {t("quotes.field.vat")}
                                </dt>
                                <dd>{item.vatPercent}%</dd>
                              </div>
                              <div>
                                <dt className="text-muted-foreground text-xs">
                                  {t("quotes.field.grandTotal")}
                                </dt>
                                <dd className="font-semibold text-primary">
                                  {formatMoney(item.grandTotal, item.currency)}
                                </dd>
                              </div>
                              <div>
                                <dt className="text-muted-foreground text-xs">
                                  {t("quotes.field.validUntil")}
                                </dt>
                                <dd>{formatDate(item.validUntil?.slice(0, 10))}</dd>
                              </div>
                              {item.ownerName && (
                                <div>
                                  <dt className="text-muted-foreground text-xs">
                                    {t("quotes.field.owner")}
                                  </dt>
                                  <dd>{item.ownerName}</dd>
                                </div>
                              )}
                              {item.submittedAt && (
                                <div>
                                  <dt className="text-muted-foreground text-xs">
                                    {t("quotes.field.submittedAt")}
                                  </dt>
                                  <dd>{formatDate(item.submittedAt)}</dd>
                                </div>
                              )}
                              {item.approvedAt && (
                                <div>
                                  <dt className="text-muted-foreground text-xs">
                                    {t("quotes.field.approvedAt")}
                                  </dt>
                                  <dd>{formatDate(item.approvedAt)}</dd>
                                </div>
                              )}
                              {item.sentAt && (
                                <div>
                                  <dt className="text-muted-foreground text-xs">
                                    {t("quotes.field.sentAt")}
                                  </dt>
                                  <dd>{formatDate(item.sentAt)}</dd>
                                </div>
                              )}
                            </dl>

                            {item.packageDescription && (
                              <div className="mb-3 text-sm">
                                <p className="text-muted-foreground text-xs mb-1">
                                  {t("quotes.field.packageDescription")}
                                </p>
                                <p className="whitespace-pre-wrap">{item.packageDescription}</p>
                              </div>
                            )}

                            {item.method === "Boq" && item.items.length > 0 && (
                              <div className="mt-3">
                                <QuoteBoqLines items={item.items} currency={item.currency} />
                              </div>
                            )}

                            {item.note && (
                              <div className="mt-3 border-t pt-3 text-sm">
                                <p className="text-muted-foreground text-xs mb-1">
                                  {t("quotes.field.note")}
                                </p>
                                <p className="whitespace-pre-wrap text-muted-foreground">
                                  {item.note}
                                </p>
                              </div>
                            )}
                          </div>
                        ))}
                      </div>
                    )}
                  </AccordionContent>
                </AccordionItem>

                <AccordionItem
                  id="project-contracts"
                  value="contracts"
                  className="scroll-mt-20 last:border-b-0 px-5"
                >
                  <AccordionTrigger className="hover:no-underline py-4">
                    <div className="flex items-center gap-3">
                      <ShoppingCart className="h-4 w-4 text-muted-foreground" />
                      <span className="font-semibold">
                        {t("operationalProjects.related.contracts")}
                      </span>
                      <Badge variant="secondary" className="ml-1">
                        {groupNumber(detail.contractCount)}
                      </Badge>
                    </div>
                  </AccordionTrigger>
                  <AccordionContent className="pb-4">
                    {detail.contracts.length === 0 ? (
                      <p className="py-2 text-sm text-muted-foreground">
                        {hiddenContractCount > 0
                          ? t("operationalProjects.cancel.hiddenContracts", {
                              count: hiddenContractCount,
                            })
                          : t("operationalProjects.related.empty")}
                      </p>
                    ) : (
                      <div className="space-y-4">
                        <div className="grid gap-4 border-y bg-muted/20 px-1 py-4 sm:grid-cols-2 2xl:grid-cols-4">
                          <ContractMetric
                            icon={ArrowDownToLine}
                            label={t("operationalProjects.contractSummary.upstream")}
                            value={formatVnd(detail.contractSummary.upstreamCurrentValue)}
                            detail={t("operationalProjects.count.contractsWithValue", {
                              count: detail.contractSummary.upstreamContractCount,
                            })}
                          />
                          <ContractMetric
                            icon={ArrowUpFromLine}
                            label={t("operationalProjects.contractSummary.downstream")}
                            value={formatVnd(detail.contractSummary.downstreamCurrentValue)}
                            detail={t("operationalProjects.count.contractsWithValue", {
                              count: detail.contractSummary.downstreamContractCount,
                            })}
                          />
                          <ContractMetric
                            icon={CircleDollarSign}
                            label={t("operationalProjects.contractSummary.paid")}
                            value={`${detail.contractSummary.paymentProgressPercent}%`}
                            detail={`${formatVnd(detail.contractSummary.paidPaymentAmount)} / ${formatVnd(detail.contractSummary.scheduledPaymentAmount)}`}
                          />
                          <ContractMetric
                            icon={ShoppingCart}
                            label={t("operationalProjects.contractSummary.active")}
                            value={String(detail.contractSummary.activeContractCount)}
                            detail={t("operationalProjects.related.contracts")}
                          />
                        </div>
                        {canViewContracts && (
                          <div className="flex justify-end">
                            <Button variant="outline" size="sm" asChild>
                              <Link to={`/admin/contracts?operationalProjectId=${detail.id}`}>
                                {t("operationalProjects.contractSummary.viewAll")}
                                <ExternalLink className="ml-2 h-3.5 w-3.5" />
                              </Link>
                            </Button>
                          </div>
                        )}
                        <div className="divide-y border-t">
                          {detail.contracts.map((item) => (
                            <div key={item.id} className="py-4 first:pt-3 last:pb-0">
                              <div className="flex items-start justify-between gap-3 mb-3">
                                <div className="flex items-center gap-2 flex-wrap">
                                  <p className="font-medium font-mono">{item.contractNumber}</p>
                                  <Badge variant="outline" className="text-xs">
                                    {t(`contracts.status.${item.status}`)}
                                  </Badge>
                                  <Badge variant="secondary" className="text-xs">
                                    {t(`contracts.type.${item.type}`)}
                                  </Badge>
                                </div>
                                <Button variant="ghost" size="sm" asChild>
                                  <Link
                                    to={`/admin/contracts/${item.id}`}
                                    aria-label={`${t("common.view")} ${item.contractNumber}`}
                                  >
                                    <ExternalLink className="h-4 w-4" />
                                  </Link>
                                </Button>
                              </div>

                              <dl className="grid grid-cols-2 gap-x-4 gap-y-2 text-sm">
                                <div>
                                  <dt className="text-muted-foreground text-xs">
                                    {t("contracts.field.value")}
                                  </dt>
                                  <dd className="font-semibold text-primary">
                                    {formatMoney(item.currentValue, item.currency)}
                                  </dd>
                                </div>
                                {item.signedDate && (
                                  <div>
                                    <dt className="text-muted-foreground text-xs">
                                      {t("contracts.field.signedDate")}
                                    </dt>
                                    <dd>{formatDate(item.signedDate)}</dd>
                                  </div>
                                )}
                                {(item.startDate || item.endDate) && (
                                  <div className="col-span-2">
                                    <dt className="text-muted-foreground text-xs">
                                      {t("contracts.field.duration")}
                                    </dt>
                                    <dd>
                                      {item.startDate && formatDate(item.startDate)}
                                      {item.startDate && item.endDate && " - "}
                                      {item.endDate && formatDate(item.endDate)}
                                    </dd>
                                  </div>
                                )}
                                {item.ownerName && (
                                  <div>
                                    <dt className="text-muted-foreground text-xs">
                                      {t("contracts.field.owner")}
                                    </dt>
                                    <dd>{item.ownerName}</dd>
                                  </div>
                                )}
                                {item.customerName && (
                                  <div>
                                    <dt className="text-muted-foreground text-xs">
                                      {t("contracts.field.customer")}
                                    </dt>
                                    <dd>{item.customerName}</dd>
                                  </div>
                                )}
                                <div>
                                  <dt className="text-muted-foreground text-xs">
                                    {t("contracts.field.counterparty")}
                                  </dt>
                                  <dd>{item.vendorName ?? item.customerName ?? "—"}</dd>
                                </div>
                              </dl>

                              <div className="mt-3 border-t pt-3">
                                <div className="flex flex-wrap items-center justify-between gap-2 text-xs">
                                  <span className="font-medium">
                                    {t("operationalProjects.contractSummary.paymentProgress")}
                                  </span>
                                  <span className="text-muted-foreground">
                                    {item.paymentProgressPercent}% ·{" "}
                                    {groupNumber(item.paidMilestoneCount)}/
                                    {groupNumber(item.paymentMilestoneCount)}
                                  </span>
                                </div>
                                <div className="mt-2 h-1.5 overflow-hidden rounded-full bg-muted">
                                  <div
                                    className="h-full rounded-full bg-success"
                                    style={{
                                      width: `${Math.min(Math.max(item.paymentProgressPercent, 0), 100)}%`,
                                    }}
                                  />
                                </div>
                              </div>

                              {item.scopeOfWork && (
                                <div className="mt-3 border-t pt-3 text-sm">
                                  <p className="text-muted-foreground text-xs mb-1">
                                    {t("contracts.field.scopeOfWork")}
                                  </p>
                                  <div className="whitespace-pre-wrap text-sm">
                                    {item.scopeOfWork}
                                  </div>
                                </div>
                              )}

                              {item.note && (
                                <div className="mt-3 border-t pt-3 text-sm">
                                  <p className="text-muted-foreground text-xs mb-1">
                                    {t("contracts.field.note")}
                                  </p>
                                  <p className="whitespace-pre-wrap text-muted-foreground">
                                    {item.note}
                                  </p>
                                </div>
                              )}
                            </div>
                          ))}
                        </div>
                      </div>
                    )}
                  </AccordionContent>
                </AccordionItem>
              </Accordion>
              {teamHistory?.projectId === detail.id && (
                <ProjectTeamHistory history={teamHistory.entries} />
              )}
            </div>

            {/* Right status & site rail: Stage-Gate Stepper progression + Site specs */}
            <aside className="order-1 min-w-0 space-y-4 xl:order-2 xl:sticky xl:top-20">
              <div className="erp-surface rounded-xl border border-border bg-card">
                {/* Keyed by status so reopening or completing the project reloads both gates. */}
                <div
                  id="project-closure"
                  key={detail.status}
                  className="divide-y divide-border/80 border-border/80 [&:not(:empty)]:border-b"
                >
                  <ProjectClosureSection projectId={detail.id} onChanged={() => void load()} />
                  <ProjectClosureSection
                    projectId={detail.id}
                    gate="ProjectClose"
                    onChanged={() => void load()}
                  />
                </div>
                <ProjectSiteDetails site={detail} compact bare />
                {detail.note && (
                  <section className="border-t border-border/80 p-5">
                    <h2 className="mb-2 text-sm font-semibold text-foreground">
                      {t("operationalProjects.field.note")}
                    </h2>
                    <p className="whitespace-pre-wrap text-sm text-muted-foreground">
                      {detail.note}
                    </p>
                  </section>
                )}
              </div>
            </aside>
          </div>
        </div>
      ) : (
        <div className="space-y-5">
          <PageHeader
            title={t("operationalProjects.title")}
            count={total}
            description={t("operationalProjects.subtitle")}
            actions={
              <>
                <Button
                  aria-label={t("common.refresh")}
                  variant="outline"
                  onClick={() => void load()}
                  disabled={loading}
                >
                  <RefreshCcw className={cn("h-4 w-4", loading && "animate-spin")} />
                </Button>
                <AdminExportButton
                  onClick={() => void exportProjects()}
                  disabled={total === 0 || exporting}
                  label={exporting ? t("common.exporting") : undefined}
                />
                {canCreate && (
                  <Button onClick={() => void openCreate()}>
                    <Plus className="mr-2 h-4 w-4" />
                    {t("operationalProjects.new")}
                  </Button>
                )}
              </>
            }
          />
          <ListPanel
            search={
              <div className="relative">
                <Search className="pointer-events-none absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-muted-foreground" />
                <Input
                  id="project-search"
                  aria-label={t("operationalProjects.filter.search")}
                  className="pl-9"
                  value={search}
                  onChange={(event) => setSearch(event.target.value)}
                  placeholder={t("operationalProjects.filter.searchPlaceholder")}
                />
              </div>
            }
            filterCount={status ? 1 : 0}
            filtersOpen={filtersOpen}
            onFiltersOpenChange={setFiltersOpen}
            onClear={
              search || status
                ? () => {
                    setSearch("");
                    setStatus("");
                  }
                : undefined
            }
            filters={
              <FieldScope>
                <Label>{t("operationalProjects.field.status")}</Label>
                <Select
                  value={status || "all"}
                  onValueChange={(value) =>
                    setStatus(value === "all" ? "" : (value as OperationalProjectStatus))
                  }
                >
                  <SelectTrigger className="mt-1">
                    <SelectValue />
                  </SelectTrigger>
                  <SelectContent>
                    <SelectItem value="all">
                      {t("operationalProjects.filter.allStatuses")}
                    </SelectItem>
                    {OPERATIONAL_PROJECT_STATUSES.map((item) => (
                      <SelectItem key={item} value={item}>
                        {t(`operationalProjects.status.${item}`)}
                      </SelectItem>
                    ))}
                  </SelectContent>
                </Select>
              </FieldScope>
            }
            footer={
              <ListPagination
                page={page}
                pageSize={100}
                total={total}
                onPageChange={setPage}
                disabled={loading}
              />
            }
          >
            {loading ? (
              <PageLoading />
            ) : error ? (
              <PageError message={error} onRetry={() => void load()} />
            ) : rows.length === 0 ? (
              search || status ? (
                <PageNoMatches
                  onClear={() => {
                    setSearch("");
                    setStatus("");
                  }}
                />
              ) : (
                <PageEmpty
                  message={t("operationalProjects.empty")}
                  action={
                    canCreate && (
                      <Button onClick={() => void openCreate()}>
                        <Plus className="mr-2 h-4 w-4" />
                        {t("operationalProjects.new")}
                      </Button>
                    )
                  }
                />
              )
            ) : (
              // One project per row, read top to bottom (NICON feedback row 34). On phones the
              // row keeps the customer, name, status and counts; wider screens add the columns.
              <div
                role="region"
                tabIndex={0}
                aria-label={t("operationalProjects.title")}
                className="overflow-x-auto"
              >
                <table className="w-full text-sm">
                  <caption className="sr-only">{t("operationalProjects.title")}</caption>
                  <thead className="border-b bg-workspace/90 text-left text-xs font-semibold text-muted-foreground">
                    <tr>
                      <th scope="col" className="whitespace-nowrap px-4 py-2.5 md:min-w-[14rem]">
                        {t("operationalProjects.field.customer")} ·{" "}
                        {t("operationalProjects.field.name")}
                      </th>
                      <th scope="col" className="whitespace-nowrap px-4 py-2.5">
                        {t("operationalProjects.field.status")}
                      </th>
                      <th
                        scope="col"
                        className="hidden whitespace-nowrap px-4 py-2.5 xl:table-cell"
                      >
                        {t("operationalProjects.field.manager")}
                      </th>
                      <th
                        scope="col"
                        className="hidden whitespace-nowrap px-4 py-2.5 xl:table-cell"
                      >
                        {t("operationalProjects.field.period")}
                      </th>
                      <th
                        scope="col"
                        className="hidden whitespace-nowrap px-4 py-2.5 text-right md:table-cell"
                      >
                        {t("operationalProjects.count.opportunities")}
                      </th>
                      <th
                        scope="col"
                        className="hidden whitespace-nowrap px-4 py-2.5 text-right md:table-cell"
                      >
                        {t("operationalProjects.count.quotes")}
                      </th>
                      <th
                        scope="col"
                        className="hidden whitespace-nowrap px-4 py-2.5 text-right md:table-cell"
                      >
                        {t("operationalProjects.count.contracts")}
                      </th>
                      <th
                        scope="col"
                        className="hidden whitespace-nowrap px-4 py-2.5 xl:table-cell"
                      >
                        {t("operationalProjects.field.updatedAt")}
                      </th>
                      <th scope="col" className="px-4 py-2.5">
                        <span className="sr-only">{t("common.actions")}</span>
                      </th>
                    </tr>
                  </thead>
                  <tbody className="divide-y">
                    {rows.map((project) => (
                      <tr
                        key={project.id}
                        data-testid="project-row"
                        className="align-top transition-colors hover:bg-muted/35"
                      >
                        <td className="px-4 py-3">
                          {/* Customer and project form one full-width link for phones. */}
                          <Link
                            to={`/admin/operational-projects/${project.id}`}
                            className="group mt-0.5 block min-h-11 [overflow-wrap:anywhere]"
                          >
                            <span className="mb-0.5 block text-muted-foreground">
                              {project.customerName}{" "}
                              <ArchivedBadge archived={project.customerArchived} />
                            </span>
                            <span className="inline-flex items-center break-all rounded border border-info/50 bg-info/8 px-1.5 py-0.5 font-mono text-xs font-semibold text-info-strong">
                              {project.code}
                            </span>
                            <span className="block font-medium text-foreground underline-offset-4 group-hover:underline group-focus-visible:underline">
                              {project.name}
                            </span>
                          </Link>
                          <p className="mt-1 text-xs text-muted-foreground tabular-nums md:hidden">
                            {t("operationalProjects.count.summary", {
                              opportunities: formatNumber(project.opportunityCount),
                              quotes: formatNumber(project.quoteCount),
                              contracts: formatNumber(project.contractCount),
                            })}
                          </p>
                        </td>
                        <td className="px-4 py-3">
                          <Badge
                            variant="outline"
                            className={cn(
                              "whitespace-nowrap",
                              operationalProjectStatusClass[project.status],
                            )}
                          >
                            {t(`operationalProjects.status.${project.status}`)}
                          </Badge>
                        </td>
                        <td className="hidden px-4 py-3 xl:table-cell">
                          {project.projectManagerName || "—"}
                        </td>
                        <td className="hidden px-4 py-3 tabular-nums xl:table-cell">
                          {project.startDate && project.endDate ? (
                            // Each date stays whole; the range may break after the dash.
                            <>
                              <span className="whitespace-nowrap">
                                {formatDate(project.startDate)} –
                              </span>{" "}
                              <span className="whitespace-nowrap">
                                {formatDate(project.endDate)}
                              </span>
                            </>
                          ) : project.startDate ? (
                            t("operationalProjects.list.periodFrom", {
                              date: formatDate(project.startDate),
                            })
                          ) : project.endDate ? (
                            t("operationalProjects.list.periodUntil", {
                              date: formatDate(project.endDate),
                            })
                          ) : (
                            "—"
                          )}
                        </td>
                        <td className="hidden px-4 py-3 text-right tabular-nums md:table-cell">
                          {formatNumber(project.opportunityCount)}
                        </td>
                        <td className="hidden px-4 py-3 text-right tabular-nums md:table-cell">
                          {formatNumber(project.quoteCount)}
                        </td>
                        <td className="hidden px-4 py-3 text-right tabular-nums md:table-cell">
                          {formatNumber(project.contractCount)}
                        </td>
                        <td className="hidden whitespace-nowrap px-4 py-3 tabular-nums xl:table-cell">
                          {formatDate(project.updatedAt)}
                        </td>
                        <td className="px-4 py-3 text-right">
                          <Button
                            variant="ghost"
                            size="icon"
                            className={cn(
                              "h-11 w-11 text-destructive hover:text-destructive",
                              !canDelete && "opacity-60",
                            )}
                            aria-disabled={!canDelete}
                            aria-label={`${t("common.delete")}: ${project.code}`}
                            onClick={() =>
                              canDelete ? void openDelete(project.id) : showDeleteBlocked()
                            }
                          >
                            <Trash2 className="h-4 w-4" aria-hidden />
                          </Button>
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            )}
          </ListPanel>
        </div>
      )}

      <Dialog open={dialogOpen} onOpenChange={setDialogOpen}>
        <DialogContent className="max-w-2xl">
          <DialogHeader>
            <DialogTitle>
              {t(detail ? "operationalProjects.edit" : "operationalProjects.new")}
            </DialogTitle>
            <DialogDescription>{t("operationalProjects.formHint")}</DialogDescription>
          </DialogHeader>
          <div className="grid gap-4 sm:grid-cols-2">
            <div className="sm:col-span-2">
              <FieldScope>
                <Label>{t("operationalProjects.field.customer")} *</Label>
                <SearchableSelect
                  required
                  value={form.customerId ? String(form.customerId) : ""}
                  onChange={(value) =>
                    setForm((current) => ({
                      ...current,
                      customerId: Number(value),
                      // The project's sector starts as its customer's.
                      businessSectorCode:
                        current.businessSectorCode ??
                        customers?.find((c) => c.id === Number(value))?.businessSectorCode ??
                        null,
                    }))
                  }
                  options={customerChoices}
                  searchPlaceholder={t("customers.picker.search")}
                  placeholder={t("operationalProjects.selectCustomer")}
                />
              </FieldScope>
            </div>
            <div className="sm:col-span-2">
              <Label htmlFor="project-name">{t("operationalProjects.field.name")} *</Label>
              <Input
                id="project-name"
                maxLength={300}
                value={form.name}
                onChange={(event) =>
                  setForm((current) => ({ ...current, name: event.target.value }))
                }
              />
            </div>
            {!detail && (
              <div className="sm:col-span-2">
                <Label htmlFor="project-code">{t("operationalProjects.field.code")} *</Label>
                <Input
                  id="project-code"
                  data-testid="operational-project-code"
                  maxLength={40}
                  value={form.code}
                  onChange={(event) => {
                    setCodeTyped(true);
                    setForm((current) => ({ ...current, code: event.target.value }));
                  }}
                  autoComplete="off"
                />
                <p className="mt-1 text-xs text-muted-foreground">
                  {t("operationalProjects.codeImmutableHint")}
                </p>
              </div>
            )}
            <div className="sm:col-span-2">
              <FieldScope>
                <Label>{t("operationalProjects.field.manager")} *</Label>
                <SearchableSelect
                  ariaLabel={t("operationalProjects.field.manager")}
                  value={form.projectManagerUserId ? String(form.projectManagerUserId) : ""}
                  onChange={(value) =>
                    setForm((current) => ({ ...current, projectManagerUserId: Number(value) }))
                  }
                  placeholder={t("people.select")}
                  // Without the right to see every project only the signed-in user and the
                  // project's current manager can be picked.
                  options={withCurrentPerson(
                    managerOptions,
                    detail?.projectManagerUserId,
                    detail?.projectManagerName,
                  )}
                />
                {!canAssignOthers && (
                  <p className="mt-1 text-xs text-muted-foreground">
                    {t("operationalProjects.managerPickHint")}
                  </p>
                )}
              </FieldScope>
            </div>
            {detail && (
              <FieldScope className="sm:col-span-2">
                <Label>{t("operationalProjects.field.status")}</Label>
                <Select
                  value={form.status}
                  onValueChange={(value) =>
                    setForm((current) => ({
                      ...current,
                      status: value as OperationalProjectStatus,
                    }))
                  }
                >
                  <SelectTrigger>
                    <SelectValue />
                  </SelectTrigger>
                  <SelectContent>
                    {OPERATIONAL_PROJECT_STATUSES.filter(
                      (item) => item !== "Completed" || form.status === "Completed",
                    ).map((item) => (
                      <SelectItem key={item} value={item}>
                        {t(`operationalProjects.status.${item}`)}
                      </SelectItem>
                    ))}
                  </SelectContent>
                </Select>
              </FieldScope>
            )}
            {cancelling && (
              <div className="space-y-2 sm:col-span-2">
                <p
                  id="project-cancel-warning"
                  className="rounded-md border border-warning/40 bg-warning-soft p-3 text-sm text-warning-strong"
                >
                  {t("operationalProjects.cancel.warning")}
                </p>
                <Label htmlFor="project-cancel-reason">
                  {t("operationalProjects.cancel.reason")} *
                </Label>
                <Textarea
                  id="project-cancel-reason"
                  aria-describedby="project-cancel-warning"
                  aria-required="true"
                  maxLength={1000}
                  value={form.reason ?? ""}
                  onChange={(event) =>
                    setForm((current) => ({ ...current, reason: event.target.value }))
                  }
                />
              </div>
            )}
            <div className="sm:col-span-2">
              <Label htmlFor="project-site-address">
                {t("operationalProjects.field.siteAddress")} *
              </Label>
              <Input
                id="project-site-address"
                maxLength={500}
                value={form.siteAddress ?? ""}
                placeholder={t("operationalProjects.siteAddress.placeholder")}
                onChange={(event) =>
                  setForm((current) => ({ ...current, siteAddress: event.target.value }))
                }
              />
            </div>
            <FieldScope>
              <Label>{t("operationalProjects.field.constructionKind")} *</Label>
              <Select
                value={form.constructionKind ?? undefined}
                onValueChange={(value) =>
                  setForm((current) => ({
                    ...current,
                    constructionKind: value as ProjectConstructionKind,
                  }))
                }
              >
                <SelectTrigger>
                  <SelectValue
                    placeholder={t("operationalProjects.constructionKind.placeholder")}
                  />
                </SelectTrigger>
                <SelectContent>
                  {PROJECT_CONSTRUCTION_KINDS.map((kind) => (
                    <SelectItem key={kind} value={kind}>
                      {t(`operationalProjects.constructionKind.${kind}`)}
                    </SelectItem>
                  ))}
                </SelectContent>
              </Select>
            </FieldScope>
            <div>
              <Label htmlFor="project-site-area">{t("operationalProjects.field.siteArea")} *</Label>
              <MoneyInput
                id="project-site-area"
                decimalScale={2}
                value={form.siteAreaM2 ?? 0}
                onChange={(next) =>
                  setForm((current) => ({ ...current, siteAreaM2: next > 0 ? next : null }))
                }
              />
            </div>
            <FieldScope className="sm:col-span-2">
              <Label>{t("operationalProjects.field.businessSector")} *</Label>
              <SearchableSelect
                ariaLabel={t("operationalProjects.field.businessSector")}
                value={form.businessSectorCode ?? ""}
                placeholder={t("operationalProjects.businessSector.placeholder")}
                searchPlaceholder={t("customers.businessSector.search")}
                onChange={(value) =>
                  setForm((current) => ({ ...current, businessSectorCode: value || null }))
                }
                options={[
                  // A sector an admin switched off still shows on projects that have it.
                  ...(form.businessSectorCode &&
                  !sectors.some((s) => s.code === form.businessSectorCode)
                    ? [{ value: form.businessSectorCode, label: form.businessSectorCode }]
                    : []),
                  ...sectors
                    .filter((s) => s.isActive || s.code === form.businessSectorCode)
                    .map((s) => ({ value: s.code, label: s.name })),
                ]}
              />
            </FieldScope>
            <div>
              <Label htmlFor="project-start">{t("operationalProjects.field.startDate")}</Label>
              <Input
                id="project-start"
                type="date"
                value={dateInput(form.startDate)}
                disabled={form.startFromContracts}
                onChange={(event) =>
                  setForm((current) => ({ ...current, startDate: event.target.value }))
                }
              />
              {form.startFromContracts && (
                <p className="mt-1 text-xs text-muted-foreground">
                  {t("operationalProjects.field.datesFromContracts")}
                </p>
              )}
            </div>
            <div>
              <Label htmlFor="project-end">{t("operationalProjects.field.endDate")}</Label>
              <Input
                id="project-end"
                type="date"
                value={dateInput(form.endDate)}
                disabled={form.endFromContracts}
                onChange={(event) =>
                  setForm((current) => ({ ...current, endDate: event.target.value }))
                }
              />
              {form.endFromContracts && (
                <p className="mt-1 text-xs text-muted-foreground">
                  {t("operationalProjects.field.datesFromContracts")}
                </p>
              )}
            </div>
            <div className="sm:col-span-2">
              <Label htmlFor="project-note">{t("operationalProjects.field.note")}</Label>
              <Textarea
                id="project-note"
                maxLength={4000}
                value={form.note ?? ""}
                onChange={(event) =>
                  setForm((current) => ({ ...current, note: event.target.value }))
                }
              />
            </div>
          </div>
          {formError && (
            <p role="alert" className="text-sm text-destructive">
              {formError}
            </p>
          )}
          <DialogFooter>
            <Button variant="outline" onClick={() => setDialogOpen(false)}>
              {t("common.cancel")}
            </Button>
            <Button disabled={saving} onClick={() => void save()}>
              {saving ? t("common.saving") : t("common.save")}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>

      <Dialog open={renameOpen} onOpenChange={setRenameOpen}>
        <DialogContent>
          <DialogHeader>
            <DialogTitle>{t("operationalProjects.rename.title")}</DialogTitle>
            <DialogDescription>{t("operationalProjects.rename.description")}</DialogDescription>
          </DialogHeader>
          <div className="space-y-4">
            <div>
              <Label htmlFor="rename-project-code">{t("operationalProjects.field.code")}</Label>
              <Input
                id="rename-project-code"
                maxLength={40}
                value={renameCode}
                onChange={(event) => setRenameCode(event.target.value)}
              />
            </div>
            <div>
              <Label htmlFor="rename-project-reason">
                {t("operationalProjects.rename.reason")}
              </Label>
              <Textarea
                id="rename-project-reason"
                maxLength={1000}
                value={renameReason}
                onChange={(event) => setRenameReason(event.target.value)}
              />
            </div>
            {renameError && <p className="text-sm text-destructive">{renameError}</p>}
          </div>
          <DialogFooter>
            <Button variant="outline" onClick={() => setRenameOpen(false)} disabled={renaming}>
              {t("common.cancel")}
            </Button>
            <Button onClick={() => void renameProject()} disabled={renaming}>
              {renaming ? t("common.saving") : t("common.save")}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>

      <DeletionImpactDialog
        open={deleteOpen}
        impact={deleteImpact}
        loading={deleteImpactLoading}
        deleting={deleting}
        error={deleteError}
        onOpenChange={(open) => {
          if (!open && !deleting) {
            setDeleteOpen(false);
            setDeleteImpact(null);
            setDeleteError(null);
          }
        }}
        onConfirm={remove}
        onCompleted={completeDelete}
      />

      <Dialog
        open={reopenOpen}
        onOpenChange={(open) => {
          if (!reopening) setReopenOpen(open);
        }}
      >
        <DialogContent className="max-w-lg">
          <DialogHeader>
            <DialogTitle>{t("operationalProjects.reopen.title")}</DialogTitle>
            <DialogDescription>{t("operationalProjects.reopen.description")}</DialogDescription>
          </DialogHeader>
          <div className="space-y-2">
            <Label htmlFor="project-reopen-reason">{t("operationalProjects.reopen.reason")}</Label>
            <Textarea
              id="project-reopen-reason"
              maxLength={1000}
              value={reopenReason}
              onChange={(event) => setReopenReason(event.target.value)}
            />
            {reopenError && (
              <p role="alert" className="text-sm text-destructive">
                {reopenError}
              </p>
            )}
          </div>
          <DialogFooter>
            <Button variant="outline" onClick={() => setReopenOpen(false)} disabled={reopening}>
              {t("common.cancel")}
            </Button>
            <Button onClick={() => void reopen()} disabled={reopening}>
              {reopening ? t("common.saving") : t("operationalProjects.reopen.action")}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>
    </AdminLayout>
  );
};

const Summary = ({ label, value, href }: { label: string; value: string; href?: string }) => (
  <div className="rounded-lg border bg-card p-4">
    <p className="text-xs text-muted-foreground">{label}</p>
    {href ? (
      <Link className="mt-1 block font-medium text-primary hover:underline" to={href}>
        {value}
      </Link>
    ) : (
      <p className="mt-1 font-medium">{value}</p>
    )}
  </div>
);

const ContractMetric = ({
  icon: Icon,
  label,
  value,
  detail,
}: {
  icon: typeof ShoppingCart;
  label: string;
  value: string;
  detail: string;
}) => (
  <div className="flex min-w-0 gap-3 px-3">
    <Icon className="mt-0.5 h-4 w-4 shrink-0 text-muted-foreground" />
    <div className="min-w-0">
      <p className="text-xs text-muted-foreground">{label}</p>
      <p className="mt-1 break-words text-base font-semibold">{value}</p>
      <p className="mt-0.5 text-xs text-muted-foreground">{detail}</p>
    </div>
  </div>
);
export default OperationalProjects;
