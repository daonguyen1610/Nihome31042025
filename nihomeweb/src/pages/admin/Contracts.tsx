import { ArchivedBadge } from "@/components/admin/RecordArchive";
import {
  contractPhaseKey,
  contractStatusClass as STATUS_VARIANT,
  contractWarrantyText,
} from "@/lib/contractStatus";
import { cn } from "@/lib/utils";
import { getUiError } from "@/lib/apiError";
import { STATUS_TONE_CLASSES } from "@/components/admin/StatusPill";
import { WarrantyMonthsField } from "@/pages/admin/contracts/WarrantyMonthsField";
import { warrantyMonthsPayload } from "@/pages/admin/contracts/contractDetailShared";
import { useConfirm } from "@/components/ui/confirmation";
import { ProjectSiteDetails } from "@/components/admin/ProjectSiteDetails";
import { SearchableSelect } from "@/components/ui/searchable-select";
import { personOption } from "@/lib/people";
import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import { ContinuationFields } from "@/components/admin/ContractContinuations";
import { useContractContinuation } from "@/hooks/useContractContinuation";
import { Link, useLocation, useNavigate, useSearchParams } from "react-router-dom";
import {
  Plus,
  Pencil,
  Trash2,
  Search as SearchIcon,
  Download,
  ArrowUp,
  ArrowDown,
  ExternalLink,
} from "lucide-react";
import AdminLayout from "@/components/layout/AdminLayout";
import { useI18n } from "@/lib/i18n";
import { FinanceTabs } from "@/components/admin/finance/FinanceTabs";
import { customerSelectOptions } from "@/lib/customerOptions";
import { formatVnd, formatVndWithSymbol, groupNumber } from "@/lib/numberFormat";
import { useToast } from "@/hooks/use-toast";
import {
  adminApi,
  CONTRACT_PHASES,
  CONTRACT_STATUSES,
  QUOTE_TYPES,
  type ContractClassificationOptions,
  type ContractDirection,
  type ContractFilterOptionsResponse,
  type ContractListParams,
  type ContractListResponse,
  type ContractPaymentMilestoneRequest,
  type ContractPhase,
  type ContractResponse,
  type ContractStatus,
  type ContractType,
  type CustomerResponse,
  type DeletionImpactResponse,
  type OperationalProjectListItemResponse,
  type OperationalProjectResponse,
  type PaymentMilestoneStatus,
  type UpsertContractRequest,
} from "@/services/adminApi";
import { usePermissions } from "@/hooks/usePermissions";
import { useResponsibleOptions } from "@/hooks/useResponsibleOptions";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { DeletionImpactDialog } from "@/components/admin/DeletionImpactDialog";
import { Badge } from "@/components/ui/badge";
import { PersonChip } from "@/components/admin/PersonChip";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { MoneyInput } from "@/components/ui/money-input";
import { Label } from "@/components/ui/label";
import { Textarea } from "@/components/ui/textarea";
import { PageLoading, PageError } from "@/components/PageState";
import {
  ColumnMenu,
  ListPanel,
  ListTabs,
  PageHeader,
  useHiddenColumns,
  type ListTab,
} from "@/components/admin/ListLayout";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import { createCsvFilename, downloadCsv } from "@/lib/exportCsv";
import { formatDate as formatDateInZone, formatMoney } from "@/lib/displaySettings";
import { todayIsoDate } from "@/lib/displaySettings";
import { randomId } from "@/lib/randomId";
import { rowAction } from "@/lib/utils";

// Number of days before end-date that triggers the red "ending soon" badge.
const ENDING_SOON_DAYS = 30;
const PAGE_SIZE = 20;
const CONTRACT_TYPES: ContractType[] = [
  "Unclassified",
  "Design",
  "Permit",
  "Construction",
  "DesignAndPermit",
  "DesignAndBuild",
  "PermitAndConstruction",
  "DesignPermitAndConstruction",
  "Consulting",
  "Supply",
  "Subcontract",
];
const CONTRACT_DIRECTIONS: ContractDirection[] = ["Upstream", "Downstream"];

type ContractListMode = "all" | "upstream" | "downstream";
type ContractSortBy = NonNullable<ContractListParams["sortBy"]>;
type SortDirection = NonNullable<ContractListParams["sortDirection"]>;

type ContractsProps = {
  mode?: ContractListMode;
};

type MilestoneDraft = {
  order: number;
  name: string;
  percentValue: number;
  dueDate: string;
  actualPaymentDate: string;
  status: PaymentMilestoneStatus;
  note: string;
};

type FormData = {
  contractNumber: string;
  customerId: number | null;
  direction: ContractDirection;
  type: Exclude<ContractType, "Unclassified">;
  vendorId: number | null;
  operationalProjectId: number | null;
  /** Set when the contract is raised from an approved quote; null otherwise. */
  opportunityId: number | null;
  quoteId: number | null;
  ownerUserId: number | null;
  ownerName: string;
  status: ContractStatus;
  signedDate: string;
  startDate: string;
  endDate: string;
  value: number;
  scopeOfWork: string;
  note: string;
  warrantyMonths: string;
  milestones: MilestoneDraft[];
};

// Native date inputs accept any year unless bounded — typing 0202 by hand
// otherwise sails straight through. Relational checks between the three contract
// dates already live in the submit handler.
const DATE_MIN = "2000-01-01";
const DATE_MAX = "2099-12-31";

const emptyForm: FormData = {
  contractNumber: "",
  customerId: null,
  direction: "Upstream",
  type: "DesignAndBuild",
  vendorId: null,
  operationalProjectId: null,
  opportunityId: null,
  quoteId: null,
  ownerUserId: null,
  ownerName: "",
  status: "Draft",
  signedDate: "",
  startDate: "",
  endDate: "",
  value: 0,
  scopeOfWork: "",
  note: "",
  warrantyMonths: "",
  milestones: [],
};

const blankMilestone = (order: number): MilestoneDraft => ({
  order,
  name: "",
  percentValue: 0,
  dueDate: "",
  actualPaymentDate: "",
  status: "Pending",
  note: "",
});

const getLocalIsoDate = (): string => todayIsoDate();

const toIsoTimestamp = (value: string): string | null => {
  if (!value) return null;
  const d = new Date(value + "T00:00:00Z");
  return Number.isNaN(d.getTime()) ? null : d.toISOString();
};

const formatDate = (
  value: string | null | undefined,
  locale: string,
  style: Intl.DateTimeFormatOptions = EXPORT_DATE,
): string => {
  if (!value) return "—";
  // Backend returns bare `YYYY-MM-DDTHH:mm:ss` (no Z). Constructing a JS Date
  // then reading `.getUTCDate()` would fold the local-timezone conversion in
  // and shift the day by ±1 for callers east/west of UTC. The API is a
  // date-only field so parse only the leading date substring.
  const iso = value.slice(0, 10);
  const parts = iso.split("-");
  if (parts.length !== 3) return iso;
  const [yyyy, mm, dd] = parts.map(Number);
  const parsed = new Date(Date.UTC(yyyy, mm - 1, dd));
  return Number.isNaN(parsed.getTime())
    ? iso
    : formatDateInZone(parsed, locale, { ...style, timeZone: "UTC" });
};

// Exported files use dd/mm/yyyy (PRD v2 section 9), empty when there is no date.
const EXPORT_DATE: Intl.DateTimeFormatOptions = {
  day: "2-digit",
  month: "2-digit",
  year: "numeric",
};
// Always dd/mm/yyyy (PRD v2 §9), whatever the UI language: en/zh/ja locales reorder the parts.
const exportDate = (value: string | null | undefined): string =>
  value ? formatDate(value, "vi", EXPORT_DATE) : "";

const getDeadlineState = (contract: ContractResponse): "overdue" | "endingSoon" | null => {
  if (contract.status !== "InProgress" || !contract.endDate) return null;
  const end = new Date(`${contract.endDate.slice(0, 10)}T00:00:00Z`).getTime();
  if (Number.isNaN(end)) return null;
  const today = new Date(`${getLocalIsoDate()}T00:00:00Z`).getTime();
  const diffDays = Math.floor((end - today) / (1000 * 60 * 60 * 24));
  if (diffDays < 0) return "overdue";
  return diffDays <= ENDING_SOON_DAYS ? "endingSoon" : null;
};

const getErrorMessage = (error: unknown): string | undefined => {
  if (
    typeof error === "object" &&
    error !== null &&
    "response" in error &&
    typeof error.response === "object" &&
    error.response !== null &&
    "data" in error.response &&
    typeof error.response.data === "object" &&
    error.response.data !== null
  ) {
    const data = error.response.data as { detail?: unknown; message?: unknown };
    if (typeof data.detail === "string") return data.detail;
    if (typeof data.message === "string") return data.message;
  }
  return undefined;
};

const Contracts = ({ mode = "all" }: ContractsProps) => {
  const confirmAction = useConfirm();
  const { t, lang } = useI18n();
  const { toast } = useToast();
  const { has } = usePermissions();
  const navigate = useNavigate();
  const location = useLocation();
  const canManage = has(ADMIN_PERMS.contractsManage);
  const isFinanceWorkspace = mode !== "all";
  const canManageMaster = canManage && !isFinanceWorkspace;
  const canReadCustomers = has(ADMIN_PERMS.customers);
  const canViewOperationalProjects = has(ADMIN_PERMS.operationalProjects);
  const canCreateOperationalProjects = has(ADMIN_PERMS.operationalProjectsManage);
  const [searchParams, setSearchParams] = useSearchParams();
  const supplierCreate =
    mode === "all" &&
    searchParams.get("createSupplier") === "1" &&
    (canManage || has(ADMIN_PERMS.contractsManageDownstream));

  // Number(null) is 0 and Number.isFinite(0) is true, so parsing straight from
  // searchParams turns a missing parameter into id zero. Read the raw string and
  // accept positive numbers only.
  const readPositiveParam = (name: string): number | null => {
    const raw = searchParams.get(name);
    if (raw === null || raw.trim() === "") return null;
    const parsed = Number(raw);
    return Number.isFinite(parsed) && parsed > 0 ? parsed : null;
  };

  const fromQuoteId = readPositiveParam("fromQuote");
  // Display-only: the form posts the quote id, people read the quote code.
  const fromQuoteCode = searchParams.get("quoteCode");
  const prefillOpportunityId = readPositiveParam("opportunityId");
  const prefillCustomerId = readPositiveParam("customerId");
  const prefillOperationalProjectId = readPositiveParam("operationalProjectId");
  const prefillValue = readPositiveParam("value");
  // `type` already filters the list, so the quote's type travels as `quoteType`.
  const prefillType = QUOTE_TYPES.find((item) => item === searchParams.get("quoteType")) ?? null;

  const customerIdParam = Number(searchParams.get("customerId"));

  const [contracts, setContracts] = useState<ContractResponse[]>([]);
  const [deletingContract, setDeletingContract] = useState<ContractResponse | null>(null);
  const [deleteImpact, setDeleteImpact] = useState<DeletionImpactResponse | null>(null);
  const [deleteImpactLoading, setDeleteImpactLoading] = useState(false);
  const [deleteBusy, setDeleteBusy] = useState(false);
  const [deleteError, setDeleteError] = useState<string | null>(null);
  const [total, setTotal] = useState(0);
  const [summary, setSummary] = useState({
    totalCurrentValue: 0,
    dueSoonContractCount: 0,
  });
  const [filterOptions, setFilterOptions] = useState<ContractFilterOptionsResponse>({
    owners: [],
    customers: [],
    projects: [],
  });
  const [customers, setCustomers] = useState<CustomerResponse[]>([]);
  const customerChoices = useMemo(
    () => customerSelectOptions(customers, t("customers.field.taxId")),
    [customers, t],
  );
  const [projects, setProjects] = useState<OperationalProjectListItemResponse[]>([]);
  const [classification, setClassification] = useState<ContractClassificationOptions | null>(null);
  const [metadataError, setMetadataError] = useState<string | null>(null);
  const [referenceError, setReferenceError] = useState<string | null>(null);
  const [hoveredContractId, setHoveredContractId] = useState<number | null>(null);
  const [loading, setLoading] = useState(true);
  // Only the very first load may replace the whole page. Every later refresh
  // shows its busy state inside the table, otherwise the filter panel unmounts
  // and steals focus from the search box being typed into.
  const [initialLoaded, setInitialLoaded] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const [statusFilter, setStatusFilter] = useState<ContractStatus | "all">(
    CONTRACT_STATUSES.includes(searchParams.get("status") as ContractStatus)
      ? (searchParams.get("status") as ContractStatus)
      : "all",
  );
  const [phaseFilter, setPhaseFilter] = useState<ContractPhase | "all">(
    CONTRACT_PHASES.find((phase) => phase === searchParams.get("phase")) ?? "all",
  );
  const fixedDirection: ContractDirection | null =
    mode === "upstream" ? "Upstream" : mode === "downstream" ? "Downstream" : null;
  const [directionFilter, setDirectionFilter] = useState<ContractDirection | "all">(
    fixedDirection ??
      (CONTRACT_DIRECTIONS.includes(searchParams.get("direction") as ContractDirection)
        ? (searchParams.get("direction") as ContractDirection)
        : "all"),
  );
  const [typeFilter, setTypeFilter] = useState<ContractType | "all">(
    CONTRACT_TYPES.includes(searchParams.get("type") as ContractType)
      ? (searchParams.get("type") as ContractType)
      : "all",
  );
  const [vendorFilter, setVendorFilter] = useState<number | "all">(
    fixedDirection === "Upstream" ? "all" : (readPositiveParam("vendor") ?? "all"),
  );
  const [customerFilter, setCustomerFilter] = useState<number | "all">(
    Number.isInteger(customerIdParam) && customerIdParam > 0
      ? customerIdParam
      : (readPositiveParam("customer") ?? "all"),
  );
  const [projectFilter, setProjectFilter] = useState<number | "all">(
    prefillOperationalProjectId ?? readPositiveParam("project") ?? "all",
  );
  const [ownerFilter, setOwnerFilter] = useState<number | "all">(
    readPositiveParam("owner") ?? "all",
  );
  const [signedFrom, setSignedFrom] = useState(searchParams.get("signedFrom") ?? "");
  const [signedTo, setSignedTo] = useState(searchParams.get("signedTo") ?? "");
  const [endFrom, setEndFrom] = useState(searchParams.get("endFrom") ?? "");
  const [endTo, setEndTo] = useState(searchParams.get("endTo") ?? "");
  const [valueMin, setValueMin] = useState(searchParams.get("valueMin") ?? "");
  const [valueMax, setValueMax] = useState(searchParams.get("valueMax") ?? "");
  const [search, setSearch] = useState(searchParams.get("search") ?? "");
  const [page, setPage] = useState(readPositiveParam("page") ?? 1);
  const [sortBy, setSortBy] = useState<ContractSortBy>(
    (searchParams.get("sortBy") as ContractSortBy) || "signedDate",
  );
  const [sortDirection, setSortDirection] = useState<SortDirection>(
    searchParams.get("sortDirection") === "asc" ? "asc" : "desc",
  );
  const [exporting, setExporting] = useState(false);
  const [exportProgress, setExportProgress] = useState({ current: 0, total: 0 });
  const [overdueOnly, setOverdueOnly] = useState(searchParams.get("overdue") === "1");
  const [filtersOpen, setFiltersOpen] = useState(() =>
    [
      "customer",
      "project",
      "owner",
      "endFrom",
      "endTo",
      "type",
      "vendor",
      "signedFrom",
      "signedTo",
      "valueMin",
      "valueMax",
      "sortBy",
      "status",
    ].some((key) => searchParams.has(key)),
  );
  const [tabCounts, setTabCounts] = useState<{
    status: Record<string, number>;
    phase: NonNullable<ContractListResponse["phaseCounts"]>;
    overdue: number;
  }>({
    status: {},
    phase: {},
    overdue: 0,
  });
  const columns = useHiddenColumns("nicon_columns_contracts");
  const latestRequest = useRef(0);
  const searchEffectReady = useRef(false);
  // The input stays bound to `search` for instant feedback; only this debounced
  // copy drives the query, so typing no longer fires a request per keystroke.
  const [debouncedSearch, setDebouncedSearch] = useState(search);

  useEffect(() => {
    if (!searchEffectReady.current) {
      searchEffectReady.current = true;
      return;
    }
    const timer = window.setTimeout(() => {
      setDebouncedSearch(search);
      setPage(1);
    }, 300);
    return () => window.clearTimeout(timer);
  }, [search]);

  const buildListParams = useCallback(
    (requestedPage = page, requestedPageSize = PAGE_SIZE) => {
      const params: ContractListParams = {
        page: requestedPage,
        pageSize: requestedPageSize,
        sortBy,
        sortDirection,
      };
      if (statusFilter !== "all") params.status = statusFilter;
      if (phaseFilter !== "all") params.phase = phaseFilter;
      if (overdueOnly) params.overdueOnly = true;
      const effectiveDirection = fixedDirection ?? directionFilter;
      if (effectiveDirection !== "all") params.direction = effectiveDirection;
      if (typeFilter !== "all") params.type = typeFilter;
      if (vendorFilter !== "all" && fixedDirection !== "Upstream") params.vendorId = vendorFilter;
      if (customerFilter !== "all") params.customerId = customerFilter;
      if (projectFilter !== "all") params.operationalProjectId = projectFilter;
      if (ownerFilter !== "all") params.ownerUserId = ownerFilter;
      if (signedFrom) params.signedFrom = toIsoTimestamp(signedFrom) ?? undefined;
      if (signedTo) params.signedTo = toIsoTimestamp(signedTo) ?? undefined;
      if (endFrom) params.endFrom = toIsoTimestamp(endFrom) ?? undefined;
      if (endTo) params.endTo = toIsoTimestamp(endTo) ?? undefined;
      const minNum = Number(valueMin);
      if (valueMin && !Number.isNaN(minNum)) params.valueMin = minNum;
      const maxNum = Number(valueMax);
      if (valueMax && !Number.isNaN(maxNum)) params.valueMax = maxNum;
      if (debouncedSearch.trim()) params.search = debouncedSearch.trim();
      return params;
    },
    [
      page,
      sortBy,
      sortDirection,
      statusFilter,
      phaseFilter,
      overdueOnly,
      fixedDirection,
      directionFilter,
      typeFilter,
      vendorFilter,
      customerFilter,
      projectFilter,
      ownerFilter,
      signedFrom,
      signedTo,
      endFrom,
      endTo,
      valueMin,
      valueMax,
      debouncedSearch,
    ],
  );

  const load = useCallback(async () => {
    const requestId = latestRequest.current + 1;
    latestRequest.current = requestId;
    setLoading(true);
    setError(null);
    try {
      const contractsRes = await adminApi.listContracts(buildListParams());
      if (requestId !== latestRequest.current) return;
      setContracts(contractsRes.data.items);
      setTotal(contractsRes.data.total);
      setTabCounts({
        status: contractsRes.data.statusCounts ?? {},
        phase: contractsRes.data.phaseCounts ?? {},
        overdue: contractsRes.data.allOverdueCount ?? 0,
      });
      setSummary({
        totalCurrentValue: contractsRes.data.totalCurrentValue ?? 0,
        dueSoonContractCount: contractsRes.data.dueSoonContractCount ?? 0,
      });
    } catch (err) {
      if (requestId !== latestRequest.current) return;
      setError(getErrorMessage(err) ?? t("common.error"));
    } finally {
      if (requestId === latestRequest.current) {
        setLoading(false);
        setInitialLoaded(true);
      }
    }
  }, [buildListParams, t]);

  useEffect(() => {
    void load();
  }, [load]);

  useEffect(() => {
    const direction = fixedDirection ?? (directionFilter === "all" ? undefined : directionFilter);
    setMetadataError(null);
    void adminApi
      .getContractFilterOptions(direction)
      .then((response) => setFilterOptions(response.data))
      .catch(() => setMetadataError(t("contracts.filterOptionsLoadError")));
    if (classification === null) {
      void adminApi
        .getContractClassificationOptions(fixedDirection)
        .then((response) => setClassification(response.data))
        .catch(() => setMetadataError(t("contracts.filterOptionsLoadError")));
    }
  }, [classification, directionFilter, fixedDirection, t]);

  const [referenceRevision, setReferenceRevision] = useState(0);
  useEffect(() => {
    if (!canManageMaster && !supplierCreate) return;
    const loadCreateReferences = async () => {
      setReferenceError(null);
      try {
        const allCustomers: CustomerResponse[] = [];
        const allProjects: OperationalProjectListItemResponse[] = [];
        let nextPage = 1;
        let expectedCustomers = 1;
        while (canReadCustomers && !supplierCreate && allCustomers.length < expectedCustomers) {
          const response = await adminApi.listCustomers({ page: nextPage, pageSize: 100 });
          allCustomers.push(...response.data.items);
          expectedCustomers = response.data.total;
          if (response.data.items.length === 0) break;
          nextPage += 1;
        }
        if (canViewOperationalProjects) {
          nextPage = 1;
          let expectedProjects = 1;
          while (allProjects.length < expectedProjects) {
            const response = await adminApi.listOperationalProjects({
              page: nextPage,
              pageSize: 100,
            });
            allProjects.push(...response.data.items);
            expectedProjects = response.data.total;
            if (response.data.items.length === 0) break;
            nextPage += 1;
          }
        }
        setCustomers(allCustomers);
        setProjects(allProjects);
      } catch {
        // Reference-data failure must not blank the read-only contract list.
        setReferenceError(t("continuation.referenceLoadError"));
      }
    };
    void loadCreateReferences();
  }, [
    canManageMaster,
    canReadCustomers,
    canViewOperationalProjects,
    supplierCreate,
    referenceRevision,
    t,
  ]);

  useEffect(() => {
    if (mode === "all") {
      const params = new URLSearchParams(location.search);
      if (phaseFilter === "all") params.delete("phase");
      else params.set("phase", phaseFilter);
      if (statusFilter === "all") params.delete("status");
      else params.set("status", statusFilter);
      if (params.toString() !== location.search.slice(1))
        setSearchParams(params, { replace: true });
      return;
    }
    const params = new URLSearchParams();
    if (search) params.set("search", search);
    if (statusFilter !== "all") params.set("status", statusFilter);
    if (phaseFilter !== "all") params.set("phase", phaseFilter);
    if (overdueOnly) params.set("overdue", "1");
    if (customerFilter !== "all") params.set("customer", String(customerFilter));
    if (projectFilter !== "all") params.set("project", String(projectFilter));
    if (ownerFilter !== "all") params.set("owner", String(ownerFilter));
    if (endFrom) params.set("endFrom", endFrom);
    if (endTo) params.set("endTo", endTo);
    if (typeFilter !== "all") params.set("type", typeFilter);
    if (vendorFilter !== "all") params.set("vendor", String(vendorFilter));
    if (signedFrom) params.set("signedFrom", signedFrom);
    if (signedTo) params.set("signedTo", signedTo);
    if (valueMin) params.set("valueMin", valueMin);
    if (valueMax) params.set("valueMax", valueMax);
    if (sortBy !== "signedDate") params.set("sortBy", sortBy);
    if (sortDirection !== "desc") params.set("sortDirection", sortDirection);
    if (page > 1) params.set("page", String(page));
    if (params.toString() !== location.search.slice(1)) setSearchParams(params, { replace: true });
  }, [
    mode,
    location.search,
    search,
    statusFilter,
    phaseFilter,
    overdueOnly,
    customerFilter,
    projectFilter,
    ownerFilter,
    endFrom,
    endTo,
    typeFilter,
    vendorFilter,
    signedFrom,
    signedTo,
    valueMin,
    valueMax,
    sortBy,
    sortDirection,
    page,
    setSearchParams,
  ]);

  const resetFilters = () => {
    setStatusFilter("all");
    setPhaseFilter("all");
    setOverdueOnly(false);
    setDirectionFilter(fixedDirection ?? "all");
    setTypeFilter("all");
    setVendorFilter("all");
    setCustomerFilter("all");
    setProjectFilter("all");
    setOwnerFilter("all");
    setSignedFrom("");
    setSignedTo("");
    setEndFrom("");
    setEndTo("");
    setValueMin("");
    setValueMax("");
    setSearch("");
    setPage(1);
  };

  // Counts the filters a person set in the panel; a date or value range is one filter.
  const filterCount = [
    statusFilter !== "all" && statusFilter !== "Cancelled",
    fixedDirection === null && directionFilter !== "all",
    typeFilter !== "all",
    vendorFilter !== "all",
    customerFilter !== "all",
    projectFilter !== "all",
    ownerFilter !== "all",
    signedFrom !== "" || signedTo !== "",
    endFrom !== "" || endTo !== "",
    valueMin !== "" || valueMax !== "",
  ].filter(Boolean).length;
  const filtersActive =
    filterCount > 0 ||
    statusFilter !== "all" ||
    phaseFilter !== "all" ||
    overdueOnly ||
    search !== "";

  type QuickView = ContractPhase | "Cancelled" | "all" | "overdue";
  const quickView: QuickView = overdueOnly
    ? "overdue"
    : statusFilter === "Cancelled"
      ? "Cancelled"
      : phaseFilter;
  const allCount = Object.values(tabCounts.status).reduce((sum, count) => sum + count, 0);
  const quickViews: ListTab<QuickView>[] = [
    { value: "all", label: t("common.all"), count: allCount },
    {
      value: "overdue",
      label: t(
        mode === "all"
          ? "contracts.quickView.overdue"
          : mode === "downstream"
            ? "contracts.summary.overduePayment"
            : "contracts.summary.overdueCollection",
      ),
      count: tabCounts.overdue,
      urgent: true,
    },
    ...CONTRACT_PHASES.map((phase) => ({
      value: phase,
      label: t(
        contractPhaseKey(
          phase,
          fixedDirection ?? (directionFilter === "all" ? null : directionFilter),
        ),
      ),
      count: tabCounts.phase[phase] ?? 0,
    })),
    {
      value: "Cancelled",
      label: t("contracts.status.Cancelled"),
      count: tabCounts.status.Cancelled ?? 0,
    },
  ];
  const selectQuickView = (next: QuickView) => {
    setOverdueOnly(next === "overdue");
    setStatusFilter(next === "Cancelled" ? "Cancelled" : "all");
    setPhaseFilter(next === "overdue" || next === "Cancelled" ? "all" : next);
    setPage(1);
  };

  const pages = Math.max(1, Math.ceil(total / PAGE_SIZE));
  const detailUrl = useCallback(
    (id: number, edit = false) => {
      const params = new URLSearchParams();
      if (edit) params.set("edit", "true");
      params.set("returnTo", `${location.pathname}${location.search}`);
      return `/admin/contracts/${id}?${params.toString()}`;
    },
    [location.pathname, location.search],
  );

  // -------- dialog / form --------
  const [dialogOpen, setDialogOpen] = useState(false);
  const [form, setForm] = useState<FormData>(emptyForm);
  // The chosen project's site details, read fresh each time (another tab may have just
  // completed them) and also for a prefilled project outside the loaded list (feedback row 25).
  const [siteProject, setSiteProject] = useState<OperationalProjectResponse | null>(null);
  // Coming back to this tab reads the chosen project again: its details may have been completed
  // or corrected in the project tab ("Bổ sung ở trang Dự án"), or the first read may have failed.
  const [siteRefresh, setSiteRefresh] = useState(0);
  const siteProjectChosen = form.operationalProjectId != null;
  useEffect(() => {
    if (!dialogOpen || !siteProjectChosen) return;
    const refresh = () => {
      if (document.visibilityState === "visible") setSiteRefresh((value) => value + 1);
    };
    document.addEventListener("visibilitychange", refresh);
    return () => document.removeEventListener("visibilitychange", refresh);
  }, [dialogOpen, siteProjectChosen]);
  useEffect(() => {
    const projectId = form.operationalProjectId;
    if (!dialogOpen || projectId == null || !canViewOperationalProjects) {
      setSiteProject(null);
      return;
    }
    let cancelled = false;
    adminApi
      .getOperationalProject(projectId)
      .then(({ data }) => {
        if (!cancelled) setSiteProject(data);
      })
      .catch((reason: { response?: { status?: number } }) => {
        if (cancelled) return;
        // No access, or the project is gone: no panel. A network hiccup or an expired session
        // (401, refreshed by the API client) keeps what it showed.
        const status = reason?.response?.status;
        const gone = status === 403 || status === 404;
        setSiteProject((current) => (!gone && current?.id === projectId ? current : null));
      });
    return () => {
      cancelled = true;
    };
    // The language is a dependency: the project comes back with its sector named in it.
  }, [dialogOpen, form.operationalProjectId, canViewOperationalProjects, siteRefresh, lang]);

  const sourceContractId = Number(searchParams.get("sourceContractId")) || null;
  const continuation = useContractContinuation(sourceContractId, form.opportunityId);
  const initializedContinuation = useRef("");
  const createAttempt = useRef({ body: "", key: "" });
  const [suggestedContractNumber, setSuggestedContractNumber] = useState<string | null>(null);
  const [saving, setSaving] = useState(false);
  // null = the quick-create row is closed; a string is the draft project name.
  const [quickProjectName, setQuickProjectName] = useState<string | null>(null);
  const [quickManagerId, setQuickManagerId] = useState<number | null>(null);
  const managerOptions = useResponsibleOptions(has(ADMIN_PERMS.operationalProjectsViewAll));
  const ownerOptions = useResponsibleOptions(has(ADMIN_PERMS.contractsViewAll));
  const [creatingProject, setCreatingProject] = useState(false);
  const customerProjects = useMemo(
    () =>
      projects.filter((project) =>
        supplierCreate ? !project.customerArchived : project.customerId === form.customerId,
      ),
    [projects, form.customerId, supplierCreate],
  );
  // A prefilled project (from a quote, opportunity or tender) can sit outside the
  // loaded project list; name it instead of showing its database id.
  const outsideProjectId =
    form.operationalProjectId != null &&
    !customerProjects.some((project) => project.id === form.operationalProjectId)
      ? form.operationalProjectId
      : null;
  const [outsideProjectLabel, setOutsideProjectLabel] = useState<string | null>(null);
  useEffect(() => {
    setOutsideProjectLabel(null);
    if (outsideProjectId == null) return;
    let cancelled = false;
    adminApi
      .getOperationalProject(outsideProjectId)
      .then(({ data }) => {
        if (!cancelled) setOutsideProjectLabel(`${data.code} · ${data.name}`);
      })
      // Without access to the project, say so instead of showing its id.
      .catch(() => undefined);
    return () => {
      cancelled = true;
    };
  }, [outsideProjectId]);
  const [formError, setFormError] = useState<string | null>(null);
  const formErrorRef = useRef<HTMLParagraphElement>(null);
  useEffect(() => {
    if (formError) formErrorRef.current?.focus();
  }, [formError]);

  const loadSuggestedContractNumber = useCallback(async () => {
    setSuggestedContractNumber(null);
    try {
      const { data } = await adminApi.previewNextContractNumber();
      setSuggestedContractNumber(data.contractNumber);
      setForm((current) =>
        current.contractNumber.trim() === ""
          ? { ...current, contractNumber: data.contractNumber }
          : current,
      );
    } catch {
      return;
    }
  }, []);

  useEffect(() => {
    if (sourceContractId && mode === "all") setDialogOpen(true);
  }, [sourceContractId, mode]);

  useEffect(() => {
    if (!sourceContractId) initializedContinuation.current = "";
    if (!sourceContractId || !continuation.source || mode !== "all") return;
    const key = `${sourceContractId}:${prefillOpportunityId}`;
    if (initializedContinuation.current === key) return;
    initializedContinuation.current = key;
    setForm((current) => ({
      ...(prefillOpportunityId ? current : emptyForm),
      direction: "Upstream",
      type: continuation.source!.type === "Unclassified" ? current.type : continuation.source!.type,
      customerId: continuation.source!.customerId,
      operationalProjectId:
        (prefillOpportunityId ? current.operationalProjectId : null) ??
        continuation.source!.operationalProjectId ??
        null,
      scopeOfWork: continuation.source!.scopeOfWork ?? "",
    }));
    setDialogOpen(true);
    void loadSuggestedContractNumber();
  }, [
    sourceContractId,
    continuation.source,
    mode,
    prefillOpportunityId,
    loadSuggestedContractNumber,
  ]);

  const clearCreateParams = () => {
    if (!sourceContractId && !prefillOpportunityId && !fromQuoteId && !supplierCreate) return;
    setSearchParams(
      (current) => {
        const next = new URLSearchParams(current);
        for (const key of [
          "createSupplier",
          "sourceContractId",
          "opportunityId",
          "fromQuote",
          "quoteCode",
          "customerId",
          "operationalProjectId",
          "value",
          "quoteType",
        ])
          next.delete(key);
        return next;
      },
      { replace: true },
    );
  };

  const closeCreate = () => {
    if (saving) return;
    setDialogOpen(false);
    clearCreateParams();
    setFormError(null);
    setSuggestedContractNumber(null);
  };

  const openCreate = () => {
    clearCreateParams();
    createAttempt.current = { body: "", key: "" };
    const selectedProject =
      projectFilter === "all"
        ? null
        : (projects.find((project) => project.id === projectFilter && !project.customerArchived) ??
          null);
    const direction =
      fixedDirection ?? (directionFilter === "all" ? emptyForm.direction : directionFilter);
    setForm({
      ...emptyForm,
      direction,
      type: direction === "Downstream" ? "Supply" : emptyForm.type,
      customerId: selectedProject?.customerId ?? null,
      operationalProjectId: selectedProject?.id ?? null,
    });
    setFormError(null);
    setQuickProjectName(null);
    setDialogOpen(true);
    void loadSuggestedContractNumber();
  };

  useEffect(() => {
    if (!supplierCreate) return;
    createAttempt.current = { body: "", key: "" };
    setForm({
      ...emptyForm,
      direction: "Downstream",
      type: "Supply",
      operationalProjectId: prefillOperationalProjectId,
    });
    setFormError(null);
    setDialogOpen(true);
    void loadSuggestedContractNumber();
  }, [supplierCreate, prefillOperationalProjectId, loadSuggestedContractNumber]);

  useEffect(() => {
    if (!supplierCreate) return;
    setForm((current) => {
      if (current.direction !== "Downstream") return current;
      const project = projects.find(
        (row) => row.id === current.operationalProjectId && !row.customerArchived,
      );
      return current.customerId === (project?.customerId ?? null)
        ? current
        : { ...current, customerId: project?.customerId ?? null };
    });
  }, [supplierCreate, projects, form.operationalProjectId]);

  // Arriving from an opportunity or a quote opens the form; a file quote has no opportunity.
  // The form validates any missing details before saving.
  useEffect(() => {
    if (supplierCreate || mode !== "all" || (prefillOpportunityId === null && fromQuoteId === null))
      return;
    setForm({
      ...emptyForm,
      direction: fixedDirection ?? emptyForm.direction,
      type: fixedDirection === "Downstream" ? "Supply" : (prefillType ?? emptyForm.type),
      customerId: prefillCustomerId,
      operationalProjectId: prefillOperationalProjectId,
      opportunityId: prefillOpportunityId,
      quoteId: fromQuoteId,
      value: prefillValue ?? 0,
    });
    setFormError(null);
    setQuickProjectName(null);
    setDialogOpen(true);
    void loadSuggestedContractNumber();
    // Runs once per navigation carrying the parameters.
  }, [
    fixedDirection,
    fromQuoteId,
    loadSuggestedContractNumber,
    mode,
    prefillCustomerId,
    prefillOperationalProjectId,
    prefillOpportunityId,
    prefillType,
    prefillValue,
    supplierCreate,
  ]);
  const patchMilestone = (index: number, patch: Partial<MilestoneDraft>) => {
    setForm((prev) => ({
      ...prev,
      milestones: prev.milestones.map((m, i) => (i === index ? { ...m, ...patch } : m)),
    }));
  };
  const addMilestone = () => {
    setForm((prev) => ({
      ...prev,
      milestones: [...prev.milestones, blankMilestone(prev.milestones.length + 1)],
    }));
  };
  const removeMilestone = (index: number) => {
    setForm((prev) => ({
      ...prev,
      milestones: prev.milestones
        .filter((_, i) => i !== index)
        .map((m, i) => ({ ...m, order: i + 1 })),
    }));
  };
  const moveMilestone = (index: number, direction: -1 | 1) => {
    setForm((prev) => {
      const next = [...prev.milestones];
      const target = index + direction;
      if (target < 0 || target >= next.length) return prev;
      [next[index], next[target]] = [next[target], next[index]];
      return { ...prev, milestones: next.map((m, i) => ({ ...m, order: i + 1 })) };
    });
  };
  const applyPreset30_30_30_10 = async () => {
    // Guard against accidental overwrite — users who already spent time
    // filling in the schedule should be asked before wiping it.
    const hasWork = form.milestones.some((m) => m.name.trim() !== "" || m.percentValue > 0);
    if (
      hasWork &&
      !(await confirmAction(t("contracts.milestonePresetConfirm"), { destructive: false }))
    )
      return;
    const percentages = [30, 30, 30, 10];
    setForm((prev) => ({
      ...prev,
      milestones: percentages.map((percentValue, index) => ({
        ...blankMilestone(index + 1),
        name: t(`contracts.milestonePreset.item${index + 1}`),
        percentValue,
      })),
    }));
  };

  const milestoneSum = useMemo(
    () =>
      form.milestones.reduce(
        (acc, m) => acc + (Number.isFinite(m.percentValue) ? m.percentValue : 0),
        0,
      ),
    [form.milestones],
  );
  // Server tolerance is `Math.Abs(sum - 100) > 0.01` — mirror it here with
  // `<= 0.01` so the client acceptance window is not a strict subset of the
  // server's. Without this, a schedule that sums to exactly 100.01 would be
  // rejected by the client badge but accepted by the server, and vice versa.
  const milestoneSumOk = form.milestones.length === 0 || Math.abs(milestoneSum - 100) <= 0.01;

  // Opportunities and directly created contracts may reach this form
  // before their customer has a project; open one here instead of sending the
  // user away to the project screen and back.
  const createProjectInline = async () => {
    const name = quickProjectName?.trim() ?? "";
    if (form.customerId == null) return;
    if (!name) {
      setFormError(t("contracts.quickProject.nameRequired"));
      return;
    }
    if (!quickManagerId) {
      setFormError(t("people.managerRequired"));
      return;
    }
    setCreatingProject(true);
    setFormError(null);
    try {
      const { data } = await adminApi.createOperationalProject({
        name,
        customerId: form.customerId,
        projectManagerUserId: quickManagerId,
      });
      setProjects((current) => [...current, data]);
      setForm((current) => ({ ...current, operationalProjectId: data.id }));
      setQuickProjectName(null);
      toast({ title: t("contracts.quickProject.created", { code: data.code }) });
    } catch (err) {
      setFormError(getErrorMessage(err) ?? t("common.error"));
    } finally {
      setCreatingProject(false);
    }
  };

  const submit = async () => {
    if (saving) return;
    setFormError(null);
    const effectiveDirection = fixedDirection ?? form.direction;
    if (form.customerId == null) {
      setFormError(t("form.required"));
      return;
    }
    if (form.operationalProjectId == null) {
      setFormError(t("contracts.validation.operationalProjectRequired"));
      return;
    }
    if (effectiveDirection === "Downstream" && form.vendorId == null) {
      setFormError(t("contracts.validation.vendorRequired"));
      return;
    }
    if (form.signedDate && form.startDate && form.startDate < form.signedDate) {
      // Sanity check: start date shouldn't be before signed date.
      setFormError(t("form.invalidDateRange"));
      return;
    }
    if (form.startDate && form.endDate && form.endDate < form.startDate) {
      setFormError(t("form.invalidDateRange"));
      return;
    }
    if (form.milestones.length > 0) {
      if (!milestoneSumOk) {
        setFormError(t("contracts.milestoneSumInvalid"));
        return;
      }
      for (const m of form.milestones) {
        if (!m.name.trim()) {
          setFormError(t("contracts.milestoneNameRequired"));
          return;
        }
        if (m.status === "Paid" && !m.actualPaymentDate) {
          setFormError(t("contracts.milestoneActualPaymentDateRequired"));
          return;
        }
      }
    }
    const milestonesPayload: ContractPaymentMilestoneRequest[] = form.milestones.map((m, i) => ({
      order: i + 1,
      name: m.name.trim(),
      percentValue: Number.isFinite(m.percentValue) ? m.percentValue : 0,
      dueDate: toIsoTimestamp(m.dueDate),
      actualPaymentDate: m.status === "Paid" ? toIsoTimestamp(m.actualPaymentDate) : null,
      status: m.status,
      note: m.note.trim() || null,
    }));
    const enteredContractNumber = form.contractNumber.trim();
    if (
      continuation.loading ||
      continuation.error ||
      (sourceContractId && !continuation.source) ||
      (continuation.source &&
        (!continuation.reason.trim() || continuation.reason.trim().length > 2000))
    ) {
      setFormError(continuation.error || t("continuation.validation"));
      return;
    }
    // The owner comes from the opportunity or customer; with neither, the author picks one.
    const needsOwnerPick =
      !supplierCreate && !customers.find((item) => item.id === form.customerId)?.ownerUserId;
    if (needsOwnerPick && !form.ownerUserId) {
      setFormError(t("people.ownerRequired"));
      return;
    }
    const payload: UpsertContractRequest = {
      fromPurchasing: supplierCreate || undefined,
      ownerUserId: needsOwnerPick ? form.ownerUserId : null,
      ...continuation.payload,
      contractNumber:
        enteredContractNumber === suggestedContractNumber ? null : enteredContractNumber || null,
      customerId: form.customerId,
      direction: effectiveDirection,
      type: form.type,
      vendorId: effectiveDirection === "Downstream" ? form.vendorId : null,
      operationalProjectId: form.operationalProjectId,
      opportunityId: form.opportunityId,
      quoteId: form.quoteId,
      status: form.status,
      signedDate: toIsoTimestamp(form.signedDate),
      startDate: toIsoTimestamp(form.startDate),
      endDate: toIsoTimestamp(form.endDate),
      value: Number.isFinite(form.value) ? Math.max(0, form.value) : 0,
      scopeOfWork: form.scopeOfWork.trim() || null,
      note: form.note.trim() || null,
      warrantyMonths: warrantyMonthsPayload(effectiveDirection, form.warrantyMonths),
      // Always send the current milestone list — the server treats null as
      // "leave alone" and array as replace-in-full. An empty array wipes
      // the schedule, which is what the user sees on-screen.
      paymentMilestones: milestonesPayload,
    };
    setSaving(true);
    try {
      const serialized = JSON.stringify(payload);
      if (createAttempt.current.body !== serialized)
        createAttempt.current = { body: serialized, key: randomId() };
      const created = await adminApi.createContract(payload, createAttempt.current.key);
      if (supplierCreate || continuation.source) {
        navigate(`/admin/contracts/${created.data.id}`);
        return;
      }
      toast({ title: t("form.created") });
      setDialogOpen(false);
      clearCreateParams();
      await load();
    } catch (err) {
      setFormError(getUiError(err, t));
    } finally {
      setSaving(false);
    }
  };

  const remove = async (row: ContractResponse) => {
    setDeletingContract(row);
    setDeleteImpact(null);
    setDeleteError(null);
    setDeleteImpactLoading(true);
    try {
      const response = await adminApi.getContractDeletionImpact(row.id);
      setDeleteImpact(response.data);
    } catch (err) {
      setDeleteError(getErrorMessage(err) ?? t("common.error"));
    } finally {
      setDeleteImpactLoading(false);
    }
  };

  const confirmDelete = async (confirmation: string) => {
    if (!deletingContract || !deleteImpact) return null;
    setDeleteBusy(true);
    setDeleteError(null);
    try {
      const response = await adminApi.deleteContract(deletingContract.id, {
        planToken: deleteImpact.planToken,
        confirmation,
        rowVersion: deletingContract.rowVersion,
      });
      return response.status === 204 ? null : response.data;
    } catch (err) {
      setDeleteError(getErrorMessage(err) ?? t("common.error"));
      throw err;
    } finally {
      setDeleteBusy(false);
    }
  };

  const completeDelete = async () => {
    setDeletingContract(null);
    setDeleteImpact(null);
    toast({ title: t("form.deleted") });
    if (contracts.length === 1 && page > 1) setPage((current) => current - 1);
    else await load();
  };

  const exportCsv = async () => {
    setExporting(true);
    setExportProgress({ current: 0, total });
    try {
      const exportParams = buildListParams(1, PAGE_SIZE);
      delete exportParams.page;
      delete exportParams.pageSize;
      const exportData = (await adminApi.exportContracts(exportParams)).data;
      const rows = exportData.items;
      setExportProgress({ current: rows.length, total: exportData.total });

      downloadCsv({
        filename: createCsvFilename(
          mode === "upstream"
            ? "primary-contracts"
            : mode === "downstream"
              ? "input-contracts"
              : "contracts",
        ),
        columns: [
          { header: t("contracts.field.number"), value: "contractNumber" },
          { header: t("contracts.field.customer"), value: (r) => r.customerName ?? "" },
          {
            header: t("contracts.field.operationalProject"),
            value: (r) => r.operationalProjectCode ?? "",
          },
          // The project's site details (NICON feedback row 25), for projects the user may open.
          {
            header: t("operationalProjects.field.siteAddress"),
            value: (r) => r.projectSite?.siteAddress ?? "",
          },
          {
            header: t("operationalProjects.field.constructionKind"),
            value: (r) =>
              r.projectSite?.constructionKind
                ? t(`operationalProjects.constructionKind.${r.projectSite.constructionKind}`)
                : "",
          },
          {
            header: t("operationalProjects.field.businessSector"),
            value: (r) =>
              r.projectSite?.businessSectorName ?? r.projectSite?.businessSectorCode ?? "",
          },
          {
            header: t("operationalProjects.field.siteArea"),
            value: (r) => r.projectSite?.siteAreaM2 ?? "",
          },
          {
            header: t("contracts.field.direction"),
            value: (r) => t(`contracts.direction.${r.direction}`),
          },
          { header: t("contracts.field.type"), value: (r) => t(`contracts.type.${r.type}`) },
          {
            header: t("contracts.field.counterparty"),
            value: (r) => r.vendorName ?? r.customerName ?? "",
          },
          { header: t("contracts.field.status"), value: (r) => t(`contracts.status.${r.status}`) },
          {
            header: t("contracts.phase.label"),
            value: (r) => (r.phase ? t(contractPhaseKey(r.phase, r.direction)) : ""),
          },
          { header: t("contracts.field.signedDate"), value: (r) => exportDate(r.signedDate) },
          { header: t("contracts.field.startDate"), value: (r) => exportDate(r.startDate) },
          { header: t("contracts.field.endDate"), value: (r) => exportDate(r.endDate) },
          { header: t("contracts.field.originalValue"), value: "value" },
          { header: t("contracts.field.approvedVoTotal"), value: "approvedVoTotal" },
          { header: t("contracts.field.currentValue"), value: "currentValue" },
          {
            header: t(
              mode === "downstream"
                ? "contracts.input.nextPaymentDueDate"
                : "contracts.field.nextPaymentDueDate",
            ),
            value: (r) => exportDate(r.nextPaymentDueDate),
          },
          {
            header: t(
              mode === "downstream"
                ? "contracts.input.nextPaymentAmount"
                : "contracts.field.nextPaymentAmount",
            ),
            value: (r) => r.nextPaymentAmount ?? "",
          },
          ...(mode === "all"
            ? [
                {
                  header: t("contracts.field.outstandingScheduledAmount"),
                  value: "outstandingScheduledAmount" as const,
                },
              ]
            : [
                {
                  header: t(
                    mode === "downstream"
                      ? "financeOverview.figure.payable"
                      : "financeOverview.figure.receivable",
                  ),
                  value: "contractRemaining" as const,
                },
              ]),
          { header: t("contracts.field.owner"), value: (r) => r.ownerName ?? "" },
        ],
        rows,
      });
    } catch (exportError) {
      toast({ variant: "destructive", title: getErrorMessage(exportError) ?? t("common.error") });
    } finally {
      setExporting(false);
      setExportProgress({ current: 0, total: 0 });
    }
  };

  if (!initialLoaded && loading && !sourceContractId && !prefillOpportunityId) {
    return (
      <AdminLayout>
        <div>
          <PageLoading />
        </div>
      </AdminLayout>
    );
  }
  if (error && !dialogOpen && !sourceContractId && !prefillOpportunityId) {
    return (
      <AdminLayout>
        <div>
          <PageError message={error} onRetry={() => void load()} />
        </div>
      </AdminLayout>
    );
  }

  return (
    <AdminLayout>
      <div className="space-y-4">
        <PageHeader
          title={t(
            mode === "upstream"
              ? "financeNav.receivableTitle"
              : mode === "downstream"
                ? "financeNav.payableTitle"
                : "nav.crmContracts",
          )}
          count={allCount}
          description={t(
            mode === "upstream"
              ? "contracts.primary.subtitle"
              : mode === "downstream"
                ? "contracts.input.subtitle"
                : "contracts.subtitle",
          )}
          actions={
            <>
              <Button
                variant="outline"
                onClick={() => void exportCsv()}
                disabled={total === 0 || loading || exporting}
              >
                <Download />
                {exporting
                  ? t("contracts.exportProgress", exportProgress)
                  : t("common.exportExcel")}
              </Button>
              {canManageMaster && (
                <Button onClick={openCreate}>
                  <Plus /> {t("contracts.newContract")}
                </Button>
              )}
            </>
          }
        />

        {isFinanceWorkspace && <FinanceTabs section="contracts" />}

        {isFinanceWorkspace && (
          <div className="flex flex-col gap-2 rounded-lg border border-info/40 bg-info-soft px-4 py-3 text-sm text-info-strong sm:flex-row sm:items-center sm:justify-between">
            <p>{t("contracts.finance.masterManagedElsewhere")}</p>
            {has(ADMIN_PERMS.contracts) && (
              <Button asChild variant="outline" size="sm" className="shrink-0 bg-card">
                <Link to={`/admin/contracts?direction=${fixedDirection}`}>
                  {t("contracts.finance.openRegistry")}
                </Link>
              </Button>
            )}
          </div>
        )}

        {mode !== "all" && (
          <dl
            className="flex flex-wrap gap-x-8 gap-y-2 text-sm"
            aria-label={t("contracts.summary.label")}
          >
            <div className="flex items-baseline gap-2">
              <dt className="text-muted-foreground">{t("contracts.summary.currentValue")}</dt>
              <dd className="font-semibold tabular-nums">{formatVnd(summary.totalCurrentValue)}</dd>
            </div>
            <div className="flex items-baseline gap-2">
              <dt className="text-muted-foreground">
                {t(
                  mode === "downstream"
                    ? "contracts.summary.dueSoonPayment"
                    : "contracts.summary.dueSoonCollection",
                )}
              </dt>
              <dd className="font-semibold tabular-nums text-warning-strong">
                {groupNumber(summary.dueSoonContractCount)}
              </dd>
            </div>
          </dl>
        )}

        {metadataError && (
          <div
            role="status"
            className="rounded-md border border-warning/40 bg-warning-soft px-3 py-2 text-sm text-warning-strong"
          >
            {metadataError}
          </div>
        )}

        {/* Refreshes announce themselves here rather than replacing the page. */}
        {loading && initialLoaded ? (
          <p className="px-1 text-xs text-muted-foreground">{t("common.loading")}</p>
        ) : null}

        <ListPanel
          views={
            <ListTabs
              label={t("contracts.phase.label")}
              tabs={quickViews}
              value={quickView}
              onChange={selectQuickView}
            />
          }
          search={
            <>
              <div className="min-w-0">
                <Label className="sr-only" htmlFor="c-search">
                  {t("common.search")}
                </Label>
                <div className="relative">
                  <SearchIcon className="pointer-events-none absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-muted-foreground" />
                  <Input
                    id="c-search"
                    value={search}
                    onChange={(e) => setSearch(e.target.value)}
                    placeholder={t("contracts.searchPlaceholderTaxId")}
                    className="pl-9"
                  />
                </div>
              </div>
            </>
          }
          filterCount={filterCount}
          filtersOpen={filtersOpen}
          onFiltersOpenChange={setFiltersOpen}
          onClear={filtersActive ? resetFilters : undefined}
          tools={
            <ColumnMenu
              columns={[
                {
                  id: "dates",
                  label: `${t("contracts.field.signedDate")} / ${t("contracts.field.endDate")}`,
                },
                { id: "value", label: t("contracts.field.currentValue") },
                ...(mode !== "all"
                  ? [
                      {
                        id: "payment",
                        label: t(
                          mode === "downstream"
                            ? "contracts.input.nextPayment"
                            : "contracts.field.nextCollection",
                        ),
                      },
                    ]
                  : []),
              ]}
              isShown={columns.isShown}
              onToggle={columns.toggle}
            />
          }
          filters={
            <>
              <div className="space-y-1.5">
                <Label className="text-xs" htmlFor="c-status">
                  {t("contracts.field.status")}
                </Label>
                <Select
                  value={statusFilter}
                  onValueChange={(value) => {
                    setStatusFilter(value as ContractStatus | "all");
                    if (value === "Cancelled") {
                      setPhaseFilter("all");
                      setOverdueOnly(false);
                    }
                    setPage(1);
                  }}
                >
                  <SelectTrigger id="c-status">
                    <SelectValue />
                  </SelectTrigger>
                  <SelectContent>
                    <SelectItem value="all">{t("contracts.filter.allStatuses")}</SelectItem>
                    {CONTRACT_STATUSES.map((status) => (
                      <SelectItem key={status} value={status}>
                        {t(`contracts.status.${status}`)}
                      </SelectItem>
                    ))}
                  </SelectContent>
                </Select>
              </div>
              <div className="min-w-0 space-y-1">
                <Label className="text-xs" htmlFor="c-customer">
                  {t("contracts.field.customer")}
                </Label>
                <Select
                  value={customerFilter === "all" ? "all" : String(customerFilter)}
                  onValueChange={(value) => {
                    const customerId = value === "all" ? "all" : Number(value);
                    setCustomerFilter(customerId);
                    setPage(1);
                    if (
                      projectFilter !== "all" &&
                      (customerId === "all" ||
                        filterOptions.projects.find((project) => project.id === projectFilter)
                          ?.customerId !== customerId)
                    ) {
                      setProjectFilter("all");
                    }
                  }}
                >
                  <SelectTrigger id="c-customer">
                    <SelectValue />
                  </SelectTrigger>
                  <SelectContent className="max-h-72">
                    <SelectItem value="all">{t("contracts.filter.allCustomers")}</SelectItem>
                    {filterOptions.customers.map((c) => (
                      <SelectItem key={c.id} value={String(c.id)}>
                        {c.name}
                      </SelectItem>
                    ))}
                  </SelectContent>
                </Select>
              </div>
              {canViewOperationalProjects && (
                <div className="min-w-0 space-y-1">
                  <Label className="text-xs" htmlFor="c-project">
                    {t("contracts.field.operationalProject")}
                  </Label>
                  <Select
                    value={projectFilter === "all" ? "all" : String(projectFilter)}
                    onValueChange={(value) => {
                      setProjectFilter(value === "all" ? "all" : Number(value));
                      setPage(1);
                    }}
                  >
                    <SelectTrigger id="c-project">
                      <SelectValue />
                    </SelectTrigger>
                    <SelectContent className="max-h-72">
                      <SelectItem value="all">
                        {t("contracts.filter.allOperationalProjects")}
                      </SelectItem>
                      {filterOptions.projects
                        .filter(
                          (project) =>
                            customerFilter === "all" || project.customerId === customerFilter,
                        )
                        .map((project) => (
                          <SelectItem key={project.id} value={String(project.id)}>
                            {project.code} · {project.name}
                          </SelectItem>
                        ))}
                    </SelectContent>
                  </Select>
                </div>
              )}
              <div className="min-w-0 space-y-1">
                <Label className="text-xs" htmlFor="c-owner">
                  {t("contracts.field.owner")}
                </Label>
                <SearchableSelect
                  value={ownerFilter === "all" ? "all" : String(ownerFilter)}
                  onChange={(value) => {
                    setOwnerFilter(value === "all" ? "all" : Number(value));
                    setPage(1);
                  }}
                  id="c-owner"
                  ariaLabel={t("people.select")}
                  options={[
                    { value: "all", label: t("contracts.filter.allOwners") },
                    ...filterOptions.owners.map((person) => personOption(person, t)),
                  ]}
                />
              </div>
              <div className="min-w-0 space-y-1 sm:col-span-2">
                <span className="text-xs">{t("contracts.filter.endRange")}</span>
                <div className="flex gap-1">
                  <Input
                    id="c-end-from"
                    aria-label={t("contracts.filter.endFrom")}
                    type="date"
                    min={DATE_MIN}
                    max={DATE_MAX}
                    value={endFrom}
                    onChange={(e) => {
                      setEndFrom(e.target.value);
                      setPage(1);
                    }}
                    className="min-w-0 flex-1"
                  />
                  <Input
                    id="c-end-to"
                    aria-label={t("contracts.filter.endTo")}
                    type="date"
                    min={DATE_MIN}
                    max={DATE_MAX}
                    value={endTo}
                    onChange={(e) => {
                      setEndTo(e.target.value);
                      setPage(1);
                    }}
                    className="min-w-0 flex-1"
                  />
                </div>
              </div>
              {fixedDirection === null && (
                <div className="min-w-0 space-y-1">
                  <Label className="text-xs" htmlFor="c-direction">
                    {t("contracts.field.direction")}
                  </Label>
                  <Select
                    value={directionFilter}
                    onValueChange={(value) => {
                      setDirectionFilter(value as ContractDirection | "all");
                      setPage(1);
                    }}
                  >
                    <SelectTrigger id="c-direction">
                      <SelectValue />
                    </SelectTrigger>
                    <SelectContent>
                      <SelectItem value="all">{t("contracts.filter.allDirections")}</SelectItem>
                      {(classification?.directions ?? []).map((direction) => (
                        <SelectItem key={direction} value={direction}>
                          {t(`contracts.direction.${direction}`)}
                        </SelectItem>
                      ))}
                    </SelectContent>
                  </Select>
                </div>
              )}
              <div className="min-w-0 space-y-1">
                <Label className="text-xs" htmlFor="c-type">
                  {t("contracts.field.type")}
                </Label>
                <Select
                  value={typeFilter}
                  onValueChange={(value) => {
                    setTypeFilter(value as ContractType | "all");
                    setPage(1);
                  }}
                >
                  <SelectTrigger id="c-type">
                    <SelectValue />
                  </SelectTrigger>
                  <SelectContent>
                    <SelectItem value="all">{t("contracts.filter.allTypes")}</SelectItem>
                    <SelectItem value="Unclassified">{t("contracts.type.Unclassified")}</SelectItem>
                    {(classification?.types ?? [])
                      .filter(
                        (type) =>
                          fixedDirection === null ||
                          classification?.allowedTypes[fixedDirection].includes(type),
                      )
                      .map((type) => (
                        <SelectItem key={type} value={type}>
                          {t(`contracts.type.${type}`)}
                        </SelectItem>
                      ))}
                  </SelectContent>
                </Select>
              </div>
              {fixedDirection !== "Upstream" && (
                <div className="min-w-0 space-y-1">
                  <Label className="text-xs" htmlFor="c-vendor">
                    {t("contracts.field.vendor")}
                  </Label>
                  <Select
                    value={vendorFilter === "all" ? "all" : String(vendorFilter)}
                    onValueChange={(value) => {
                      setVendorFilter(value === "all" ? "all" : Number(value));
                      setPage(1);
                    }}
                  >
                    <SelectTrigger id="c-vendor">
                      <SelectValue />
                    </SelectTrigger>
                    <SelectContent className="max-h-72">
                      <SelectItem value="all">{t("contracts.filter.allVendors")}</SelectItem>
                      {(classification?.vendors ?? []).map((vendor) => (
                        <SelectItem key={vendor.id} value={String(vendor.id)}>
                          {vendor.vendorCode} · {vendor.companyName}
                        </SelectItem>
                      ))}
                    </SelectContent>
                  </Select>
                </div>
              )}
              <div className="min-w-0 space-y-1">
                <span className="text-xs">{t("contracts.filter.signedRange")}</span>
                <div className="flex gap-1">
                  <Input
                    aria-label={t("contracts.filter.signedFrom")}
                    type="date"
                    min={DATE_MIN}
                    max={DATE_MAX}
                    value={signedFrom}
                    onChange={(e) => {
                      setSignedFrom(e.target.value);
                      setPage(1);
                    }}
                    className="min-w-0 flex-1"
                  />
                  <Input
                    aria-label={t("contracts.filter.signedTo")}
                    type="date"
                    min={DATE_MIN}
                    max={DATE_MAX}
                    value={signedTo}
                    onChange={(e) => {
                      setSignedTo(e.target.value);
                      setPage(1);
                    }}
                    className="min-w-0 flex-1"
                  />
                </div>
              </div>
              <div className="min-w-0 space-y-1 sm:col-span-2 lg:col-span-2">
                <span className="text-xs">{t("contracts.filter.valueRange")}</span>
                <div className="flex gap-1">
                  <MoneyInput
                    value={Number(valueMin) || 0}
                    onChange={(value) => {
                      setValueMin(value ? String(value) : "");
                      setPage(1);
                    }}
                    aria-label={t("contracts.filter.valueMin")}
                    placeholder={t("contracts.filter.min")}
                    className="min-w-0 flex-1"
                  />
                  <MoneyInput
                    value={Number(valueMax) || 0}
                    onChange={(value) => {
                      setValueMax(value ? String(value) : "");
                      setPage(1);
                    }}
                    aria-label={t("contracts.filter.valueMax")}
                    placeholder={t("contracts.filter.max")}
                    className="min-w-0 flex-1"
                  />
                </div>
              </div>
              <div className="min-w-0 space-y-1">
                <Label className="text-xs" htmlFor="c-sort-by">
                  {t("contracts.sort.label")}
                </Label>
                <Select
                  value={sortBy}
                  onValueChange={(value) => {
                    setSortBy(value as ContractSortBy);
                    setPage(1);
                  }}
                >
                  <SelectTrigger id="c-sort-by">
                    <SelectValue />
                  </SelectTrigger>
                  <SelectContent>
                    {(
                      ["signedDate", "endDate", "value", "contractNumber", "updatedAt"] as const
                    ).map((field) => (
                      <SelectItem key={field} value={field}>
                        {t(`contracts.sort.${field}`)}
                      </SelectItem>
                    ))}
                  </SelectContent>
                </Select>
              </div>
              <div className="min-w-0 space-y-1">
                <Label className="text-xs" htmlFor="c-sort-direction">
                  {t("contracts.sort.direction")}
                </Label>
                <Select
                  value={sortDirection}
                  onValueChange={(value) => {
                    setSortDirection(value as SortDirection);
                    setPage(1);
                  }}
                >
                  <SelectTrigger id="c-sort-direction">
                    <SelectValue />
                  </SelectTrigger>
                  <SelectContent>
                    <SelectItem value="desc">{t("contracts.sort.desc")}</SelectItem>
                    <SelectItem value="asc">{t("contracts.sort.asc")}</SelectItem>
                  </SelectContent>
                </Select>
              </div>
            </>
          }
        >
          {/* List */}
          {contracts.length === 0 ? (
            <div className="bg-blueprint-grid flex flex-col items-center gap-3 p-10 text-center text-sm text-muted-foreground">
              <div className="rounded-xl border border-border/80 bg-card p-3">
                <SearchIcon className="h-5 w-5 text-muted-foreground" aria-hidden />
              </div>
              {filtersActive ? (
                <>
                  <p>{t("contracts.noMatch")}</p>
                  <Button variant="outline" size="sm" onClick={resetFilters}>
                    {t("common.clearFilters")}
                  </Button>
                </>
              ) : (
                <>
                  <p>{t("contracts.empty")}</p>
                  {canManageMaster && (
                    <Button size="sm" variant="outline" onClick={openCreate}>
                      <Plus className="mr-1.5 h-4 w-4" /> {t("contracts.newContract")}
                    </Button>
                  )}
                </>
              )}
            </div>
          ) : (
            <div>
              {/* Mobile / tablet cards (<lg) */}
              <ul className="grid gap-3 p-3 xl:hidden">
                {contracts.map((row) => {
                  const deadlineState = getDeadlineState(row);
                  const isDownstream = row.direction === "Downstream";
                  return (
                    <li
                      key={row.id}
                      data-testid={`contract-card-${row.id}`}
                      className="erp-surface erp-surface-interactive relative rounded-xl border bg-card p-3.5"
                    >
                      <Link
                        to={detailUrl(row.id)}
                        className="absolute inset-0 z-0 rounded-xl transition-colors hover:bg-muted/20 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring focus-visible:ring-offset-2"
                        aria-label={`${t("common.view")} ${row.contractNumber}`}
                      />
                      <div className="pointer-events-none relative z-10">
                        <div className="flex items-start justify-between gap-2">
                          <div className="flex min-w-0 items-start gap-2">
                            <div className="min-w-0">
                              <Link
                                to={detailUrl(row.id)}
                                className={`pointer-events-auto inline-flex items-center gap-1 break-words rounded-md border px-2 py-0.5 pointer-coarse:py-1 font-mono text-xs font-semibold [overflow-wrap:anywhere] transition-colors ${
                                  isDownstream
                                    ? "border-border bg-workspace text-foreground hover:bg-muted"
                                    : "border-border bg-workspace text-foreground hover:bg-muted"
                                }`}
                              >
                                {row.contractNumber}
                                <ExternalLink className="h-3 w-3 opacity-75" />
                              </Link>
                              <h3 className="mt-1.5 break-words text-sm font-semibold leading-tight text-foreground">
                                {row.customerName ?? "—"}{" "}
                                <ArchivedBadge archived={row.customerArchived} />
                              </h3>
                            </div>
                          </div>
                          <div className="flex min-w-0 flex-col items-end gap-1 text-right">
                            {row.phase && (
                              <span className="text-xs font-medium">
                                {t(contractPhaseKey(row.phase, row.direction))}
                              </span>
                            )}
                            <Badge variant="outline" className={STATUS_VARIANT[row.status]}>
                              {t(`contracts.status.${row.status}`)}
                            </Badge>
                            <span className="text-xs text-muted-foreground empty:hidden">
                              {contractWarrantyText(row, t)}
                            </span>
                            {deadlineState && (
                              <Badge
                                variant="outline"
                                className={
                                  deadlineState === "overdue"
                                    ? STATUS_TONE_CLASSES.late
                                    : STATUS_TONE_CLASSES.warning
                                }
                                title={t(
                                  deadlineState === "overdue"
                                    ? "contracts.overdueBadgeTitle"
                                    : "contracts.deadlineBadgeTitle",
                                )}
                              >
                                {t(
                                  deadlineState === "overdue"
                                    ? "contracts.overdueBadge"
                                    : "contracts.deadlineBadge",
                                )}
                              </Badge>
                            )}
                          </div>
                        </div>
                        <dl className="mt-2.5 grid grid-cols-[auto_1fr] gap-x-3 gap-y-1.5 rounded-lg border border-border/60 bg-workspace/40 px-2.5 py-2 text-xs">
                          <dt className="text-muted-foreground">{t("contracts.field.type")}</dt>
                          <dd>{t(`contracts.type.${row.type}`)}</dd>
                          <dt className="text-muted-foreground">
                            {t("contracts.field.operationalProject")}
                          </dt>
                          <dd className="min-w-0 break-words">
                            {row.operationalProjectCode ? (
                              <>
                                <span className="font-mono font-medium text-foreground">
                                  {row.operationalProjectCode}
                                </span>
                                {row.operationalProjectName
                                  ? ` · ${row.operationalProjectName}`
                                  : ""}
                              </>
                            ) : (
                              "—"
                            )}
                          </dd>
                          {mode !== "upstream" && (
                            <>
                              <dt className="text-muted-foreground">
                                {t("contracts.field.counterparty")}
                              </dt>
                              <dd>{row.vendorName ?? row.customerName ?? "—"}</dd>
                            </>
                          )}
                          <dt className="text-muted-foreground">
                            {t("contracts.field.currentValue")}
                          </dt>
                          <dd className="font-mono font-semibold tabular-nums text-foreground">
                            {formatMoney(row.currentValue, row.currency)}
                            {row.approvedVoTotal !== 0 && (
                              <span className="ml-1 font-mono font-normal text-success-strong">
                                ({t("contracts.field.voShort")}{" "}
                                {formatMoney(row.approvedVoTotal, row.currency)})
                              </span>
                            )}
                          </dd>
                          <dt className="text-muted-foreground">
                            {t("contracts.field.signedDate")}
                          </dt>
                          <dd className="font-mono tabular-nums">
                            {formatDate(row.signedDate, lang)}
                          </dd>
                          <dt className="text-muted-foreground">{t("contracts.field.endDate")}</dt>
                          <dd className="font-mono tabular-nums">
                            {formatDate(row.endDate, lang)}
                          </dd>
                          {mode !== "all" && (
                            <>
                              <dt className="text-muted-foreground">
                                {t(
                                  mode === "downstream"
                                    ? "contracts.input.nextPayment"
                                    : "contracts.field.nextCollection",
                                )}
                              </dt>
                              <dd className="font-mono tabular-nums">
                                {row.nextPaymentDueDate
                                  ? `${formatDate(row.nextPaymentDueDate, lang)} · ${formatMoney(row.nextPaymentAmount, row.currency)}`
                                  : "—"}
                                {row.overdueUnrequestedCount > 0 ? (
                                  <div className="font-sans font-semibold text-destructive">
                                    {t("contracts.demand.overdueUnrequestedCount").replace(
                                      "{count}",
                                      groupNumber(row.overdueUnrequestedCount),
                                    )}
                                  </div>
                                ) : null}
                              </dd>
                              <dt className="text-muted-foreground">
                                {t(
                                  mode === "downstream"
                                    ? "financeOverview.figure.payable"
                                    : "financeOverview.figure.receivable",
                                )}
                              </dt>
                              <dd className="font-mono tabular-nums">
                                {formatMoney(row.contractRemaining, row.currency)}
                                {mode === "upstream" && !!row.notScheduledAmount && (
                                  <span className="block font-sans text-xs text-muted-foreground">
                                    {t("financeOverview.figure.notScheduled")}:{" "}
                                    {formatMoney(row.notScheduledAmount, row.currency)}
                                  </span>
                                )}
                              </dd>
                            </>
                          )}
                          {row.ownerName && (
                            <>
                              <dt className="text-muted-foreground">
                                {t("contracts.field.owner")}
                              </dt>
                              <dd>
                                <PersonChip name={row.ownerName} size="xs" />
                              </dd>
                            </>
                          )}
                        </dl>
                        {canManageMaster && (
                          <div className="pointer-events-auto mt-3 flex flex-wrap items-center justify-end gap-1 border-t pt-2">
                            <Button
                              variant="ghost"
                              size="sm"
                              onClick={() => navigate(detailUrl(row.id, true))}
                            >
                              <Pencil className="mr-1 h-3.5 w-3.5" /> {t("common.edit")}
                            </Button>
                            <Button
                              variant="ghost"
                              size="sm"
                              onClick={() => remove(row)}
                              className="text-muted-foreground hover:bg-destructive/10 hover:text-destructive"
                            >
                              <Trash2 className="mr-1 h-3.5 w-3.5" /> {t("common.delete")}
                            </Button>
                          </div>
                        )}
                      </div>
                    </li>
                  );
                })}
              </ul>

              {/* Desktop table: reference facts sit under the contract number so status stays visible. */}
              <div className="hidden overflow-x-auto xl:block">
                <table className="w-full divide-y text-sm">
                  <thead className="bg-workspace/90 text-xs font-medium text-muted-foreground">
                    <tr>
                      <th className="px-3 py-3 text-left">{t("contracts.field.number")}</th>
                      {columns.isShown("dates") && (
                        <th className="whitespace-nowrap px-3 py-3 text-left">
                          {t("contracts.field.signedDate")} / {t("contracts.field.endDate")}
                        </th>
                      )}
                      {columns.isShown("value") && (
                        <th className="whitespace-nowrap px-3 py-3 text-right">
                          {t("contracts.field.currentValue")}
                        </th>
                      )}
                      {mode !== "all" && columns.isShown("payment") && (
                        <th className="whitespace-nowrap px-3 py-3 text-left">
                          {t(
                            mode === "downstream"
                              ? "contracts.input.nextPayment"
                              : "contracts.field.nextCollection",
                          )}
                        </th>
                      )}
                      {mode !== "all" && columns.isShown("payment") && (
                        <th className="px-3 py-3 text-right">
                          {t(
                            mode === "downstream"
                              ? "financeOverview.figure.payable"
                              : "financeOverview.figure.receivable",
                          )}
                        </th>
                      )}
                      <th className="whitespace-nowrap px-3 py-3 text-left">
                        {t("contracts.field.status")} / {t("contracts.field.owner")}
                      </th>
                      {canManageMaster && (
                        <th className="whitespace-nowrap px-3 py-3 text-right">
                          {t("common.actions")}
                        </th>
                      )}
                    </tr>
                  </thead>
                  <tbody className="divide-y divide-border/70">
                    {contracts.map((row) => {
                      const deadlineState = getDeadlineState(row);
                      const isDownstream = row.direction === "Downstream";
                      return (
                        <tr
                          key={row.id}
                          data-testid={`contract-row-${row.id}`}
                          data-navigation-active={hoveredContractId === row.id ? "true" : "false"}
                          className={`group cursor-pointer transition-colors ${hoveredContractId === row.id ? "bg-workspace" : ""}`}
                          {...rowAction(() => navigate(detailUrl(row.id)))}
                          onMouseEnter={() => setHoveredContractId(row.id)}
                          onMouseLeave={() => setHoveredContractId(null)}
                        >
                          <td className="min-w-56 px-3 py-3 align-top">
                            <Link
                              to={detailUrl(row.id)}
                              className={`inline-flex items-center gap-1 break-words rounded-md border px-2 py-0.5 font-mono text-xs font-semibold [overflow-wrap:anywhere] transition-colors ${
                                isDownstream
                                  ? "border-border bg-workspace text-foreground hover:bg-muted"
                                  : "border-border bg-workspace text-foreground hover:bg-muted"
                              }`}
                              onClick={(event) => event.stopPropagation()}
                            >
                              {row.contractNumber}
                              <ExternalLink className="h-3 w-3 shrink-0 opacity-75" />
                            </Link>
                            <div className="mt-1.5 font-semibold text-foreground">
                              {row.customerName ?? "—"}{" "}
                              <ArchivedBadge archived={row.customerArchived} />
                            </div>
                            <div className="mt-0.5 text-xs text-muted-foreground">
                              {t(`contracts.type.${row.type}`)}
                              {row.operationalProjectId ? (
                                <>
                                  {" · "}
                                  <Link
                                    to={`/admin/operational-projects/${row.operationalProjectId}`}
                                    className="font-mono font-medium text-foreground underline decoration-border underline-offset-2 hover:decoration-foreground"
                                    onClick={(event) => event.stopPropagation()}
                                  >
                                    {row.operationalProjectCode ?? t("common.view")}
                                  </Link>
                                </>
                              ) : null}
                              {mode !== "upstream" && row.vendorName
                                ? ` · ${t("contracts.field.counterparty")}: ${row.vendorName}`
                                : ""}
                            </div>
                          </td>
                          {columns.isShown("dates") && (
                            <td className="whitespace-nowrap px-3 py-3 align-top">
                              <div className="font-mono text-xs tabular-nums text-foreground">
                                {formatDate(row.signedDate, lang)}
                              </div>
                              <div className="mt-1 flex items-center gap-2 font-mono text-xs tabular-nums text-muted-foreground">
                                {formatDate(row.endDate, lang)}
                                {deadlineState && (
                                  <Badge
                                    variant="outline"
                                    className={cn(
                                      "font-sans",

                                      deadlineState === "overdue"
                                        ? STATUS_TONE_CLASSES.late
                                        : STATUS_TONE_CLASSES.warning,
                                    )}
                                    title={t(
                                      deadlineState === "overdue"
                                        ? "contracts.overdueBadgeTitle"
                                        : "contracts.deadlineBadgeTitle",
                                    )}
                                  >
                                    {t(
                                      deadlineState === "overdue"
                                        ? "contracts.overdueBadge"
                                        : "contracts.deadlineBadge",
                                    )}
                                  </Badge>
                                )}
                              </div>
                            </td>
                          )}
                          {columns.isShown("value") && (
                            <td className="whitespace-nowrap px-3 py-3 text-right align-top">
                              <div className="font-mono text-sm font-semibold tabular-nums text-foreground">
                                {formatMoney(row.currentValue, row.currency)}
                              </div>
                              {row.approvedVoTotal !== 0 && (
                                <div className="mt-0.5 font-mono text-xs font-medium tabular-nums text-success-strong">
                                  {t("contracts.field.voShort")}{" "}
                                  {formatMoney(row.approvedVoTotal, row.currency)}
                                </div>
                              )}
                            </td>
                          )}
                          {mode !== "all" && columns.isShown("payment") && (
                            <td className="whitespace-nowrap px-3 py-3 align-top text-xs">
                              {row.nextPaymentDueDate ? (
                                <>
                                  <div className="font-mono tabular-nums text-foreground">
                                    {formatDate(row.nextPaymentDueDate, lang)}
                                  </div>
                                  <div
                                    className={
                                      row.overduePaymentMilestoneCount > 0
                                        ? "font-mono font-semibold tabular-nums text-destructive"
                                        : "font-mono tabular-nums text-muted-foreground"
                                    }
                                  >
                                    {formatMoney(row.nextPaymentAmount, row.currency)}
                                  </div>
                                  {row.overdueUnrequestedCount > 0 ? (
                                    <div className="max-w-28 whitespace-normal font-semibold text-destructive">
                                      {t("contracts.demand.overdueUnrequestedCount").replace(
                                        "{count}",
                                        groupNumber(row.overdueUnrequestedCount),
                                      )}
                                    </div>
                                  ) : null}
                                </>
                              ) : (
                                "—"
                              )}
                            </td>
                          )}
                          {mode !== "all" && columns.isShown("payment") && (
                            <td className="px-3 py-3 text-right align-top">
                              <div className="whitespace-nowrap font-mono tabular-nums">
                                {formatMoney(row.contractRemaining, row.currency)}
                              </div>
                              {mode === "upstream" && !!row.notScheduledAmount && (
                                <div className="mt-0.5 text-xs text-muted-foreground">
                                  {t("financeOverview.figure.notScheduled")}:{" "}
                                  <span className="whitespace-nowrap font-mono tabular-nums">
                                    {formatMoney(row.notScheduledAmount, row.currency)}
                                  </span>
                                </div>
                              )}
                            </td>
                          )}
                          <td className="whitespace-nowrap px-3 py-3 align-top">
                            {row.phase && (
                              <div className="mb-1 max-w-44 whitespace-normal text-xs font-medium">
                                {t(contractPhaseKey(row.phase, row.direction))}
                              </div>
                            )}
                            <Badge variant="outline" className={STATUS_VARIANT[row.status]}>
                              {t(`contracts.status.${row.status}`)}
                            </Badge>
                            <div className="mt-1 max-w-44 whitespace-normal text-xs text-muted-foreground empty:hidden">
                              {contractWarrantyText(row, t)}
                            </div>
                            <div className="mt-1.5 max-w-44 whitespace-normal">
                              {row.ownerName ? (
                                <PersonChip name={row.ownerName} size="xs" />
                              ) : (
                                <span className="text-xs text-muted-foreground">—</span>
                              )}
                            </div>
                          </td>
                          {canManageMaster && (
                            <td
                              data-contract-actions
                              className="whitespace-nowrap px-3 py-3 text-right align-top"
                              onClick={(event) => event.stopPropagation()}
                              onMouseEnter={() => setHoveredContractId(null)}
                              onMouseLeave={() => setHoveredContractId(row.id)}
                            >
                              <div className="row-actions-reveal inline-flex items-center gap-1">
                                <Button
                                  variant="ghost"
                                  size="icon"
                                  aria-label={t("common.edit")}
                                  title={t("common.edit")}
                                  onClick={() => navigate(detailUrl(row.id, true))}
                                >
                                  <Pencil />
                                </Button>
                                <Button
                                  variant="ghost"
                                  size="icon"
                                  aria-label={t("common.delete")}
                                  title={t("common.delete")}
                                  onClick={() => remove(row)}
                                  className="text-muted-foreground hover:bg-destructive/10 hover:text-destructive"
                                >
                                  <Trash2 />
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
              <div className="flex flex-col items-center justify-between gap-3 border-t p-3 sm:flex-row">
                <p className="text-sm text-muted-foreground">
                  {t("contracts.pagination.summary", {
                    from: (page - 1) * PAGE_SIZE + 1,
                    to: Math.min(page * PAGE_SIZE, total),
                    total,
                  })}
                </p>
                <div className="flex items-center gap-2">
                  <Button
                    variant="outline"
                    size="sm"
                    disabled={page <= 1 || loading}
                    onClick={() => setPage((current) => current - 1)}
                  >
                    {t("common.prev")}
                  </Button>
                  <span className="min-w-16 text-center text-sm tabular-nums">
                    {groupNumber(page)} / {groupNumber(pages)}
                  </span>
                  <Button
                    variant="outline"
                    size="sm"
                    disabled={page >= pages || loading}
                    onClick={() => setPage((current) => current + 1)}
                  >
                    {t("common.next")}
                  </Button>
                </div>
              </div>
            </div>
          )}
        </ListPanel>
      </div>

      {/* Create / edit dialog */}
      <Dialog
        open={dialogOpen}
        onOpenChange={(open) => {
          if (!open) closeCreate();
        }}
      >
        <DialogContent className="w-[95vw] max-w-xl max-h-[90vh] overflow-y-auto sm:w-full">
          <DialogHeader>
            <DialogTitle>
              {t(
                supplierCreate
                  ? "procurement.contractRegistry.createSupplier"
                  : "contracts.createModalTitle",
              )}
            </DialogTitle>
            <DialogDescription>{t("contracts.numberHint")}</DialogDescription>
          </DialogHeader>

          <div className="space-y-3">
            {formError && (
              <p ref={formErrorRef} tabIndex={-1} role="alert" className="text-sm text-destructive">
                {formError}
              </p>
            )}
            <ContinuationFields context={continuation} />
            {referenceError && (
              <div
                role="alert"
                className="rounded-md border border-warning/40 bg-warning-soft px-3 py-2 text-sm text-warning-strong"
              >
                {referenceError}
                <Button
                  variant="outline"
                  className="ml-2"
                  onClick={() => setReferenceRevision((value) => value + 1)}
                >
                  {t("common.retry")}
                </Button>
              </div>
            )}
            <div className="grid gap-3 sm:grid-cols-2">
              <div className="space-y-1.5">
                <Label htmlFor="c-number" className="text-xs">
                  {t("contracts.field.number")}
                </Label>
                <Input
                  id="c-number"
                  value={form.contractNumber}
                  onChange={(e) => setForm({ ...form, contractNumber: e.target.value })}
                  className="h-9 font-mono"
                  maxLength={40}
                  placeholder="HD-YYYY-NNNN"
                />
              </div>
              <div className="space-y-1.5">
                <span className="text-xs">{t("contracts.field.status")}</span>
                <div className="flex h-9 items-center">
                  <Badge variant="outline">{t("contracts.status.Draft")}</Badge>
                </div>
              </div>
            </div>

            <div className="space-y-1.5">
              <Label htmlFor="c-customer-form" className="text-xs">
                {t("contracts.field.customer")} *
              </Label>
              {supplierCreate ? (
                <Input
                  id="c-customer-form"
                  value={
                    projects.find((project) => project.id === form.operationalProjectId)
                      ?.customerName ?? ""
                  }
                  readOnly
                />
              ) : (
                <SearchableSelect
                  disabled={!!continuation.source}
                  value={form.customerId != null ? String(form.customerId) : ""}
                  onChange={(v) => {
                    const customerId = Number(v);
                    const customer = customers.find((item) => item.id === customerId);
                    setForm({
                      ...form,
                      customerId,
                      operationalProjectId: projects.some(
                        (project) =>
                          project.id === form.operationalProjectId &&
                          project.customerId === customerId,
                      )
                        ? form.operationalProjectId
                        : null,
                      ownerUserId: customer?.ownerUserId ?? null,
                      ownerName: customer?.ownerName ?? "",
                    });
                  }}
                  options={customerChoices}
                  searchPlaceholder={t("customers.picker.search")}
                  id="c-customer-form"
                  placeholder={t("customers.picker.select")}
                />
              )}
            </div>

            <div className="space-y-1.5">
              <Label htmlFor="c-project-form" className="text-xs">
                {t("contracts.field.operationalProject")} *
              </Label>
              <Select
                value={form.operationalProjectId == null ? "" : String(form.operationalProjectId)}
                onValueChange={(value) => setForm({ ...form, operationalProjectId: Number(value) })}
                disabled={!supplierCreate && form.customerId == null}
              >
                <SelectTrigger id="c-project-form" className="h-9">
                  <SelectValue placeholder={t("contracts.selectOperationalProject")} />
                </SelectTrigger>
                <SelectContent className="max-h-72">
                  {customerProjects.map((project) => (
                    <SelectItem key={project.id} value={String(project.id)}>
                      {project.code} · {project.name}
                    </SelectItem>
                  ))}
                  {/* Keep a prefilled project selectable rather than blank. */}
                  {outsideProjectId != null && (
                    <SelectItem value={String(outsideProjectId)}>
                      {outsideProjectLabel ?? t("contracts.quickProject.linkedProjectHidden")}
                    </SelectItem>
                  )}
                </SelectContent>
              </Select>
              {siteProject && siteProject.id === form.operationalProjectId && (
                <ProjectSiteDetails
                  site={siteProject}
                  projectHref={`/admin/operational-projects/${siteProject.id}`}
                  openInNewTab
                  className="mt-2 bg-muted/30 p-3"
                  compact
                  testId="contract-project-site"
                />
              )}
              {form.customerId != null &&
                customerProjects.length === 0 &&
                form.operationalProjectId == null && (
                  <p className="text-xs text-warning-strong">
                    {t("contracts.quickProject.noProjects")}
                  </p>
                )}
              {!supplierCreate &&
                canCreateOperationalProjects &&
                form.customerId != null &&
                (quickProjectName === null ? (
                  <Button
                    type="button"
                    variant="link"
                    size="sm"
                    className="h-auto px-0"
                    data-testid="contract-quick-project-open"
                    onClick={() => {
                      const customerName =
                        customers.find((customer) => customer.id === form.customerId)?.name ?? "";
                      setQuickProjectName(
                        customerName
                          ? `${t("contracts.quickProject.namePrefix")} ${customerName}`
                          : "",
                      );
                    }}
                  >
                    <Plus className="mr-1 h-3.5 w-3.5" />
                    {t("contracts.quickProject.action")}
                  </Button>
                ) : (
                  <div className="flex flex-col gap-2 rounded-md border bg-muted/30 p-2 sm:flex-row sm:items-center">
                    <Input
                      aria-label={t("contracts.quickProject.nameLabel")}
                      data-testid="contract-quick-project-name"
                      value={quickProjectName}
                      maxLength={300}
                      onChange={(event) => setQuickProjectName(event.target.value)}
                      placeholder={t("contracts.quickProject.nameLabel")}
                      className="h-9"
                    />
                    <SearchableSelect
                      value={quickManagerId ? String(quickManagerId) : ""}
                      onChange={(value) => setQuickManagerId(Number(value))}
                      ariaLabel={t("operationalProjects.field.manager")}
                      placeholder={t("operationalProjects.field.manager")}
                      options={managerOptions}
                    />
                    <div className="flex shrink-0 gap-2">
                      <Button
                        type="button"
                        size="sm"
                        data-testid="contract-quick-project-create"
                        onClick={() => void createProjectInline()}
                        disabled={creatingProject}
                      >
                        {t("contracts.quickProject.create")}
                      </Button>
                      <Button
                        type="button"
                        size="sm"
                        variant="ghost"
                        onClick={() => setQuickProjectName(null)}
                        disabled={creatingProject}
                      >
                        {t("common.cancel")}
                      </Button>
                    </div>
                  </div>
                ))}
            </div>

            <div className="grid gap-3 sm:grid-cols-2">
              {fixedDirection === null && !supplierCreate ? (
                <div className="space-y-1.5">
                  <Label htmlFor="c-direction-form" className="text-xs">
                    {t("contracts.field.direction")} *
                  </Label>
                  <Select
                    value={form.direction}
                    onValueChange={(value) => {
                      const direction = value as ContractDirection;
                      const nextType = classification?.allowedTypes[direction]?.[0];
                      if (!nextType) return;
                      setForm({ ...form, direction, type: nextType, vendorId: null });
                    }}
                  >
                    <SelectTrigger id="c-direction-form" className="h-9">
                      <SelectValue />
                    </SelectTrigger>
                    <SelectContent>
                      {(classification?.directions ?? []).map((direction) => (
                        <SelectItem key={direction} value={direction}>
                          {t(`contracts.direction.${direction}`)}
                        </SelectItem>
                      ))}
                    </SelectContent>
                  </Select>
                </div>
              ) : (
                <div className="space-y-1.5 rounded-md border bg-muted/30 px-3 py-2">
                  <span className="text-xs">{t("contracts.field.direction")}</span>
                  <p className="text-sm font-medium">
                    {t(`contracts.direction.${supplierCreate ? "Downstream" : fixedDirection}`)}
                  </p>
                  <p className="text-xs text-muted-foreground">
                    {t(
                      mode === "downstream"
                        ? "contracts.input.directionLockedHint"
                        : "contracts.primary.directionLockedHint",
                    )}
                  </p>
                </div>
              )}
              <div className="space-y-1.5">
                <Label htmlFor="c-type-form" className="text-xs">
                  {t("contracts.field.type")} *
                </Label>
                <Select
                  value={form.type}
                  onValueChange={(value) => setForm({ ...form, type: value as FormData["type"] })}
                >
                  <SelectTrigger id="c-type-form" className="h-9">
                    <SelectValue />
                  </SelectTrigger>
                  <SelectContent>
                    {(classification?.allowedTypes[form.direction] ?? []).map((type) => (
                      <SelectItem key={type} value={type}>
                        {t(`contracts.type.${type}`)}
                      </SelectItem>
                    ))}
                  </SelectContent>
                </Select>
              </div>
            </div>

            {form.direction === "Downstream" ? (
              <div className="space-y-1.5">
                <Label htmlFor="c-vendor-form" className="text-xs">
                  {t("contracts.field.vendor")} *
                </Label>
                <Select
                  value={form.vendorId == null ? "" : String(form.vendorId)}
                  onValueChange={(value) => setForm({ ...form, vendorId: Number(value) })}
                >
                  <SelectTrigger id="c-vendor-form" className="h-9">
                    <SelectValue placeholder={t("contracts.selectVendor")} />
                  </SelectTrigger>
                  <SelectContent className="max-h-72">
                    {(classification?.vendors ?? [])
                      .filter((vendor) =>
                        form.type === "Supply"
                          ? vendor.vendorType !== "SubContractor"
                          : vendor.vendorType !== "Supplier",
                      )
                      .map((vendor) => (
                        <SelectItem
                          key={vendor.id}
                          value={String(vendor.id)}
                          disabled={!vendor.isApproved}
                        >
                          {vendor.vendorCode} · {vendor.companyName}
                          {!vendor.isApproved && ` · ${t("proc.vendors.notApproved")}`}
                        </SelectItem>
                      ))}
                  </SelectContent>
                </Select>
              </div>
            ) : null}

            {form.direction === "Upstream" && (
              <div className="space-y-1.5 rounded-md border bg-muted/30 px-3 py-2.5 text-sm">
                <span>{t("contracts.field.sourceQuote")}</span>
                <p>
                  {form.quoteId == null
                    ? t("contracts.validation.quoteOptional")
                    : (fromQuoteCode ?? "—")}
                </p>
                {form.quoteId == null && (
                  <Link
                    to="/admin/quotes"
                    className="text-primary underline"
                    onClick={() => setDialogOpen(false)}
                  >
                    {t("contracts.action.openQuotes")}
                  </Link>
                )}
              </div>
            )}

            {!supplierCreate && (
              <div className="space-y-1.5 rounded-md border bg-muted/30 px-3 py-2.5">
                <span className="text-xs">{t("contracts.field.owner")}</span>
                {form.customerId != null &&
                !customers.find((item) => item.id === form.customerId)?.ownerUserId ? (
                  <SearchableSelect
                    value={form.ownerUserId ? String(form.ownerUserId) : ""}
                    onChange={(value) =>
                      setForm((current) => ({ ...current, ownerUserId: Number(value) }))
                    }
                    ariaLabel={t("contracts.field.owner")}
                    placeholder={t("people.select")}
                    options={ownerOptions}
                  />
                ) : (
                  <>
                    <p className="text-sm font-medium">{form.ownerName || "—"}</p>
                    <p className="text-xs text-muted-foreground">
                      {t("contracts.ownerInheritedHint")}
                    </p>
                  </>
                )}
              </div>
            )}

            <div className="grid gap-3 sm:grid-cols-3">
              <div className="space-y-1.5">
                <Label htmlFor="c-signed" className="text-xs">
                  {t("contracts.field.signedDate")}
                </Label>
                <Input
                  id="c-signed"
                  type="date"
                  min={DATE_MIN}
                  max={DATE_MAX}
                  value={form.signedDate}
                  onChange={(e) => setForm({ ...form, signedDate: e.target.value })}
                  className="h-9"
                />
              </div>
              <div className="space-y-1.5">
                <Label htmlFor="c-start" className="text-xs">
                  {t("contracts.field.startDate")}
                </Label>
                <Input
                  id="c-start"
                  type="date"
                  min={DATE_MIN}
                  max={DATE_MAX}
                  value={form.startDate}
                  onChange={(e) => setForm({ ...form, startDate: e.target.value })}
                  className="h-9"
                />
              </div>
              <div className="space-y-1.5">
                <Label htmlFor="c-end" className="text-xs">
                  {t("contracts.field.endDate")}
                </Label>
                <Input
                  id="c-end"
                  type="date"
                  min={DATE_MIN}
                  max={DATE_MAX}
                  value={form.endDate}
                  onChange={(e) => setForm({ ...form, endDate: e.target.value })}
                  className="h-9"
                />
              </div>
            </div>

            <div className="space-y-1.5">
              <Label htmlFor="c-value" className="text-xs">
                {t("contracts.field.value")} *
              </Label>
              <MoneyInput
                id="c-value"
                value={form.value}
                onChange={(next) => setForm({ ...form, value: next })}
                className="h-9"
              />
              <p className="text-xs text-muted-foreground">{formatVndWithSymbol(form.value)}</p>
            </div>

            {form.direction === "Upstream" && (
              <WarrantyMonthsField
                id="c-warranty"
                value={form.warrantyMonths}
                onChange={(warrantyMonths) => setForm({ ...form, warrantyMonths })}
                className="h-9"
              />
            )}

            <div className="space-y-1.5">
              <Label htmlFor="c-scope" className="text-xs">
                {t("contracts.field.scope")}
              </Label>
              <Textarea
                id="c-scope"
                rows={3}
                value={form.scopeOfWork}
                onChange={(e) => setForm({ ...form, scopeOfWork: e.target.value })}
              />
            </div>

            <div className="space-y-1.5">
              <Label htmlFor="c-note" className="text-xs">
                {t("contracts.field.note")}
              </Label>
              <Textarea
                id="c-note"
                rows={2}
                value={form.note}
                onChange={(e) => setForm({ ...form, note: e.target.value })}
              />
            </div>

            {/* Payment schedule (NIH-103) */}
            <div className="space-y-2 rounded-md border p-3">
              <div className="flex flex-wrap items-center justify-between gap-2">
                <h4 className="text-sm font-semibold">{t("contracts.milestonesTitle")}</h4>
                <div className="flex flex-wrap gap-2">
                  <Button
                    type="button"
                    size="sm"
                    variant="outline"
                    onClick={applyPreset30_30_30_10}
                  >
                    {t("contracts.milestonePreset")}
                  </Button>
                  <Button type="button" size="sm" variant="outline" onClick={addMilestone}>
                    <Plus className="mr-1 h-3.5 w-3.5" /> {t("contracts.addMilestone")}
                  </Button>
                </div>
              </div>
              {form.milestones.length === 0 ? (
                <p className="rounded border border-dashed p-3 text-center text-xs text-muted-foreground">
                  {t("contracts.milestonesEmpty")}
                </p>
              ) : (
                <>
                  {form.milestones.map((m, idx) => {
                    const amount =
                      Math.round(((form.value * (m.percentValue || 0)) / 100) * 100) / 100;
                    return (
                      <div
                        key={idx}
                        className="space-y-2 rounded border bg-card/50 p-2"
                        data-testid={`c-milestone-${idx}`}
                      >
                        <div className="flex items-center justify-between gap-2">
                          <span className="text-xs font-semibold text-muted-foreground">
                            #{groupNumber(idx + 1)}
                          </span>
                          <div className="inline-flex items-center gap-1">
                            <Button
                              type="button"
                              size="icon"
                              variant="ghost"
                              onClick={() => moveMilestone(idx, -1)}
                              disabled={idx === 0}
                              aria-label={t("workflow.moveUp")}
                              className="h-11 w-11 sm:h-7 sm:w-7"
                            >
                              <ArrowUp className="h-3.5 w-3.5" />
                            </Button>
                            <Button
                              type="button"
                              size="icon"
                              variant="ghost"
                              onClick={() => moveMilestone(idx, 1)}
                              disabled={idx === form.milestones.length - 1}
                              aria-label={t("workflow.moveDown")}
                              className="h-11 w-11 sm:h-7 sm:w-7"
                            >
                              <ArrowDown className="h-3.5 w-3.5" />
                            </Button>
                            <Button
                              type="button"
                              size="icon"
                              variant="ghost"
                              onClick={() => removeMilestone(idx)}
                              aria-label={t("common.delete")}
                              className="h-11 w-11 text-destructive hover:text-destructive sm:h-7 sm:w-7"
                            >
                              <Trash2 className="h-3.5 w-3.5" />
                            </Button>
                          </div>
                        </div>
                        <div className="grid gap-2 sm:grid-cols-2">
                          <div className="min-w-0 space-y-1">
                            <Label htmlFor={`c-milestone-name-${idx}`} className="text-xs">
                              {t("contracts.milestone.name")} *
                            </Label>
                            <Input
                              id={`c-milestone-name-${idx}`}
                              value={m.name}
                              onChange={(e) => patchMilestone(idx, { name: e.target.value })}
                              className="h-8"
                            />
                          </div>
                          <div className="min-w-0 space-y-1">
                            <Label htmlFor={`c-milestone-percent-${idx}`} className="text-xs">
                              {t("contracts.milestone.percent")} *
                            </Label>
                            <div className="flex items-center gap-2">
                              <Input
                                id={`c-milestone-percent-${idx}`}
                                type="number"
                                min={0}
                                max={100}
                                step="0.01"
                                value={m.percentValue}
                                onChange={(e) =>
                                  patchMilestone(idx, { percentValue: Number(e.target.value) || 0 })
                                }
                                className="h-8"
                              />
                              <span className="whitespace-nowrap text-xs text-muted-foreground">
                                ≈ {formatVndWithSymbol(amount)}
                              </span>
                            </div>
                          </div>
                          <div className="min-w-0 space-y-1">
                            <Label htmlFor={`c-milestone-due-${idx}`} className="text-xs">
                              {t("contracts.milestone.dueDate")}
                            </Label>
                            <Input
                              id={`c-milestone-due-${idx}`}
                              type="date"
                              value={m.dueDate}
                              onChange={(e) => patchMilestone(idx, { dueDate: e.target.value })}
                              className="h-8"
                            />
                          </div>
                          <div className="min-w-0 space-y-1">
                            <span className="text-xs">{t("contracts.milestone.status")}</span>
                            <div className="flex h-8 items-center">
                              <Badge variant="outline">
                                {t("contracts.milestoneStatus.Pending")}
                              </Badge>
                            </div>
                          </div>
                        </div>
                      </div>
                    );
                  })}
                  <div
                    className={`flex items-center justify-between rounded px-2 py-1 text-xs ${
                      milestoneSumOk
                        ? "bg-success-soft text-success-strong"
                        : "bg-destructive/10 text-destructive"
                    }`}
                  >
                    <span>{t("contracts.milestonesSum")}</span>
                    <span className="font-semibold">{milestoneSum.toFixed(2)}% / 100%</span>
                  </div>
                </>
              )}
            </div>
          </div>

          <DialogFooter className="flex-col-reverse gap-2 sm:flex-row">
            <Button variant="outline" onClick={closeCreate} disabled={saving}>
              {t("common.cancel")}
            </Button>
            <Button onClick={() => void submit()} disabled={saving}>
              {saving ? t("common.saving") : t("common.save")}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>
      <DeletionImpactDialog
        open={deletingContract != null}
        impact={deleteImpact}
        loading={deleteImpactLoading}
        deleting={deleteBusy}
        error={deleteError}
        onOpenChange={(open) => {
          if (!open && !deleteBusy) {
            setDeletingContract(null);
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

export default Contracts;
