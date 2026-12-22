import { useUiError } from "@/hooks/useUiError";
import { OperationalProjectQuickCreate } from "@/components/admin/OperationalProjectQuickCreate";
import { OpportunityDesignCreateDialog } from "@/components/admin/OpportunityDesignCreateDialog";
import { getUiError } from "@/lib/apiError";
import { collectLookupPages } from "@/lib/pagination";
import { FieldScope } from "@/components/ui/field-scope";
import { focusFormField } from "@/lib/formFocus";
import { personOption } from "@/lib/people";
import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import { ContinuationFields } from "@/components/admin/ContractContinuations";
import { useContractContinuation } from "@/hooks/useContractContinuation";
import { Link, useNavigate, useParams, useSearchParams } from "react-router-dom";
import {
  AlertTriangle,
  FileSignature,
  FileText,
  LayoutGrid,
  List,
  Pencil,
  PenTool,
  Plus,
  RefreshCw,
  Search,
  ThumbsDown,
  Trash2,
  Trophy,
} from "lucide-react";
import AdminLayout from "@/components/layout/AdminLayout";
import { ListPanel, ListTabs, PageHeader, statusTabs } from "@/components/admin/ListLayout";
import { PersonChip } from "@/components/admin/PersonChip";
import BlockedNote from "@/components/admin/BlockedNote";
import { useI18n } from "@/lib/i18n";
import { useListExport } from "@/hooks/useListExport";
import AdminExportButton from "@/components/admin/AdminExportButton";
import { customerSelectOptions } from "@/lib/customerOptions";
import { cn, rowAction } from "@/lib/utils";
import { useToast } from "@/hooks/use-toast";
import { usePermissions } from "@/hooks/usePermissions";
import { useResponsibleOptions } from "@/hooks/useResponsibleOptions";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { extractApiError, isConcurrencyConflict } from "@/lib/apiError";
import { formatVnd, groupNumber } from "@/lib/numberFormat";
import { isOpportunityOverdue } from "@/lib/opportunityDates";
import { isContractReadyQuote } from "@/lib/contractQuotes";
import { InlineWarning, PageLoading, PageError } from "@/components/PageState";
import { DeletionImpactDialog } from "@/components/admin/DeletionImpactDialog";
import { OpportunityAssessmentPanel } from "@/components/admin/OpportunityAssessmentPanel";
import { useAppSelector } from "@/store";
import { SearchableSelect } from "@/components/ui/searchable-select";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { MoneyInput } from "@/components/ui/money-input";
import { Slider } from "@/components/ui/slider";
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
import { Tabs, TabsContent, TabsTrigger } from "@/components/ui/tabs";
import { ScrollableTabsList } from "@/components/ui/scrollable-tabs-list";
import { OPPORTUNITY_STAGE_DOT, OPPORTUNITY_STAGE_STYLES } from "@/lib/crmStatusStyles";
import {
  adminApi,
  OPPORTUNITY_STAGES,
  type CreateOpportunityRequest,
  type CustomerResponse,
  type DeletionImpactResponse,
  type MasterDataOption,
  type OpportunityActivityType,
  type OpportunityListParams,
  type OpportunityPipelineColumn,
  type OpportunityResponse,
  type OpportunityHistoryItem,
  type OpportunityOwnerOption,
  type OperationalProjectListItemResponse,
  type OpportunityStage,
  type QuoteListItemResponse,
  type UpdateOpportunityRequest,
} from "@/services/adminApi";
import {
  formatDate,
  formatDateTime,
  formatMoney,
  normalizeCurrency,
  useDisplaySettings,
} from "@/lib/displaySettings";
import { randomId } from "@/lib/randomId";

const ACTIVITY_TYPES: OpportunityActivityType[] = ["Call", "Email", "Meeting", "Note"];
const SIGNED_CONTRACT_REQUIRED_CODE = "OPPORTUNITY_SIGNED_CONTRACT_REQUIRED";

// Soft-colored pills so every stage looks equally weighted in the table + Kanban.
// A native date input takes any year unless bounded — a hand-typed 0202 would
// otherwise sail through.
const DATE_MIN = "2000-01-01";
const DATE_MAX = "2099-12-31";

const NEXT_PIPELINE_STAGE: Partial<Record<OpportunityStage, OpportunityStage>> = {
  Prospecting: "Qualification",
  Qualification: "Proposal",
  Proposal: "Negotiation",
  Negotiation: "Won",
};

const isTerminalStage = (stage: OpportunityStage) => stage === "Won" || stage === "Lost";
// Mirrors QuoteService.CreateAsync: no quotes on a lost deal, and a won deal
// takes one only while it has no winning quote yet.
const canRaiseQuote = (opportunity: OpportunityResponse) =>
  opportunity.stage !== "Lost" && !(opportunity.stage === "Won" && opportunity.wonQuoteId != null);

// An available approved quotation can prefill a contract, but an agreed deal
// can proceed directly without one.
const contractReadyQuote = (opportunity: OpportunityResponse, quotes: QuoteListItemResponse[]) =>
  quotes.find(
    (item) =>
      item.id === opportunity.wonQuoteId &&
      isContractReadyQuote(item) &&
      !opportunity.contracts.some(
        (contract) => contract.quoteId === item.id && contract.status !== "Cancelled",
      ),
  ) ??
  quotes.find(
    (item) =>
      isContractReadyQuote(item) &&
      !opportunity.contracts.some(
        (contract) => contract.quoteId === item.id && contract.status !== "Cancelled",
      ),
  );

const contractFormPath = (opportunity: OpportunityResponse, quote?: QuoteListItemResponse) => {
  const params = new URLSearchParams({ customerId: String(opportunity.customerId) });
  if (opportunity.operationalProjectId)
    params.set("operationalProjectId", String(opportunity.operationalProjectId));
  if (quote) {
    params.set("fromQuote", String(quote.id));
    params.set("quoteCode", quote.code);
  }
  params.set("opportunityId", String(opportunity.id));
  if (opportunity.sourceContractId)
    params.set("sourceContractId", String(opportunity.sourceContractId));
  if (quote && quote.grandTotal > 0) params.set("value", String(quote.grandTotal));
  if (quote?.type) params.set("quoteType", quote.type);
  return `/admin/contracts?${params.toString()}`;
};

const emptyCreate = (): CreateOpportunityRequest => ({
  name: "",
  customerId: 0,
  estimatedValue: 0,
  winProbability: 20,
  stage: "Prospecting",
});

const AdminOpportunities = () => {
  const uiError = useUiError();
  const { t, lang } = useI18n();
  const display = useDisplaySettings();
  const { toast } = useToast();
  const { has } = usePermissions();
  const navigate = useNavigate();
  const [searchParams, setSearchParams] = useSearchParams();
  const { id: routeId } = useParams();
  const [handledOpenId, setHandledOpenId] = useState<number | null>(null);

  const canManage = has(ADMIN_PERMS.opportunitiesManage);
  const canSeeAll = has(ADMIN_PERMS.opportunitiesViewAll);
  const canViewContracts = has(ADMIN_PERMS.contracts);
  const canViewQuotes = has(ADMIN_PERMS.quotes);
  const canCreateQuote = has(ADMIN_PERMS.quotesManage);
  const canCreateContract = has(ADMIN_PERMS.contractsManage);
  const canStartDesign = canManage && has(ADMIN_PERMS.operationalProjectsManage);
  const canCreateProject = has(ADMIN_PERMS.operationalProjectsManage);
  const canCreateDesignProject = canCreateProject && canManage;
  const canViewDesign = has(ADMIN_PERMS.designProjects);
  const canManageWorkPackages = has(ADMIN_PERMS.workPackagesManage);

  // ---------- data ----------
  const [rows, setRows] = useState<OpportunityResponse[]>([]);
  const [total, setTotal] = useState(0);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  const [view, setView] = useState<"table" | "pipeline">("table");
  const [pipelineColumns, setPipelineColumns] = useState<OpportunityPipelineColumn[]>([]);
  const [pipelineLoading, setPipelineLoading] = useState(false);

  const [page, setPage] = useState(1);
  // null until the first response: a count that is not known yet must not read as zero.
  const [tabCounts, setTabCounts] = useState<Record<string, number> | null>(null);
  const tabCount = tabCounts
    ? Object.values(tabCounts).reduce((sum, value) => sum + value, 0)
    : undefined;
  const [filtersOpen, setFiltersOpen] = useState(false);
  const pageSize = 20;

  // filters
  const [stageFilter, setStageFilter] = useState<OpportunityStage | "">("");
  const customerIdParam = Number(searchParams.get("customerId"));
  const [customerFilter, setCustomerFilter] = useState<number | "">(
    Number.isInteger(customerIdParam) && customerIdParam > 0 ? customerIdParam : "",
  );
  const [searchInput, setSearchInput] = useState("");
  const [search, setSearch] = useState("");
  const [minValue, setMinValue] = useState<string>("");
  const [maxValue, setMaxValue] = useState<string>("");

  useEffect(() => {
    const h = window.setTimeout(() => {
      setSearch(searchInput);
      setPage(1);
    }, 350);
    return () => window.clearTimeout(h);
  }, [searchInput]);

  // masters
  const [customers, setCustomers] = useState<CustomerResponse[]>([]);
  const customerChoices = useMemo(
    () => customerSelectOptions(customers, t("customers.field.taxId")),
    [customers, t],
  );
  const [lostReasons, setLostReasons] = useState<MasterDataOption[]>([]);
  const [salesUsers, setSalesUsers] = useState<OpportunityOwnerOption[]>([]);
  // Without see-all the only possible owner is the author, still picked by hand.
  const selfOnly = useResponsibleOptions(false);
  const [projects, setProjects] = useState<OperationalProjectListItemResponse[]>([]);
  const [projectLoading, setProjectLoading] = useState(false);
  const [projectLoadError, setProjectLoadError] = useState<string | null>(null);

  // The filters shared by the visible page and the export.
  const listFilters = useMemo(() => {
    const params: OpportunityListParams = {};
    if (stageFilter) params.stage = stageFilter;
    if (customerFilter) params.customerId = customerFilter;
    if (minValue) params.minValue = Number(minValue);
    if (maxValue) params.maxValue = Number(maxValue);
    if (search.trim()) params.search = search.trim();
    return params;
  }, [stageFilter, customerFilter, minValue, maxValue, search]);

  const fetchList = useCallback(async () => {
    setLoading(true);
    setError(null);
    try {
      const { data } = await adminApi.listOpportunities({ ...listFilters, page, pageSize });
      setRows(data.items);
      setTotal(data.total);
      setTabCounts(data.stageCounts ?? {});
    } catch (err) {
      setError(uiError(err));
    } finally {
      setLoading(false);
    }
  }, [page, listFilters, uiError]);

  const { exporting, exportList } = useListExport();
  const exportOpportunities = () =>
    exportList<OpportunityResponse>({
      filename: "opportunities",
      loadPage: (nextPage) =>
        adminApi.listOpportunities({ ...listFilters, page: nextPage, pageSize: 100 }),
      columns: [
        { header: t("opportunities.field.name"), value: "name" },
        { header: t("opportunities.field.customer"), value: (o) => o.customerName ?? "" },
        { header: t("opportunities.field.estimatedValue"), value: "estimatedValue" },
        { header: t("common.currency"), value: "currency" },
        { header: t("opportunities.field.winProbability"), value: (o) => `${o.winProbability}%` },
        {
          header: t("opportunities.field.expectedCloseDate"),
          value: (o) => (o.expectedCloseDate ? formatDate(o.expectedCloseDate) : ""),
        },
        {
          header: t("opportunities.field.stage"),
          value: (o) => t(`opportunities.stage.${o.stage}`),
        },
        { header: t("opportunities.field.owner"), value: (o) => o.ownerName ?? "" },
        { header: t("opportunities.field.createdAt"), value: (o) => formatDate(o.createdAt) },
      ],
    });

  const fetchPipeline = useCallback(async () => {
    setPipelineLoading(true);
    try {
      const { data } = await adminApi.getOpportunityPipeline({
        customerId: customerFilter || undefined,
        minValue: minValue ? Number(minValue) : undefined,
        maxValue: maxValue ? Number(maxValue) : undefined,
      });
      setPipelineColumns(data.columns);
    } catch (err) {
      toast({
        title: t("common.error"),
        description: uiError(err),
        variant: "destructive",
      });
    } finally {
      setPipelineLoading(false);
    }
  }, [customerFilter, minValue, maxValue, toast, t, uiError]);

  useEffect(() => {
    if (view === "table") void fetchList();
    else void fetchPipeline();
  }, [view, fetchList, fetchPipeline]);

  const [lookupFailed, setLookupFailed] = useState(false);
  const [lookupRevision, setLookupRevision] = useState(0);
  useEffect(() => {
    let cancelled = false;
    // Each lookup is optional for the page, but an empty picker must be explained.
    const markFailed = () => {
      if (!cancelled) setLookupFailed(true);
    };
    (async () => {
      setLookupFailed(false);
      try {
        const { data } = await collectLookupPages((page) =>
          adminApi.listCustomers({ pageSize: 100, page }),
        );
        if (!cancelled) setCustomers(data.items);
      } catch {
        markFailed();
      }
      try {
        const { data } = await adminApi.getMasterDataOptions("opportunity_lost_reason", lang);
        if (!cancelled) setLostReasons(data);
      } catch {
        markFailed();
      }
      // Owner picker is only useful for callers that can reassign
      // (canSeeAll). For plain sales the field is hidden — no need to fetch.
      if (canSeeAll) {
        try {
          const { data } = await adminApi.listOpportunityOwnerOptions();
          if (!cancelled) setSalesUsers(data);
        } catch {
          markFailed();
        }
      }
    })();
    return () => {
      cancelled = true;
    };
  }, [canSeeAll, lang, lookupRevision]);

  const customerLabel = useMemo(() => {
    const map = new Map<number, string>();
    customers.forEach((c) => map.set(c.id, c.name));
    return map;
  }, [customers]);

  // ---------- create ----------
  const [creating, setCreating] = useState(false);
  const [createForm, setCreateForm] = useState<CreateOpportunityRequest>(emptyCreate());
  const sourceContractId = Number(searchParams.get("sourceContractId")) || null;
  const continuation = useContractContinuation(sourceContractId);
  const initializedContinuation = useRef<number | null>(null);
  const createAttempt = useRef({ body: "", key: "" });
  useEffect(() => {
    if (!sourceContractId) initializedContinuation.current = null;
    if (sourceContractId) setCreating(true);
  }, [sourceContractId]);
  useEffect(() => {
    if (!continuation.source) return;
    if (initializedContinuation.current === continuation.source.id) return;
    initializedContinuation.current = continuation.source.id;
    setCreateForm({
      ...emptyCreate(),
      customerId: continuation.source.customerId,
      operationalProjectId: continuation.source.operationalProjectId,
      name: continuation.source.contractNumber,
    });
    setCreating(true);
  }, [continuation.source]);
  const [saving, setSaving] = useState(false);
  const [createError, setCreateError] = useState<string | null>(null);
  const createErrorRef = useRef<HTMLParagraphElement>(null);
  useEffect(() => {
    if (createError) createErrorRef.current?.focus();
  }, [createError]);

  const clearCreateParams = () => {
    if (!sourceContractId) return;
    setSearchParams(
      (current) => {
        const next = new URLSearchParams(current);
        next.delete("sourceContractId");
        return next;
      },
      { replace: true },
    );
  };
  const closeCreate = () => {
    if (saving) return;
    setCreating(false);
    clearCreateParams();
    setCreateError(null);
  };

  // Field messages appear after the first save attempt and follow the form as it is fixed.
  const [createAttempted, setCreateAttempted] = useState(false);
  const createFieldErrors = useMemo(() => {
    const errors: Partial<Record<"name" | "customer", string>> = {};
    if (!createForm.name.trim()) errors.name = t("opportunities.validation.nameRequired");
    if (!createForm.customerId) errors.customer = t("opportunities.validation.customerRequired");
    return errors;
  }, [createForm.name, createForm.customerId, t]);
  const createFieldError = (field: "name" | "customer") =>
    createAttempted ? createFieldErrors[field] : undefined;

  const openCreate = () => {
    clearCreateParams();
    createAttempt.current = { body: "", key: "" };
    setCreateForm(emptyCreate());
    setCreateError(null);
    setCreateAttempted(false);
    setCreating(true);
  };

  const handleCreate = async () => {
    setCreateError(null);
    setCreateAttempted(true);
    const firstInvalid = (["name", "customer"] as const).find((field) => createFieldErrors[field]);
    if (firstInvalid) {
      focusFormField(firstInvalid);
      return;
    }
    if (saving) return;
    if (!createForm.ownerUserId) {
      setCreateError(t("people.ownerRequired"));
      return;
    }
    if (
      continuation.loading ||
      continuation.error ||
      (sourceContractId && !continuation.source) ||
      (continuation.source &&
        (!continuation.reason.trim() || continuation.reason.trim().length > 2000))
    ) {
      setCreateError(continuation.error || t("continuation.validation"));
      return;
    }
    setSaving(true);
    try {
      const payload = {
        ...continuation.payload,
        ...createForm,
        name: createForm.name.trim(),
        note: createForm.note?.trim() || undefined,
        expectedCloseDate: createForm.expectedCloseDate || null,
      };
      const serialized = JSON.stringify(payload);
      if (createAttempt.current.body !== serialized)
        createAttempt.current = { body: serialized, key: randomId() };
      const created = await adminApi.createOpportunity(payload, createAttempt.current.key);
      if (continuation.source) {
        setCreating(false);
        navigate(`/admin/opportunities/${created.data.id}`);
        return;
      }
      toast({ title: t("opportunities.created") });
      setCreating(false);
      await fetchList();
    } catch (err) {
      setCreateError(uiError(err));
    } finally {
      setSaving(false);
    }
  };

  // ---------- detail + edit ----------
  const [detail, setDetail] = useState<OpportunityResponse | null>(null);
  const [detailTab, setDetailTab] = useState("general");
  const currentUserId = useAppSelector((state) => state.auth.user?.userId);
  // The server lets only the owner, or someone who sees every opportunity, change one. Assessment
  // approvers and stand-ins read it, so they get no action buttons.
  const reaches = useCallback(
    (ownerUserId?: number | null) => canSeeAll || ownerUserId === currentUserId,
    [canSeeAll, currentUserId],
  );
  const canEditDetail = canManage && reaches(detail?.ownerUserId);
  // A right the viewer holds but cannot use on this deal is drawn greyed, with the reason.
  const reachesDetail = reaches(detail?.ownerUserId);
  const reachesForQuote = reachesDetail || has(ADMIN_PERMS.quotesViewAll);
  const offersContract = reachesDetail || canCreateContract;
  const offersQuote = reachesForQuote || canCreateQuote;
  // Cổng 1: before the assessment is approved the server blocks quotes, contracts and Proposal.
  const gateBlocked = detail?.gate1Passed === false;
  const refreshDetail = async (id: number) => {
    const { data } = await adminApi.getOpportunity(id);
    setDetail(data);
    await fetchList();
  };
  const [designDialogOpen, setDesignDialogOpen] = useState(false);
  // A Project made from the opportunity's own page is linked to it at once, as the edit form would.
  const linkCreatedProject = async (opportunity: OpportunityResponse, projectId: number) => {
    try {
      const { data } = await adminApi.updateOpportunity(opportunity.id, {
        rowVersion: opportunity.rowVersion,
        name: opportunity.name,
        customerId: opportunity.customerId,
        operationalProjectId: projectId,
        ownerUserId: opportunity.ownerUserId,
        estimatedValue: opportunity.estimatedValue,
        winProbability: opportunity.winProbability,
        expectedCloseDate: opportunity.expectedCloseDate,
        note: opportunity.note,
      });
      setDetail(data);
      await fetchList();
    } catch (err) {
      toast({ title: t("common.error"), description: uiError(err), variant: "destructive" });
    }
  };
  const [deletingOpportunity, setDeletingOpportunity] = useState<OpportunityResponse | null>(null);
  const [deleteImpact, setDeleteImpact] = useState<DeletionImpactResponse | null>(null);
  const [deleteImpactLoading, setDeleteImpactLoading] = useState(false);
  const [deleteBusy, setDeleteBusy] = useState(false);
  const [deleteError, setDeleteError] = useState<string | null>(null);
  const [detailLoading, setDetailLoading] = useState(false);
  const [editing, setEditing] = useState(false);
  const [editForm, setEditForm] = useState<UpdateOpportunityRequest | null>(null);
  const [savingEdit, setSavingEdit] = useState(false);
  const [activityType, setActivityType] = useState<OpportunityActivityType>("Note");
  const [activityContent, setActivityContent] = useState("");
  const [addingActivity, setAddingActivity] = useState(false);

  const projectCustomerId = creating
    ? createForm.customerId
    : editing
      ? editForm?.customerId
      : detail?.customerId;
  useEffect(() => {
    if (!projectCustomerId || !canManage) {
      setProjects([]);
      setProjectLoadError(null);
      return;
    }
    let cancelled = false;
    setProjectLoading(true);
    setProjectLoadError(null);
    (async () => {
      try {
        const items: OperationalProjectListItemResponse[] = [];
        let pageNumber = 1;
        let total = 0;
        do {
          const { data } = await adminApi.listOperationalProjects({
            customerId: projectCustomerId,
            page: pageNumber,
            pageSize: 100,
          });
          items.push(...data.items);
          total = data.total;
          pageNumber += 1;
          if (data.items.length === 0) break;
        } while (items.length < total);
        if (!cancelled) setProjects(items);
      } catch (reason) {
        if (!cancelled) {
          setProjects([]);
          setProjectLoadError(uiError(reason));
        }
      } finally {
        if (!cancelled) setProjectLoading(false);
      }
    })();
    return () => {
      cancelled = true;
    };
  }, [projectCustomerId, canManage, uiError]);

  const projectOptions = projects
    .filter((project) => project.customerId === projectCustomerId)
    .map((project) => ({
      value: String(project.id),
      label: `${project.code} · ${project.name}`,
    }));

  // stage change UX
  const [stageTarget, setStageTarget] = useState<OpportunityStage | null>(null);
  const [changingStage, setChangingStage] = useState(false);
  const [stageError, setStageError] = useState<string | null>(null);
  const [lostReason, setLostReason] = useState<string>("");
  const [lostNote, setLostNote] = useState("");

  // Audit log tab — populated on demand when the detail dialog opens.
  const [auditItems, setAuditItems] = useState<OpportunityHistoryItem[]>([]);
  const historyActionLabel = (item: OpportunityHistoryItem) => {
    if (item.action.startsWith("opportunity.stage"))
      return item.stage
        ? t("opportunities.audit.actionStageTo", {
            stage: t(`opportunities.stage.${item.stage}`),
          })
        : t("opportunities.audit.actionStage");
    if (item.action.startsWith("opportunity.assessment"))
      return t("opportunities.audit.actionAssessment");
    if (item.action === "opportunity.design-project.create")
      return t("opportunities.audit.actionDesignProject");
    if (item.action.endsWith(".create")) return t("opportunities.audit.actionCreate");
    if (item.action.endsWith(".update")) return t("opportunities.audit.actionUpdate");
    if (item.action.endsWith(".delete")) return t("opportunities.audit.actionDelete");
    return t("opportunities.audit.actionOther");
  };
  const [auditLoading, setAuditLoading] = useState(false);

  // Quotes tab — the price is what moves an opportunity towards a contract,
  // so the detail shows every quote raised against it.
  const [opportunityQuotes, setOpportunityQuotes] = useState<QuoteListItemResponse[]>([]);
  const [quotesLoading, setQuotesLoading] = useState(false);

  const loadQuotesForOpportunity = useCallback(
    async (id: number) => {
      if (!canViewQuotes) return;
      setQuotesLoading(true);
      try {
        const { data } = await adminApi.listQuotes({ opportunityId: id, pageSize: 50 });
        setOpportunityQuotes(data.items);
      } catch {
        setOpportunityQuotes([]);
      } finally {
        setQuotesLoading(false);
      }
    },
    [canViewQuotes],
  );

  const loadAuditForOpportunity = useCallback(async (id: number) => {
    setAuditLoading(true);
    try {
      const { data } = await adminApi.getOpportunityHistory(id);
      setAuditItems(data);
    } catch {
      // audit view is a diagnostic; missing perm shouldn't break the dialog
      setAuditItems([]);
    } finally {
      setAuditLoading(false);
    }
  }, []);

  const openDetail = useCallback(
    async (
      id: number,
      options: { startEditing?: boolean; projectId?: number; tab?: string } = {},
    ) => {
      setDetailLoading(true);
      setDetail(null);
      setDetailTab(options.tab ?? "general");
      setEditing(false);
      setEditForm(null);
      setAuditItems([]);
      setOpportunityQuotes([]);
      try {
        const { data } = await adminApi.getOpportunity(id);
        setDetail(data);
        if (
          options.startEditing &&
          canManage &&
          reaches(data.ownerUserId) &&
          !isTerminalStage(data.stage)
        ) {
          setEditForm({
            rowVersion: data.rowVersion,
            name: data.name,
            customerId: data.customerId,
            operationalProjectId: options.projectId ?? data.operationalProjectId,
            ownerUserId: data.ownerUserId,
            estimatedValue: data.estimatedValue,
            winProbability: data.winProbability,
            expectedCloseDate: data.expectedCloseDate,
            note: data.note,
          });
          setEditing(true);
        }
        // Fetch audit log eagerly so the tab has data when the user switches.
        void loadAuditForOpportunity(id);
        void loadQuotesForOpportunity(id);
      } catch (err) {
        toast({
          title: t("common.error"),
          description: uiError(err),
          variant: "destructive",
        });
      } finally {
        setDetailLoading(false);
      }
    },
    [canManage, reaches, loadAuditForOpportunity, loadQuotesForOpportunity, t, toast, uiError],
  );

  // Two ways in: the /admin/opportunities/:id route that notifications link to
  // (OpportunityService.cs:524, :553), and the ?open= query other pages already
  // use (Customers.tsx:1524). The route wins when both are present.
  useEffect(() => {
    const fromRoute = Number(routeId);
    const fromQuery = Number(searchParams.get("open"));
    const openId = Number.isInteger(fromRoute) && fromRoute > 0 ? fromRoute : fromQuery;
    if (Number.isInteger(openId) && openId > 0 && handledOpenId !== openId) {
      setHandledOpenId(openId);
      const requestedProjectId = Number(searchParams.get("projectId"));
      void openDetail(openId, {
        startEditing: searchParams.get("edit") === "1",
        // A link from "Chờ tôi duyệt" opens the tab that holds the Duyệt button.
        tab: searchParams.get("tab") === "assessment" ? "assessment" : undefined,
        projectId:
          Number.isInteger(requestedProjectId) && requestedProjectId > 0
            ? requestedProjectId
            : undefined,
      });
    }
  }, [handledOpenId, openDetail, searchParams, routeId]);

  const closeDetail = () => {
    setDetail(null);
    setEditing(false);
    setEditForm(null);
    setActivityContent("");
    setStageTarget(null);
    setLostReason("");
    setLostNote("");
    if (routeId) {
      // If opened via URL path like /admin/opportunities/6, navigate back to list
      navigate("/admin/opportunities", { replace: true });
    } else if (searchParams.has("open")) {
      setSearchParams(
        (current) => {
          const next = new URLSearchParams(current);
          next.delete("open");
          return next;
        },
        { replace: true },
      );
    }
    setHandledOpenId(null);
  };

  const handleSaveEdit = async () => {
    if (!detail || !editForm) return;
    setSavingEdit(true);
    try {
      const { data } = await adminApi.updateOpportunity(detail.id, {
        ...editForm,
        name: editForm.name.trim(),
        note: editForm.note?.trim() || undefined,
        expectedCloseDate: editForm.expectedCloseDate || null,
      });
      setDetail(data);
      setEditing(false);
      if (searchParams.get("edit") === "1") {
        navigate(`/admin/opportunities/${data.id}`, { replace: true });
      }
      toast({ title: t("opportunities.updated") });
      await fetchList();
    } catch (err) {
      toast({
        title: t("common.error"),
        description: uiError(err),
        variant: "destructive",
      });
      if (isConcurrencyConflict(err)) await openDetail(detail.id, { startEditing: true });
    } finally {
      setSavingEdit(false);
    }
  };

  const handleDelete = async (id: number) => {
    const opportunity = detail?.id === id ? detail : rows.find((row) => row.id === id);
    if (!opportunity) return;
    setDeletingOpportunity(opportunity);
    setDeleteImpact(null);
    setDeleteError(null);
    setDeleteImpactLoading(true);
    try {
      const response = await adminApi.getOpportunityDeletionImpact(id);
      setDeleteImpact(response.data);
    } catch (err) {
      setDeleteError(uiError(err));
    } finally {
      setDeleteImpactLoading(false);
    }
  };

  const confirmDelete = async (confirmation: string) => {
    if (!deletingOpportunity || !deleteImpact) return null;
    setDeleteBusy(true);
    setDeleteError(null);
    try {
      const response = await adminApi.deleteOpportunity(deletingOpportunity.id, {
        planToken: deleteImpact.planToken,
        confirmation,
        rowVersion: deletingOpportunity.rowVersion,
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
    const deletedId = deletingOpportunity?.id;
    setDeletingOpportunity(null);
    setDeleteImpact(null);
    toast({ title: t("opportunities.deleted") });
    if (detail?.id === deletedId) closeDetail();
    await fetchList();
  };

  const handleAddActivity = async () => {
    if (!detail || !activityContent.trim()) return;
    setAddingActivity(true);
    try {
      await adminApi.addOpportunityActivity(detail.id, {
        type: activityType,
        content: activityContent.trim(),
      });
      setActivityContent("");
      const { data } = await adminApi.getOpportunity(detail.id);
      setDetail(data);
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

  const openStageChange = (target: OpportunityStage) => {
    setStageError(null);
    setStageTarget(target);
    setLostReason("");
    setLostNote("");
  };

  const handleChangeStage = async () => {
    if (!detail || !stageTarget) return;
    setChangingStage(true);
    setStageError(null);
    try {
      const { data } = await adminApi.changeOpportunityStage(detail.id, {
        rowVersion: detail.rowVersion,
        targetStage: stageTarget,
        lostReasonCode: stageTarget === "Lost" ? lostReason : undefined,
        lostNote: stageTarget === "Lost" ? lostNote.trim() : undefined,
      });
      setDetail(data);
      setStageTarget(null);
      toast({ title: t("opportunities.updated") });
      await fetchList();
      await openDetail(data.id);
    } catch (err) {
      const code = (err as { response?: { data?: { code?: string } } })?.response?.data?.code;
      const signedContractRequired = code === SIGNED_CONTRACT_REQUIRED_CODE;
      const message = signedContractRequired
        ? t("opportunities.stage.won.contractRequired")
        : uiError(err);
      setStageError(message);
      if (!signedContractRequired)
        toast({ title: t("common.error"), description: message, variant: "destructive" });
      if (isConcurrencyConflict(err)) await openDetail(detail.id);
    } finally {
      setChangingStage(false);
    }
  };

  // ---------- render ----------
  return (
    <AdminLayout>
      <div className="space-y-6">
        <PageHeader
          title={t("opportunities.title")}
          count={view === "table" ? tabCount : undefined}
          description={
            canSeeAll || !tabCounts
              ? t("opportunities.subtitle")
              : t("opportunities.myScopeCount").replace("{count}", groupNumber(total))
          }
          actions={
            <>
              <div className="inline-flex rounded-md border border-border bg-card p-0.5">
                <button
                  type="button"
                  className={cn(
                    "flex items-center gap-1.5 rounded-sm px-3 py-1.5 text-sm font-medium transition-colors pointer-coarse:min-h-11",
                    view === "table"
                      ? "bg-workspace text-foreground shadow-xs"
                      : "text-muted-foreground hover:text-foreground",
                  )}
                  onClick={() => setView("table")}
                  aria-pressed={view === "table"}
                >
                  <List className="h-4 w-4" /> {t("opportunities.viewToggle.table")}
                </button>
                <button
                  type="button"
                  className={cn(
                    "flex items-center gap-1.5 rounded-sm px-3 py-1.5 text-sm font-medium transition-colors pointer-coarse:min-h-11",
                    view === "pipeline"
                      ? "bg-workspace text-foreground shadow-xs"
                      : "text-muted-foreground hover:text-foreground",
                  )}
                  onClick={() => setView("pipeline")}
                  aria-pressed={view === "pipeline"}
                >
                  <LayoutGrid className="h-4 w-4" /> {t("opportunities.viewToggle.pipeline")}
                </button>
              </div>
              <Button
                variant="outline"
                onClick={() => (view === "table" ? void fetchList() : void fetchPipeline())}
              >
                <RefreshCw className="mr-1.5 h-4 w-4" /> {t("common.refresh")}
              </Button>
              {view === "table" && (
                <AdminExportButton
                  onClick={() => void exportOpportunities()}
                  disabled={total === 0 || exporting}
                  label={exporting ? t("common.exporting") : undefined}
                />
              )}
              {canManage && (
                <Button onClick={openCreate}>
                  <Plus className="mr-1.5 h-4 w-4" /> {t("opportunities.new")}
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

        {view === "table" && (
          <ListTabs
            label={t("opportunities.filter.stage")}
            tabs={statusTabs(t("common.all"), OPPORTUNITY_STAGES, tabCounts, stageFilter, (value) =>
              t(`opportunities.stage.${value}`),
            )}
            value={stageFilter}
            onChange={(next) => {
              setStageFilter(next);
              setPage(1);
            }}
          />
        )}
        <ListPanel
          search={
            view === "table" && (
              <>
                <div className="md:col-span-2">
                  <Label className="sr-only" htmlFor="opportunity-search">
                    {t("opportunities.filter.search")}
                  </Label>
                  <div className="relative">
                    <Search className="pointer-events-none absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-muted-foreground" />
                    <Input
                      id="opportunity-search"
                      value={searchInput}
                      onChange={(e) => setSearchInput(e.target.value)}
                      placeholder={t("opportunities.searchPlaceholder")}
                      className="pl-9"
                    />
                  </div>
                </div>
              </>
            )
          }
          filterCount={
            [customerFilter !== "", minValue !== "", maxValue !== ""].filter(Boolean).length
          }
          filtersOpen={filtersOpen}
          onFiltersOpenChange={setFiltersOpen}
          onClear={
            (view === "table" && (searchInput !== "" || stageFilter !== "")) ||
            [customerFilter !== "", minValue !== "", maxValue !== ""].some(Boolean)
              ? () => {
                  setSearchInput("");
                  setSearch("");
                  setStageFilter("");
                  setCustomerFilter("");
                  setMinValue("");
                  setMaxValue("");
                  setPage(1);
                }
              : undefined
          }
          filters={
            <>
              <FieldScope>
                <Label className="text-xs">{t("opportunities.filter.customer")}</Label>
                <Select
                  value={customerFilter ? String(customerFilter) : "all"}
                  onValueChange={(v) => {
                    setCustomerFilter(v === "all" ? "" : Number(v));
                    setPage(1);
                  }}
                >
                  <SelectTrigger>
                    <SelectValue placeholder={t("opportunities.filter.all")} />
                  </SelectTrigger>
                  <SelectContent>
                    <SelectItem value="all">{t("opportunities.filter.all")}</SelectItem>
                    {customers.map((c) => (
                      <SelectItem key={c.id} value={String(c.id)}>
                        {c.name}
                      </SelectItem>
                    ))}
                  </SelectContent>
                </Select>
              </FieldScope>
              <FieldScope>
                <Label className="text-xs">{t("opportunities.filter.minValue")}</Label>
                <MoneyInput
                  value={Number(minValue) || 0}
                  onChange={(value) => {
                    setMinValue(value ? String(value) : "");
                    setPage(1);
                  }}
                  aria-label={t("opportunities.filter.minValue")}
                />
              </FieldScope>
              <FieldScope>
                <Label className="text-xs">{t("opportunities.filter.maxValue")}</Label>
                <MoneyInput
                  value={Number(maxValue) || 0}
                  onChange={(value) => {
                    setMaxValue(value ? String(value) : "");
                    setPage(1);
                  }}
                  aria-label={t("opportunities.filter.maxValue")}
                />
              </FieldScope>
            </>
          }
        >
          {view === "table" ? (
            loading ? (
              <PageLoading />
            ) : error ? (
              <PageError message={error} onRetry={() => void fetchList()} />
            ) : rows.length === 0 ? (
              <div className="flex flex-col items-center gap-3 rounded-xl border border-dashed bg-blueprint-grid m-3 p-10 text-center text-sm text-muted-foreground">
                <div className="rounded-full bg-card p-3 shadow-xs ring-1 ring-border/70">
                  <Search className="h-5 w-5 text-primary/70" aria-hidden />
                </div>
                <p>{t("opportunities.empty")}</p>
                {canManage && (
                  <Button size="sm" onClick={openCreate}>
                    <Plus className="mr-1.5 h-4 w-4" /> {t("opportunities.new")}
                  </Button>
                )}
              </div>
            ) : (
              <div className="space-y-2">
                {/* Mobile / tablet card view (<lg). Keeps the row-click-to-detail
                  affordance and inline edit/delete for parity with the table. */}
                <ul className="grid gap-3 p-3 xl:hidden">
                  {rows.map((o) => {
                    const overdue = isOpportunityOverdue(o.expectedCloseDate, o.stage);
                    return (
                      <li
                        key={o.id}
                        data-testid={`opportunity-card-${o.id}`}
                        className="erp-surface erp-surface-interactive cursor-pointer rounded-xl border border-border/80 bg-card p-3.5"
                        {...rowAction(() => void openDetail(o.id))}
                      >
                        <header className="flex items-start gap-2">
                          <div className="min-w-0 flex-1">
                            <h3 className="break-words text-sm font-semibold leading-tight">
                              {o.name}
                            </h3>
                            <p className="mt-0.5 text-xs text-muted-foreground">
                              {o.customerName ??
                                customerLabel.get(o.customerId) ??
                                `#${o.customerId}`}
                            </p>
                          </div>
                          <Badge
                            variant="outline"
                            className={cn(
                              "shrink-0 gap-1.5 whitespace-nowrap font-medium",
                              OPPORTUNITY_STAGE_STYLES[o.stage],
                            )}
                          >
                            <span
                              className={cn(
                                "h-1.5 w-1.5 rounded-full",
                                OPPORTUNITY_STAGE_DOT[o.stage],
                              )}
                            />
                            {t(`opportunities.stage.${o.stage}`)}
                          </Badge>
                        </header>

                        <dl className="mt-3 grid grid-cols-2 gap-x-3 gap-y-2 text-xs">
                          <div>
                            <dt className="text-muted-foreground">
                              {t("opportunities.field.estimatedValue")}
                            </dt>
                            <dd className="tabular-nums font-medium">
                              {formatMoney(o.estimatedValue, o.currency)}
                            </dd>
                          </div>
                          <div>
                            <dt className="text-muted-foreground">
                              {t("opportunities.field.winProbability")}
                            </dt>
                            <dd className="font-medium">{groupNumber(o.winProbability)}%</dd>
                          </div>
                          <div>
                            <dt className="text-muted-foreground">
                              {t("opportunities.field.expectedCloseDate")}
                            </dt>
                            <dd
                              className={cn(
                                "font-medium",
                                overdue && "flex items-center gap-1 text-destructive",
                              )}
                            >
                              {overdue && (
                                <AlertTriangle
                                  className="h-3 w-3"
                                  aria-label={t("opportunities.overdue")}
                                />
                              )}
                              {o.expectedCloseDate ? formatDate(o.expectedCloseDate) : "—"}
                            </dd>
                          </div>
                          {canSeeAll && (
                            <div>
                              <dt className="text-muted-foreground">
                                {t("opportunities.field.owner")}
                              </dt>
                              <dd className="truncate font-medium">{o.ownerName ?? "—"}</dd>
                            </div>
                          )}
                        </dl>

                        {canManage && (
                          <footer
                            className="mt-3 flex flex-wrap items-center justify-end gap-1 border-t pt-2"
                            onClick={(e) => e.stopPropagation()}
                          >
                            {!isTerminalStage(o.stage) && (
                              <Button
                                variant="ghost"
                                size="icon"
                                disabled={!reaches(o.ownerUserId)}
                                onClick={() => void openDetail(o.id, { startEditing: true })}
                                title={t("common.edit")}
                                aria-label={t("common.edit")}
                              >
                                <Pencil className="h-4 w-4" />
                              </Button>
                            )}
                            <Button
                              variant="ghost"
                              size="icon"
                              className="text-muted-foreground hover:bg-destructive/10 hover:text-destructive"
                              disabled={!reaches(o.ownerUserId)}
                              onClick={() => void handleDelete(o.id)}
                              title={t("common.delete")}
                              aria-label={t("common.delete")}
                            >
                              <Trash2 className="h-4 w-4" />
                            </Button>
                            {!reaches(o.ownerUserId) && <BlockedNote reason="notOwner" />}
                          </footer>
                        )}
                      </li>
                    );
                  })}
                </ul>

                {/* Desktop table view (xl+) */}
                <div
                  role="region"
                  tabIndex={0}
                  aria-label={t("nav.opportunities")}
                  className="hidden overflow-x-auto xl:block"
                >
                  <table className="w-full divide-y text-sm">
                    <thead className="border-b bg-workspace/90 text-[11px] font-semibold text-muted-foreground">
                      <tr>
                        <th scope="col" className="whitespace-nowrap py-2.5 pl-3 pr-1.5 text-left">
                          {t("opportunities.field.name")}
                        </th>
                        <th scope="col" className="whitespace-nowrap px-1.5 py-2.5 text-left">
                          {t("opportunities.field.customer")}
                        </th>
                        <th scope="col" className="whitespace-nowrap px-1.5 py-2.5 text-right">
                          {t("opportunities.field.estimatedValue")}
                        </th>
                        <th scope="col" className="whitespace-nowrap px-1.5 py-2.5 text-left">
                          {t("opportunities.field.winProbability")}
                        </th>
                        <th scope="col" className="whitespace-nowrap px-1.5 py-2.5 text-left">
                          {t("opportunities.field.expectedCloseDate")}
                        </th>
                        <th scope="col" className="whitespace-nowrap px-1.5 py-2.5 text-left">
                          {t("opportunities.field.stage")}
                        </th>
                        {canSeeAll && (
                          <th scope="col" className="whitespace-nowrap px-1.5 py-2.5 text-left">
                            {t("opportunities.field.owner")}
                          </th>
                        )}
                        {canManage && (
                          <th scope="col" className="py-2.5 pl-1 pr-2">
                            <span className="sr-only">{t("common.actions")}</span>
                          </th>
                        )}
                      </tr>
                    </thead>
                    <tbody className="divide-y divide-border/80">
                      {rows.map((o) => {
                        const customerDisplay =
                          o.customerName ?? customerLabel.get(o.customerId) ?? `#${o.customerId}`;
                        const overdue = isOpportunityOverdue(o.expectedCloseDate, o.stage);
                        return (
                          <tr
                            key={o.id}
                            className="group cursor-pointer transition-colors hover:bg-muted/35"
                            {...rowAction(() => void openDetail(o.id))}
                          >
                            <td
                              className="max-w-[140px] truncate py-2.5 pl-3 pr-1.5 text-[13px] font-medium text-foreground"
                              title={o.name}
                            >
                              {o.name}
                            </td>
                            <td className="max-w-[124px] px-1.5 py-2.5 text-[13px] text-muted-foreground">
                              <span className="inline-flex max-w-full items-center gap-1.5">
                                <span
                                  className="inline-flex h-5 w-5 shrink-0 items-center justify-center rounded border border-border/80 bg-muted font-mono text-[11px] font-semibold text-muted-foreground"
                                  aria-hidden
                                >
                                  {customerDisplay.trim().slice(0, 1)}
                                </span>
                                <span className="truncate" title={customerDisplay}>
                                  {customerDisplay}
                                </span>
                              </span>
                            </td>
                            <td className="whitespace-nowrap px-1.5 py-2.5 text-right font-mono text-xs font-semibold tabular-nums text-foreground">
                              {formatMoney(o.estimatedValue, o.currency)}
                            </td>
                            <td className="whitespace-nowrap px-1.5 py-2.5 text-xs tabular-nums">
                              <span className="inline-flex items-center gap-1.5">
                                <span className="h-1.5 w-6 overflow-hidden rounded-full bg-muted/80">
                                  <span
                                    className={cn(
                                      "block h-full rounded-full",
                                      o.winProbability >= 70
                                        ? "bg-success"
                                        : o.winProbability >= 40
                                          ? "bg-info"
                                          : "bg-warning",
                                    )}
                                    style={{
                                      width: `${Math.min(100, Math.max(0, o.winProbability))}%`,
                                    }}
                                  />
                                </span>
                                <span className="font-mono font-medium text-foreground/85">
                                  {groupNumber(o.winProbability)}%
                                </span>
                              </span>
                            </td>
                            <td className="whitespace-nowrap px-1.5 py-2.5 text-xs tabular-nums">
                              {o.expectedCloseDate ? (
                                <span
                                  className={
                                    overdue
                                      ? "inline-flex items-center gap-1 rounded border border-danger/50 bg-danger/8 px-1.5 py-0.5 font-mono text-[11px] font-semibold text-danger-strong"
                                      : "font-mono text-[11px] text-muted-foreground"
                                  }
                                >
                                  {overdue && (
                                    <AlertTriangle
                                      className="h-3 w-3"
                                      aria-label={t("opportunities.overdue")}
                                    />
                                  )}
                                  {formatDate(o.expectedCloseDate)}
                                </span>
                              ) : (
                                <span className="text-muted-foreground">—</span>
                              )}
                            </td>
                            <td className="whitespace-nowrap px-1.5 py-2.5">
                              <Badge
                                variant="outline"
                                className={cn(
                                  "gap-1.5 whitespace-nowrap px-2 py-0.5 text-[11px] font-medium",
                                  OPPORTUNITY_STAGE_STYLES[o.stage],
                                )}
                              >
                                <span
                                  className={cn(
                                    "h-1.5 w-1.5 rounded-full",
                                    OPPORTUNITY_STAGE_DOT[o.stage],
                                  )}
                                />
                                {t(`opportunities.stage.${o.stage}`)}
                              </Badge>
                            </td>
                            {canSeeAll && (
                              <td className="max-w-[112px] whitespace-nowrap px-1.5 py-2.5 text-xs">
                                <PersonChip
                                  name={o.ownerName}
                                  size="xs"
                                  className="max-w-[106px]"
                                />
                              </td>
                            )}
                            {canManage && (
                              <td className="whitespace-nowrap py-2 pl-1 pr-2 text-right">
                                <div
                                  className="row-actions-reveal flex justify-end gap-0.5"
                                  title={
                                    reaches(o.ownerUserId)
                                      ? undefined
                                      : t("common.blocked.notOwner")
                                  }
                                >
                                  {!isTerminalStage(o.stage) && (
                                    <Button
                                      variant="ghost"
                                      size="icon"
                                      className="h-7 w-7"
                                      disabled={!reaches(o.ownerUserId)}
                                      onClick={(e) => {
                                        e.stopPropagation();
                                        void openDetail(o.id, { startEditing: true });
                                      }}
                                      title={t("common.edit")}
                                      aria-label={t("common.edit")}
                                    >
                                      <Pencil className="h-3.5 w-3.5" />
                                    </Button>
                                  )}
                                  <Button
                                    variant="ghost"
                                    size="icon"
                                    disabled={!reaches(o.ownerUserId)}
                                    onClick={(e) => {
                                      e.stopPropagation();
                                      void handleDelete(o.id);
                                    }}
                                    title={t("common.delete")}
                                    aria-label={t("common.delete")}
                                    className="h-7 w-7 text-muted-foreground hover:bg-destructive/10 hover:text-destructive"
                                  >
                                    <Trash2 className="h-3.5 w-3.5" />
                                  </Button>
                                </div>
                              </td>
                            )}
                          </tr>
                        );
                      })}
                    </tbody>
                  </table>
                </div>
              </div>
            )
          ) : pipelineLoading ? (
            <PageLoading />
          ) : (
            // Horizontal-scroll Kanban track so all 6 stage columns keep readable 264px width
            // without clipping Vietnamese stage labels or wrapping currency symbols.
            <div className="flex gap-3.5 overflow-x-auto p-4">
              {pipelineColumns.map((col) => (
                <div
                  key={col.stage}
                  className="flex w-[272px] shrink-0 flex-col rounded-xl border border-border/80 bg-workspace/75 erp-surface"
                >
                  <div className="rounded-t-xl border-b border-border/75 bg-card px-3.5 py-3">
                    <div className="flex items-center justify-between gap-2">
                      <div className="flex min-w-0 items-center gap-2">
                        <span
                          className={cn(
                            "h-2.5 w-2.5 shrink-0 rounded-full",
                            OPPORTUNITY_STAGE_DOT[col.stage],
                          )}
                        />
                        <span className="text-[13px] font-semibold leading-snug text-foreground">
                          {t(`opportunities.stage.${col.stage}`)}
                        </span>
                      </div>
                      <span className="inline-flex shrink-0 items-center rounded-full bg-muted px-2 py-0.5 font-mono text-[11px] font-semibold tabular-nums text-foreground">
                        {groupNumber(col.count)}
                      </span>
                    </div>
                    <div className="mt-1 whitespace-nowrap font-mono text-xs font-semibold text-foreground tabular-nums">
                      {t("opportunities.pipeline.total")
                        .replace("{count}", groupNumber(col.count))
                        .replace("{value}", formatVnd(col.totalValue))}
                    </div>
                  </div>
                  <div className="flex-1 space-y-2.5 p-2.5 min-h-[140px]">
                    {col.items.length === 0 ? (
                      <div className="rounded-lg border border-dashed border-border/80 bg-card/60 py-8 text-center text-xs text-muted-foreground">
                        {t("opportunities.pipeline.empty")}
                      </div>
                    ) : (
                      col.items.map((o) => {
                        const overdue = isOpportunityOverdue(o.expectedCloseDate, o.stage);
                        return (
                          <button
                            key={o.id}
                            type="button"
                            className={cn(
                              "group w-full rounded-xl border bg-card p-3.5 text-left text-xs transition-all hover:border-info/30 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring erp-surface erp-surface-interactive",
                              overdue ? "border-danger/30 bg-danger-soft" : "border-border/80",
                            )}
                            onClick={() => void openDetail(o.id)}
                          >
                            <div className="line-clamp-2 text-sm font-semibold leading-snug text-foreground group-hover:text-primary transition-colors">
                              {o.name}
                            </div>
                            <div className="mt-1 truncate text-xs text-muted-foreground">
                              {o.customerName ?? `#${o.customerId}`}
                            </div>
                            <div className="mt-2.5 flex items-center justify-between gap-2 border-t border-border/60 pt-2">
                              <span className="whitespace-nowrap text-xs font-semibold tabular-nums text-foreground">
                                {formatMoney(o.estimatedValue, o.currency)}
                              </span>
                              <span className="shrink-0 rounded-full bg-muted px-2 py-0.5 text-[11px] font-medium tabular-nums text-muted-foreground">
                                {groupNumber(o.winProbability)}%
                              </span>
                            </div>
                            {o.expectedCloseDate && (
                              <div
                                className={cn(
                                  "mt-1.5 flex items-center gap-1 text-xs",
                                  overdue
                                    ? "font-medium text-danger-strong"
                                    : "text-muted-foreground",
                                )}
                              >
                                {overdue && <AlertTriangle className="h-3.5 w-3.5 shrink-0" />}
                                <span>{formatDate(o.expectedCloseDate)}</span>
                                {overdue && <span>· {t("opportunities.overdue")}</span>}
                              </div>
                            )}
                          </button>
                        );
                      })
                    )}
                  </div>
                </div>
              ))}
            </div>
          )}

          {view === "table" && total > pageSize && (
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

      {/* ---------- Create dialog ---------- */}
      <Dialog open={creating} onOpenChange={(o) => !o && closeCreate()}>
        {/* A minmax(0,1fr) column keeps a long project or customer name from
        widening the dialog past the viewport; only the body scrolls. */}
        <DialogContent className="grid max-h-[90dvh] grid-cols-[minmax(0,1fr)] grid-rows-[auto_minmax(0,1fr)_auto] gap-5 overflow-hidden sm:max-w-3xl">
          <DialogHeader>
            <DialogTitle>{t("opportunities.new")}</DialogTitle>
            <DialogDescription>{t("opportunities.subtitle")}</DialogDescription>
          </DialogHeader>
          <div className="-mx-4 min-h-0 space-y-5 overflow-y-auto px-4 py-1 sm:-mx-6 sm:px-6">
            {createError && (
              <p
                ref={createErrorRef}
                tabIndex={-1}
                role="alert"
                className="text-destructive text-sm"
              >
                {createError}
              </p>
            )}
            <ContinuationFields context={continuation} />
            <FieldScope data-form-field="name">
              <Label htmlFor="opportunity-create-name">{t("opportunities.field.name")} *</Label>
              <Input
                id="opportunity-create-name"
                value={createForm.name}
                aria-invalid={createFieldError("name") ? true : undefined}
                aria-describedby={
                  createFieldError("name") ? "opportunity-create-name-error" : undefined
                }
                onChange={(e) => setCreateForm({ ...createForm, name: e.target.value })}
              />
              {createFieldError("name") && (
                <p id="opportunity-create-name-error" className="mt-1 text-xs text-destructive">
                  {createFieldError("name")}
                </p>
              )}
            </FieldScope>
            <div className="grid gap-5 sm:grid-cols-2">
              <FieldScope data-form-field="customer">
                <Label>{t("opportunities.field.customer")} *</Label>
                <SearchableSelect
                  aria-invalid={createFieldError("customer") ? true : undefined}
                  aria-describedby={
                    createFieldError("customer") ? "opportunity-create-customer-error" : undefined
                  }
                  disabled={!!continuation.source}
                  value={createForm.customerId ? String(createForm.customerId) : ""}
                  onChange={(v) =>
                    setCreateForm({
                      ...createForm,
                      customerId: Number(v),
                      operationalProjectId: null,
                    })
                  }
                  options={customerChoices}
                  searchPlaceholder={t("customers.picker.search")}
                  placeholder={t("customers.picker.select")}
                />
                {createFieldError("customer") && (
                  <p
                    id="opportunity-create-customer-error"
                    className="mt-1 text-xs text-destructive"
                  >
                    {createFieldError("customer")}
                  </p>
                )}
              </FieldScope>
              <FieldScope>
                <Label>{t("opportunities.field.owner")} *</Label>
                <SearchableSelect
                  value={createForm.ownerUserId ? String(createForm.ownerUserId) : ""}
                  onChange={(v) => setCreateForm({ ...createForm, ownerUserId: Number(v) })}
                  ariaLabel={t("opportunities.field.owner")}
                  placeholder={t("people.select")}
                  options={
                    canSeeAll ? salesUsers.map((person) => personOption(person, t)) : selfOnly
                  }
                />
              </FieldScope>
            </div>
            <FieldScope>
              <Label>{t("opportunities.field.operationalProject")}</Label>
              <SearchableSelect
                value={
                  createForm.operationalProjectId ? String(createForm.operationalProjectId) : null
                }
                onChange={(value) =>
                  setCreateForm({ ...createForm, operationalProjectId: Number(value) })
                }
                options={projectOptions}
                disabled={!createForm.customerId || projectLoading || !!projectLoadError}
                ariaLabel={t("opportunities.field.operationalProject")}
                placeholder={t("opportunities.project.select")}
              />
              {projectLoadError ? (
                <p role="alert" className="text-sm text-destructive">
                  {projectLoadError}
                </p>
              ) : !createForm.customerId ? (
                <p className="mt-1 text-xs text-muted-foreground">
                  {t("opportunities.project.chooseCustomerFirst")}
                </p>
              ) : (
                !projectLoading && (
                  <div className="mt-1 space-y-1">
                    {projectOptions.length === 0 && (
                      <p className="text-xs text-muted-foreground">
                        {t("opportunities.project.noneForCustomer")}
                      </p>
                    )}
                    {/* Sales often meet a new job before its project exists: create it here. */}
                    {canCreateProject && (
                      <OperationalProjectQuickCreate
                        key={createForm.customerId}
                        customerId={createForm.customerId}
                        suggestedName={createForm.name}
                        onCreated={(project) => {
                          setProjects((current) => [
                            ...current,
                            {
                              ...project,
                              opportunityCount: 0,
                              quoteCount: 0,
                            } as OperationalProjectListItemResponse,
                          ]);
                          setCreateForm((current) => ({
                            ...current,
                            operationalProjectId: project.id,
                          }));
                          toast({
                            title: t("opportunities.project.quickCreated", {
                              code: project.code,
                              name: project.name,
                            }),
                          });
                        }}
                      />
                    )}
                  </div>
                )
              )}
            </FieldScope>
            <div className="grid gap-5 sm:grid-cols-2">
              <FieldScope>
                <Label>
                  {t("opportunities.field.estimatedValue")}
                  <span className="ml-1 font-normal text-muted-foreground">
                    ({display.currency})
                  </span>
                </Label>
                <MoneyInput
                  value={createForm.estimatedValue}
                  onChange={(estimatedValue) => setCreateForm({ ...createForm, estimatedValue })}
                  placeholder="0"
                />
              </FieldScope>
              <FieldScope>
                <Label>{t("opportunities.field.winProbability")}</Label>
                <div className="flex items-center gap-2">
                  <Slider
                    min={0}
                    max={100}
                    step={5}
                    value={[createForm.winProbability]}
                    onValueChange={([next]) =>
                      setCreateForm({ ...createForm, winProbability: next })
                    }
                    className="flex-1"
                  />
                  <Input
                    type="number"
                    min={0}
                    max={100}
                    value={createForm.winProbability}
                    onChange={(e) =>
                      setCreateForm({ ...createForm, winProbability: Number(e.target.value) })
                    }
                    className="w-20"
                  />
                </div>
              </FieldScope>
            </div>
            <div className="grid gap-5 sm:grid-cols-2">
              <FieldScope>
                <Label>{t("opportunities.field.expectedCloseDate")}</Label>
                <Input
                  type="date"
                  min={DATE_MIN}
                  max={DATE_MAX}
                  value={createForm.expectedCloseDate?.slice(0, 10) ?? ""}
                  onChange={(e) =>
                    setCreateForm({ ...createForm, expectedCloseDate: e.target.value || null })
                  }
                />
              </FieldScope>
              <FieldScope>
                <Label>{t("opportunities.field.stage")}</Label>
                <Input value={t("opportunities.stage.Prospecting")} disabled />
              </FieldScope>
            </div>
            <FieldScope>
              <Label>{t("opportunities.field.note")}</Label>
              <Textarea
                rows={4}
                value={createForm.note ?? ""}
                onChange={(e) => setCreateForm({ ...createForm, note: e.target.value })}
              />
            </FieldScope>
          </div>
          <DialogFooter className="gap-2 border-t pt-4">
            <Button variant="outline" onClick={closeCreate} disabled={saving}>
              {t("common.cancel")}
            </Button>
            <Button onClick={() => void handleCreate()} disabled={saving}>
              {t("opportunities.new")}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>

      {/* ---------- Detail dialog ---------- */}
      <Dialog open={!!detail || detailLoading} onOpenChange={(o) => !o && closeDetail()}>
        {/* One height on every tab. On phones the dialog also scrolls, so a tall header cannot squeeze the tab body. */}
        <DialogContent
          className="grid h-[90dvh] w-[95vw] grid-cols-[minmax(0,1fr)] grid-rows-[auto_minmax(20rem,1fr)_auto] overflow-y-auto sm:h-[min(94dvh,56rem)] sm:max-w-3xl sm:grid-rows-[auto_minmax(0,1fr)_auto] sm:overflow-hidden"
          data-testid="opportunity-detail-dialog"
        >
          {detailLoading && !detail ? (
            <>
              <DialogHeader className="sr-only">
                <DialogTitle>{t("common.loading")}</DialogTitle>
              </DialogHeader>
              <PageLoading />
            </>
          ) : (
            detail && (
              <>
                <DialogHeader className="min-w-0 space-y-3 pr-5 text-left">
                  <div className="flex flex-col items-start gap-2 sm:flex-row sm:justify-between sm:gap-4">
                    <DialogTitle className="min-w-0 text-lg leading-snug [overflow-wrap:anywhere]">
                      {detail.name}
                    </DialogTitle>
                    <Badge
                      variant="outline"
                      className={cn(
                        "shrink-0 gap-1.5 whitespace-nowrap font-medium",
                        OPPORTUNITY_STAGE_STYLES[detail.stage],
                      )}
                    >
                      <span
                        className={cn(
                          "h-1.5 w-1.5 rounded-full",
                          OPPORTUNITY_STAGE_DOT[detail.stage],
                        )}
                      />
                      {t(`opportunities.stage.${detail.stage}`)}
                    </Badge>
                  </div>
                  <DialogDescription className="break-words text-sm leading-5">
                    {detail.sourceContractId && canViewContracts && (
                      <Link
                        className="mr-2 underline"
                        to={`/admin/contracts/${detail.sourceContractId}`}
                      >
                        {t("continuation.source")}
                      </Link>
                    )}
                    {detail.customerName ??
                      customerLabel.get(detail.customerId) ??
                      `#${detail.customerId}`}
                    {detail.ownerName && <> · {detail.ownerName}</>}
                  </DialogDescription>
                  <dl
                    className={cn(
                      "grid grid-cols-[minmax(0,1fr)_auto] gap-x-5 border-b pb-3 text-sm",
                      detailTab === "assessment" && "hidden",
                    )}
                  >
                    <div className="min-w-0">
                      <dt className="text-xs text-muted-foreground">
                        {t("opportunities.field.estimatedValue")}
                      </dt>
                      <dd className="mt-1 whitespace-nowrap text-base font-semibold tabular-nums text-foreground">
                        {formatMoney(detail.estimatedValue, detail.currency)}
                      </dd>
                    </div>
                    <div>
                      <dt className="text-xs text-muted-foreground">
                        {t("opportunities.field.winProbability")}
                      </dt>
                      <dd className="mt-1 text-base font-semibold tabular-nums text-foreground">
                        {groupNumber(detail.winProbability)}%
                      </dd>
                    </div>
                  </dl>
                  {/* Terminal actions remain prominent, but Contract signed is valid
                    only after the Opportunity reaches Negotiation. */}
                  {canManage && detail.stage !== "Won" && detail.stage !== "Lost" && (
                    <div className="flex flex-wrap gap-2 pt-2">
                      {detail.stage === "Negotiation" && (
                        <Button
                          size="sm"
                          onClick={() => openStageChange("Won")}
                          disabled={changingStage || !canEditDetail}
                        >
                          <Trophy className="mr-1.5 h-4 w-4" />
                          {t("opportunities.action.markWon")}
                        </Button>
                      )}
                      <Button
                        size="sm"
                        variant="outline"
                        className="text-destructive hover:text-destructive"
                        onClick={() => openStageChange("Lost")}
                        disabled={changingStage || !canEditDetail}
                      >
                        <ThumbsDown className="mr-1.5 h-4 w-4" />
                        {t("opportunities.action.markLost")}
                      </Button>
                    </div>
                  )}
                  {/* Sales may agree a value directly or send a quotation first. */}
                  {/* Steps the deal allows stay visible; a missing permission is explained
                      instead of hiding the button, so staff know whom to ask. */}
                  {(detail.stage !== "Lost" || canRaiseQuote(detail)) && (
                    <div className="flex flex-wrap gap-2 pt-2">
                      {detail.stage !== "Lost" && offersContract && (
                        <Button
                          size="sm"
                          variant={detail.stage === "Negotiation" ? "outline" : "default"}
                          data-testid="opportunity-create-contract"
                          disabled={!canCreateContract || gateBlocked || !reachesDetail}
                          aria-describedby={
                            canCreateContract ? undefined : "opportunity-create-contract-blocked"
                          }
                          onClick={() => {
                            const quote = contractReadyQuote(detail, opportunityQuotes);
                            navigate(contractFormPath(detail, quote));
                          }}
                        >
                          <FileSignature className="mr-1.5 h-4 w-4" />
                          {t("opportunities.action.createContract")}
                        </Button>
                      )}
                      {canRaiseQuote(detail) && offersQuote && (
                        <Button
                          size="sm"
                          variant="outline"
                          data-testid="opportunity-create-quote"
                          disabled={!canCreateQuote || gateBlocked || !reachesForQuote}
                          aria-describedby={
                            canCreateQuote ? undefined : "opportunity-create-quote-blocked"
                          }
                          onClick={() =>
                            navigate(`/admin/quotes?create=1&opportunityId=${detail.id}`)
                          }
                        >
                          <Plus className="mr-1.5 h-4 w-4" />
                          {t("opportunities.action.createQuote")}
                        </Button>
                      )}
                      {canStartDesign &&
                        detail.stage !== "Lost" &&
                        (detail.designProjectId ? (
                          <Button
                            size="sm"
                            variant="outline"
                            data-testid="opportunity-open-design-project"
                            disabled={!canViewDesign}
                            onClick={() =>
                              navigate(`/admin/design-projects/${detail.designProjectId}`)
                            }
                          >
                            <PenTool className="mr-1.5 h-4 w-4" />
                            {t(
                              canViewDesign
                                ? "opportunities.action.openDesignProject"
                                : "opportunities.action.designProjectCreated",
                            )}
                          </Button>
                        ) : (
                          <Button
                            size="sm"
                            variant="outline"
                            data-testid="opportunity-create-design-project"
                            disabled={!reachesDetail || !canCreateDesignProject}
                            onClick={() => setDesignDialogOpen(true)}
                          >
                            <PenTool className="mr-1.5 h-4 w-4" />
                            {t("opportunities.action.createDesignProject")}
                          </Button>
                        ))}
                      {detail.stage !== "Lost" && offersContract && !canCreateContract && (
                        <p
                          id="opportunity-create-contract-blocked"
                          className="w-full text-xs text-muted-foreground"
                        >
                          {t("opportunities.action.createContractBlocked")}
                        </p>
                      )}
                      {canRaiseQuote(detail) && offersQuote && !canCreateQuote && (
                        <p
                          id="opportunity-create-quote-blocked"
                          className="w-full text-xs text-muted-foreground"
                        >
                          {t("opportunities.action.createQuoteBlocked")}
                        </p>
                      )}
                      {!reachesDetail && (canManage || canCreateContract || canCreateQuote) && (
                        <BlockedNote reason="notOwner" />
                      )}
                      {gateBlocked && detailTab !== "assessment" && (
                        <div className="w-full" data-testid="opportunity-gate1-blocked">
                          <InlineWarning
                            message={t("opportunities.assessment.gateBlocked")}
                            action={
                              <Button
                                size="sm"
                                variant="outline"
                                data-testid="opportunity-open-assessment"
                                onClick={() => setDetailTab("assessment")}
                              >
                                {t("opportunities.assessment.open")}
                              </Button>
                            }
                          />
                        </div>
                      )}
                    </div>
                  )}
                </DialogHeader>

                <Tabs
                  value={detailTab}
                  onValueChange={setDetailTab}
                  className="flex min-h-0 min-w-0 flex-col"
                >
                  <ScrollableTabsList
                    previousLabel={t("common.prev")}
                    nextLabel={t("common.next")}
                    className="shrink-0"
                  >
                    <TabsTrigger className="h-12 shrink-0" value="general">
                      {t("opportunities.tab.general")}
                    </TabsTrigger>
                    <TabsTrigger
                      className="h-12 shrink-0"
                      value="assessment"
                      data-testid="opportunity-assessment-tab"
                    >
                      {t("opportunities.tab.assessment")}
                    </TabsTrigger>
                    {canViewQuotes && (
                      <TabsTrigger
                        className="h-12 shrink-0"
                        value="quotes"
                        data-testid="opportunity-quotes-tab"
                      >
                        {t("opportunities.tab.quotes")} ({groupNumber(opportunityQuotes.length)})
                      </TabsTrigger>
                    )}
                    <TabsTrigger className="h-12 shrink-0" value="timeline">
                      {t("opportunities.tab.timeline")} ({groupNumber(detail.activities.length)})
                    </TabsTrigger>
                    <TabsTrigger className="h-12 shrink-0" value="audit">
                      {t("opportunities.tab.history")} ({groupNumber(auditItems.length)})
                    </TabsTrigger>
                  </ScrollableTabsList>

                  <TabsContent
                    value="general"
                    className="min-h-0 flex-1 space-y-4 overflow-y-auto overscroll-contain pr-1 pt-3"
                  >
                    {!editing ? (
                      <div className="grid grid-cols-2 gap-4 text-sm">
                        <div>
                          <div className="text-xs text-muted-foreground">
                            {t("opportunities.field.customer")}
                          </div>
                          <div>{detail.customerName ?? `#${detail.customerId}`}</div>
                        </div>
                        <div>
                          <div className="text-xs text-muted-foreground">
                            {t("opportunities.field.owner")}
                          </div>
                          <div>
                            {detail.ownerName ??
                              (detail.ownerUserId ? `#${detail.ownerUserId}` : "—")}
                          </div>
                        </div>
                        <div className="col-span-2">
                          <div className="text-xs text-muted-foreground">
                            {t("opportunities.field.operationalProject")}
                          </div>
                          <div>
                            {projects.find((project) => project.id === detail.operationalProjectId)
                              ?.name ??
                              (detail.operationalProjectId
                                ? `#${detail.operationalProjectId}`
                                : "—")}
                          </div>
                          {canManage && !isTerminalStage(detail.stage) && (
                            <div className="mt-2 flex flex-wrap gap-2">
                              <Button
                                size="sm"
                                variant="outline"
                                data-testid="opportunity-link-project"
                                disabled={!canEditDetail}
                                onClick={() => void openDetail(detail.id, { startEditing: true })}
                              >
                                {t("opportunities.project.link")}
                              </Button>
                              {!detail.operationalProjectId && canStartDesign && canEditDetail && (
                                <OperationalProjectQuickCreate
                                  customerId={detail.customerId}
                                  suggestedName={detail.name}
                                  onCreated={(project) => {
                                    setProjects((current) => [
                                      ...current,
                                      {
                                        ...project,
                                        opportunityCount: 0,
                                        quoteCount: 0,
                                      } as OperationalProjectListItemResponse,
                                    ]);
                                    void linkCreatedProject(detail, project.id);
                                  }}
                                />
                              )}
                              {detail.operationalProjectId && canManageWorkPackages && (
                                <Button
                                  size="sm"
                                  data-testid="opportunity-assign-department-work"
                                  onClick={() =>
                                    navigate(
                                      `/admin/work-packages?create=1&projectId=${detail.operationalProjectId}&opportunityId=${detail.id}`,
                                    )
                                  }
                                >
                                  <Plus className="mr-1.5 h-4 w-4" />
                                  {t("workPackages.action.assignDepartment")}
                                </Button>
                              )}
                            </div>
                          )}
                        </div>
                        <div>
                          <div className="text-xs text-muted-foreground">
                            {t("opportunities.field.estimatedValue")}
                          </div>
                          <div className="tabular-nums">
                            {formatMoney(detail.estimatedValue, detail.currency)}
                          </div>
                        </div>
                        <div>
                          <div className="text-xs text-muted-foreground">
                            {t("opportunities.field.winProbability")}
                          </div>
                          <div>{groupNumber(detail.winProbability)}%</div>
                        </div>
                        <div>
                          <div className="text-xs text-muted-foreground">
                            {t("opportunities.field.expectedCloseDate")}
                          </div>
                          <div>
                            {detail.expectedCloseDate ? formatDate(detail.expectedCloseDate) : "—"}
                          </div>
                        </div>
                        <div>
                          <div className="text-xs text-muted-foreground">
                            {t("opportunities.field.createdAt")}
                          </div>
                          <div>{formatDateTime(detail.createdAt)}</div>
                        </div>
                        <div>
                          <div className="text-xs text-muted-foreground">
                            {t("opportunities.field.updatedAt")}
                          </div>
                          <div>{formatDateTime(detail.updatedAt)}</div>
                        </div>
                        {detail.closedAt && (
                          <div>
                            <div className="text-xs text-muted-foreground">
                              {t("opportunities.field.closedAt")}
                            </div>
                            <div>{formatDateTime(detail.closedAt)}</div>
                          </div>
                        )}
                        {detail.stage === "Won" && (detail.wonQuoteId || detail.wonTenderId) && (
                          <div className="col-span-2">
                            <div className="text-xs text-muted-foreground">
                              {detail.wonQuoteId
                                ? t("opportunities.field.wonQuote")
                                : t("opportunities.field.wonTender")}
                            </div>
                            <div>
                              {detail.wonQuoteId
                                ? (opportunityQuotes.find((quote) => quote.id === detail.wonQuoteId)
                                    ?.code ?? "—")
                                : `#${detail.wonTenderId}`}
                            </div>
                          </div>
                        )}
                        {canViewContracts && detail.contracts.length > 0 && (
                          <div className="col-span-2">
                            <div className="text-xs text-muted-foreground">
                              {t("opportunities.field.contracts")}
                            </div>
                            <div className="mt-1 flex flex-wrap gap-2">
                              {detail.contracts.map((contract) => (
                                <Button
                                  key={contract.id}
                                  type="button"
                                  variant="outline"
                                  size="sm"
                                  onClick={() => navigate(`/admin/contracts/${contract.id}`)}
                                >
                                  {contract.contractNumber}
                                </Button>
                              ))}
                            </div>
                          </div>
                        )}
                        {detail.stage === "Lost" && detail.lostReasonCode && (
                          <>
                            <div>
                              <div className="text-xs text-muted-foreground">
                                {t("opportunities.field.lostReason")}
                              </div>
                              <div>
                                {lostReasons.find((r) => r.code === detail.lostReasonCode)?.name ??
                                  detail.lostReasonCode}
                              </div>
                            </div>
                            {detail.lostNote && (
                              <div className="col-span-2">
                                <div className="text-xs text-muted-foreground">
                                  {t("opportunities.field.lostNote")}
                                </div>
                                <div className="whitespace-pre-wrap">{detail.lostNote}</div>
                              </div>
                            )}
                          </>
                        )}
                        {detail.note && (
                          <div className="col-span-2">
                            <div className="text-xs text-muted-foreground">
                              {t("opportunities.field.note")}
                            </div>
                            <div className="whitespace-pre-wrap">{detail.note}</div>
                          </div>
                        )}
                      </div>
                    ) : (
                      editForm && (
                        <div className="space-y-5">
                          <FieldScope>
                            <Label>{t("opportunities.field.name")}</Label>
                            <Input
                              value={editForm.name}
                              onChange={(e) => setEditForm({ ...editForm, name: e.target.value })}
                            />
                          </FieldScope>
                          <div className="grid gap-5 sm:grid-cols-2">
                            <FieldScope>
                              <Label>{t("opportunities.field.customer")}</Label>
                              <SearchableSelect
                                value={String(editForm.customerId)}
                                onChange={(v) =>
                                  setEditForm({
                                    ...editForm,
                                    customerId: Number(v),
                                    operationalProjectId: null,
                                  })
                                }
                                options={customerChoices}
                                searchPlaceholder={t("customers.picker.search")}
                              />
                            </FieldScope>
                            {canSeeAll && (
                              <FieldScope>
                                <Label>{t("opportunities.field.owner")}</Label>
                                <SearchableSelect
                                  value={editForm.ownerUserId ? String(editForm.ownerUserId) : ""}
                                  onChange={(v) =>
                                    setEditForm({ ...editForm, ownerUserId: Number(v) })
                                  }
                                  ariaLabel={t("people.select")}
                                  options={[...salesUsers.map((person) => personOption(person, t))]}
                                />
                              </FieldScope>
                            )}
                          </div>
                          <FieldScope>
                            <Label>{t("opportunities.field.operationalProject")}</Label>
                            <SearchableSelect
                              value={
                                editForm.operationalProjectId
                                  ? String(editForm.operationalProjectId)
                                  : null
                              }
                              onChange={(value) =>
                                setEditForm({ ...editForm, operationalProjectId: Number(value) })
                              }
                              options={projectOptions}
                              disabled={
                                !editForm.customerId || projectLoading || !!projectLoadError
                              }
                              ariaLabel={t("opportunities.field.operationalProject")}
                              placeholder={t("opportunities.project.select")}
                            />
                            {projectLoadError && (
                              <p role="alert" className="text-sm text-destructive">
                                {projectLoadError}
                              </p>
                            )}
                            {!detail.operationalProjectId && canStartDesign && (
                              <OperationalProjectQuickCreate
                                key={editForm.customerId}
                                customerId={editForm.customerId}
                                suggestedName={editForm.name}
                                onCreated={(project) => {
                                  setProjects((current) => [
                                    ...current,
                                    {
                                      ...project,
                                      opportunityCount: 0,
                                      quoteCount: 0,
                                    } as OperationalProjectListItemResponse,
                                  ]);
                                  setEditForm((current) =>
                                    current
                                      ? { ...current, operationalProjectId: project.id }
                                      : current,
                                  );
                                }}
                              />
                            )}
                          </FieldScope>
                          <div className="grid gap-5 sm:grid-cols-2">
                            <FieldScope>
                              <Label>
                                {t("opportunities.field.estimatedValue")}
                                <span className="ml-1 font-normal text-muted-foreground">
                                  ({normalizeCurrency(detail.currency)})
                                </span>
                              </Label>
                              <MoneyInput
                                value={editForm.estimatedValue}
                                onChange={(estimatedValue) =>
                                  setEditForm({ ...editForm, estimatedValue })
                                }
                                placeholder="0"
                              />
                            </FieldScope>
                            <FieldScope>
                              <Label>{t("opportunities.field.winProbability")}</Label>
                              <div className="flex items-center gap-2">
                                <Slider
                                  min={0}
                                  max={100}
                                  step={5}
                                  value={[editForm.winProbability]}
                                  onValueChange={([next]) =>
                                    setEditForm({ ...editForm, winProbability: next })
                                  }
                                  className="flex-1"
                                />
                                <Input
                                  type="number"
                                  min={0}
                                  max={100}
                                  value={editForm.winProbability}
                                  onChange={(e) =>
                                    setEditForm({
                                      ...editForm,
                                      winProbability: Number(e.target.value),
                                    })
                                  }
                                  className="w-20"
                                />
                              </div>
                            </FieldScope>
                          </div>
                          {/* A half-width date field keeps the browser-drawn
                          calendar icon close to the value. */}
                          <div className="grid gap-5 sm:grid-cols-2">
                            <FieldScope>
                              <Label>{t("opportunities.field.expectedCloseDate")}</Label>
                              <Input
                                type="date"
                                min={DATE_MIN}
                                max={DATE_MAX}
                                value={editForm.expectedCloseDate?.slice(0, 10) ?? ""}
                                onChange={(e) =>
                                  setEditForm({
                                    ...editForm,
                                    expectedCloseDate: e.target.value || null,
                                  })
                                }
                              />
                            </FieldScope>
                          </div>
                          <FieldScope>
                            <Label>{t("opportunities.field.note")}</Label>
                            <Textarea
                              rows={4}
                              value={editForm.note ?? ""}
                              onChange={(e) => setEditForm({ ...editForm, note: e.target.value })}
                            />
                          </FieldScope>
                          <div className="flex flex-col-reverse gap-2 border-t pt-4 sm:flex-row sm:justify-end">
                            <Button
                              variant="outline"
                              onClick={() => setEditing(false)}
                              disabled={savingEdit}
                            >
                              {t("common.cancel")}
                            </Button>
                            <Button onClick={() => void handleSaveEdit()} disabled={savingEdit}>
                              {t("common.save")}
                            </Button>
                          </div>
                        </div>
                      )
                    )}

                    {/* Stage transition buttons — hidden when in edit mode or already terminal */}
                    {!editing &&
                      canEditDetail &&
                      detail.stage !== "Won" &&
                      detail.stage !== "Lost" && (
                        <div className="rounded-md border p-3 space-y-2 bg-muted/30">
                          <div className="text-sm font-medium">
                            {t("opportunities.stage.change")}
                          </div>
                          <div className="flex flex-wrap gap-2">
                            {[NEXT_PIPELINE_STAGE[detail.stage], "Lost"]
                              .filter((s): s is OpportunityStage => Boolean(s))
                              .map((s) => (
                                <Button
                                  key={s}
                                  size="sm"
                                  variant={
                                    s === "Won"
                                      ? "default"
                                      : s === "Lost"
                                        ? "destructive"
                                        : "outline"
                                  }
                                  onClick={() => {
                                    if (s === "Won" || s === "Lost") openStageChange(s);
                                    else {
                                      setStageTarget(s);
                                      void (async () => {
                                        setChangingStage(true);
                                        try {
                                          const { data } = await adminApi.changeOpportunityStage(
                                            detail.id,
                                            {
                                              rowVersion: detail.rowVersion,
                                              targetStage: s,
                                            },
                                          );
                                          setDetail(data);
                                          setStageTarget(null);
                                          toast({ title: t("opportunities.updated") });
                                          await fetchList();
                                        } catch (err) {
                                          toast({
                                            title: t("common.error"),
                                            description: uiError(err),
                                            variant: "destructive",
                                          });
                                        } finally {
                                          setChangingStage(false);
                                        }
                                      })();
                                    }
                                  }}
                                  disabled={changingStage || (s === "Proposal" && gateBlocked)}
                                >
                                  {t(`opportunities.stage.${s}`)}
                                </Button>
                              ))}
                          </div>
                          {gateBlocked && NEXT_PIPELINE_STAGE[detail.stage] === "Proposal" && (
                            <p className="text-xs text-muted-foreground">
                              {t("opportunities.assessment.proposalBlocked")}
                            </p>
                          )}
                        </div>
                      )}
                  </TabsContent>

                  <TabsContent
                    value="assessment"
                    className="min-h-0 flex-1 overflow-y-auto overscroll-contain pr-1 pt-3"
                  >
                    <OpportunityAssessmentPanel
                      opportunity={detail}
                      currentUserId={currentUserId}
                      canManage={canManage}
                      canSeeAll={canSeeAll}
                      lostReasons={lostReasons}
                      onChanged={() => refreshDetail(detail.id)}
                    />
                  </TabsContent>

                  {canViewQuotes && (
                    <TabsContent
                      value="quotes"
                      className="min-h-0 flex-1 space-y-3 overflow-y-auto overscroll-contain pr-1 pt-3"
                    >
                      {quotesLoading ? (
                        <p className="text-sm text-muted-foreground">{t("common.loading")}</p>
                      ) : opportunityQuotes.length === 0 ? (
                        <div className="rounded-md border border-dashed p-4 text-sm text-muted-foreground">
                          <p>{t("opportunities.quotes.empty")}</p>
                          {canCreateQuote && canRaiseQuote(detail) && !gateBlocked && (
                            <Button
                              size="sm"
                              className="mt-3"
                              onClick={() =>
                                navigate(`/admin/quotes?create=1&opportunityId=${detail.id}`)
                              }
                            >
                              <Plus className="mr-1.5 h-4 w-4" />
                              {t("opportunities.action.createQuote")}
                            </Button>
                          )}
                        </div>
                      ) : (
                        <ul className="divide-y rounded-md border">
                          {opportunityQuotes.map((quote) => (
                            <li
                              key={quote.id}
                              className="flex flex-wrap items-center justify-between gap-2 p-3 text-sm"
                            >
                              <div className="flex min-w-0 items-center gap-2">
                                <FileText className="h-4 w-4 shrink-0 text-muted-foreground" />
                                <Link
                                  to={`/admin/quotes/${quote.id}`}
                                  className="font-mono font-medium text-primary hover:underline"
                                >
                                  {quote.code}
                                </Link>
                                <span className="text-xs text-muted-foreground">
                                  v{quote.version}
                                </span>
                                {detail.wonQuoteId === quote.id && (
                                  <Badge
                                    variant="outline"
                                    className="border-success/30 bg-success-soft text-success-strong"
                                  >
                                    {t("opportunities.quotes.won")}
                                  </Badge>
                                )}
                              </div>
                              <div className="flex items-center gap-3">
                                <Badge variant="outline">
                                  {t(`quotes.status.${quote.status}`)}
                                </Badge>
                                <span className="tabular-nums">
                                  {formatMoney(quote.grandTotal, quote.currency)}
                                </span>
                              </div>
                            </li>
                          ))}
                        </ul>
                      )}
                    </TabsContent>
                  )}

                  <TabsContent
                    value="timeline"
                    className="min-h-0 flex-1 space-y-3 overflow-y-auto overscroll-contain pr-1 pt-3"
                  >
                    {canEditDetail && (
                      <div className="rounded-md border p-3 space-y-2">
                        <div className="text-sm font-medium">{t("opportunities.activity.new")}</div>
                        <div className="grid grid-cols-1 gap-2 sm:grid-cols-[160px_1fr]">
                          <Select
                            value={activityType}
                            onValueChange={(v) => setActivityType(v as OpportunityActivityType)}
                          >
                            <SelectTrigger aria-label={t("a11yUi.activityType")}>
                              <SelectValue />
                            </SelectTrigger>
                            <SelectContent>
                              {ACTIVITY_TYPES.map((tp) => (
                                <SelectItem key={tp} value={tp}>
                                  {t(`opportunities.activity.type.${tp}`)}
                                </SelectItem>
                              ))}
                            </SelectContent>
                          </Select>
                          <Textarea
                            aria-label={t("a11yUi.activityContent")}
                            rows={2}
                            value={activityContent}
                            onChange={(e) => setActivityContent(e.target.value)}
                          />
                        </div>
                        <div className="flex justify-end">
                          <Button
                            size="sm"
                            onClick={() => void handleAddActivity()}
                            disabled={addingActivity || !activityContent.trim()}
                          >
                            {t("common.save")}
                          </Button>
                        </div>
                      </div>
                    )}
                    {detail.activities.length === 0 ? (
                      <div className="text-sm text-muted-foreground text-center py-4">—</div>
                    ) : (
                      <div className="space-y-2">
                        {detail.activities.map((a) => (
                          <div key={a.id} className="rounded-md border p-2 text-sm">
                            <div className="flex items-center gap-2 text-xs text-muted-foreground">
                              <Badge variant="outline">
                                {t(`opportunities.activity.type.${a.type}`)}
                              </Badge>
                              <span>{formatDateTime(a.occurredAt)}</span>
                              {a.createdByName && <span>· {a.createdByName}</span>}
                            </div>
                            <div className="mt-1 whitespace-pre-wrap">{a.content}</div>
                          </div>
                        ))}
                      </div>
                    )}
                  </TabsContent>

                  <TabsContent
                    value="audit"
                    className="min-h-0 flex-1 space-y-2 overflow-y-auto overscroll-contain pr-1 pt-3"
                  >
                    {auditLoading ? (
                      <div className="text-xs text-muted-foreground py-4 text-center">…</div>
                    ) : auditItems.length === 0 ? (
                      <div className="text-sm text-muted-foreground text-center py-4">
                        {t("opportunities.audit.empty")}
                      </div>
                    ) : (
                      <ul className="space-y-1 text-xs">
                        {auditItems.map((a) => (
                          <li key={a.id} className="rounded border px-2 py-1.5">
                            <div className="flex items-center gap-2 text-muted-foreground">
                              <Badge variant="outline">{historyActionLabel(a)}</Badge>
                              <span>{formatDateTime(a.createdAt)}</span>
                              {a.actorName && <span>· {a.actorName}</span>}
                              {a.status !== "success" && (
                                <Badge variant="destructive">
                                  {t("opportunities.audit.failed")}
                                </Badge>
                              )}
                            </div>
                            {/* Successful entries are fully described by the label; the stored
                                message is an English system log. A failure keeps its reason. */}
                            {a.status !== "success" && <div className="mt-1">{a.message}</div>}
                          </li>
                        ))}
                      </ul>
                    )}
                  </TabsContent>
                </Tabs>

                <DialogFooter>
                  <Button variant="outline" onClick={closeDetail}>
                    {t("common.close")}
                  </Button>
                </DialogFooter>
              </>
            )
          )}
        </DialogContent>
      </Dialog>

      {detail && (
        <OpportunityDesignCreateDialog
          opportunityId={detail.id}
          open={designDialogOpen}
          onOpenChange={setDesignDialogOpen}
          onDone={() => void refreshDetail(detail.id)}
        />
      )}

      {/* ---------- Won / Lost sub-dialog ---------- */}
      <Dialog
        open={stageTarget === "Won" || stageTarget === "Lost"}
        onOpenChange={(o) => !o && setStageTarget(null)}
      >
        <DialogContent className="sm:max-w-md">
          <DialogHeader>
            <DialogTitle>
              {stageTarget === "Won"
                ? t("opportunities.stage.won.title")
                : t("opportunities.stage.lost.title")}
            </DialogTitle>
            <DialogDescription>
              {stageTarget === "Won"
                ? t("opportunities.stage.won.description")
                : t("opportunities.stage.lost.description")}
            </DialogDescription>
          </DialogHeader>
          {stageTarget === "Lost" && (
            <div className="space-y-3">
              <>
                <FieldScope>
                  <Label>{t("opportunities.field.lostReason")}</Label>
                  <Select value={lostReason} onValueChange={setLostReason}>
                    <SelectTrigger>
                      <SelectValue placeholder="—" />
                    </SelectTrigger>
                    <SelectContent>
                      {lostReasons.map((r) => (
                        <SelectItem key={r.code} value={r.code}>
                          {r.name}
                        </SelectItem>
                      ))}
                    </SelectContent>
                  </Select>
                </FieldScope>
                <FieldScope>
                  <Label>{t("opportunities.field.lostNote")}</Label>
                  <Textarea
                    rows={3}
                    value={lostNote}
                    onChange={(e) => setLostNote(e.target.value)}
                  />
                </FieldScope>
              </>
            </div>
          )}
          {stageError && (
            <p role="alert" className="text-sm text-destructive">
              {stageError}
            </p>
          )}
          <DialogFooter>
            <Button variant="outline" onClick={() => setStageTarget(null)} disabled={changingStage}>
              {t("common.cancel")}
            </Button>
            <Button
              onClick={() => void handleChangeStage()}
              disabled={
                changingStage || (stageTarget === "Lost" && (!lostReason || !lostNote.trim()))
              }
            >
              {t("common.save")}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>
      <DeletionImpactDialog
        open={deletingOpportunity != null}
        impact={deleteImpact}
        loading={deleteImpactLoading}
        deleting={deleteBusy}
        error={deleteError}
        onOpenChange={(open) => {
          if (!open && !deleteBusy) {
            setDeletingOpportunity(null);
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

export default AdminOpportunities;
