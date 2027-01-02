import { ProcurementProjectOverview } from "./ProcurementProjectOverview";
import { procurementWorkQueues, purchasingTabHref, purchasingTabs } from "./procurementNavigation";
import { CostPlanPanel } from "./CostPlanPanel";
import { ProcurementIfcInbox } from "./ProcurementIfcInbox";
import { useUiError } from "@/hooks/useUiError";
import { getUiError } from "@/lib/apiError";
import {
  DialogKind,
  DecisionKind,
  UserOption,
  BoqLineDraft,
  RequestLineDraft,
  ReceiptLineDraft,
  IssueLineDraft,
  procurementTabs,
  procurementTabGroups,
  procurementGroupPath,
  type ProcurementGroup,
  emptyBoqLine,
  emptyRequestLine,
  emptyReceiptLine,
  emptyIssueLine,
  localDateTime,
  statusClass,
} from "./components/procurementValues";
import {
  BoqPanel,
  RequestPanel,
  ContractLinesPanel,
  RatingsPanel,
} from "./components/ProcurementPanels";
import {
  BoqForm,
  RequestForm,
  ContractLineForm,
  ReceiptForm,
  IssueForm,
  RatingForm,
} from "./components/ProcurementForms";
import { collectLookupPages } from "@/lib/pagination";
import { FieldScope } from "@/components/ui/field-scope";
import { personOption, mergePeople, type PersonIdentity } from "@/lib/people";
import { SearchableSelect } from "@/components/ui/searchable-select";
import { useCallback, useEffect, useMemo, useRef, useState, type ReactNode } from "react";
import {
  Check,
  Download,
  Eye,
  PackageCheck,
  PackageMinus,
  Plus,
  RefreshCw,
  Search,
  Send,
  Trash2,
  X,
} from "lucide-react";
import { Link, Navigate, useNavigate, useSearchParams } from "react-router-dom";
import ProcurementContracts from "./ProcurementContracts";
import { LateRequestNote } from "@/components/admin/LateRequestNote";
import { ListPanel, PageHeader } from "@/components/admin/ListLayout";
import { InfoTip } from "@/components/ui/info-tip";
import { ProcurementProjectBar } from "./ProcurementProjectBar";
import AdminLayout from "@/components/layout/AdminLayout";
import { PageEmpty, PageError, PageLoading } from "@/components/PageState";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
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
import { Tabs, TabsContent } from "@/components/ui/tabs";
import { ProcurementRegister, ProcurementTabList } from "./ProcurementRegister";
import { Textarea } from "@/components/ui/textarea";
import { usePermissions } from "@/hooks/usePermissions";
import { useToast } from "@/hooks/use-toast";
import { extractApiError } from "@/lib/apiError";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { createCsvFilename, downloadCsv } from "@/lib/exportCsv";
import { useI18n } from "@/lib/i18n";
import {
  adminApi,
  type ContractResponse,
  type KpiUserOptionResponse,
  type MaterialRequestBoqContextResponse,
  type MaterialRequestListParams,
  type MaterialRequestResponse,
  type OperationalProjectListItemResponse,
  type ProcurementContractLineResponse,
  type ProcurementWorkspaceResponse,
  type ProjectBoqLineResponse,
  type ProjectBoqRevisionListItemResponse,
  type ProjectBoqRevisionListParams,
  type ProjectBoqRevisionListResponse,
  type ProjectBoqRevisionResponse,
  type ResourceApprovalHistoryItem,
  type VendorRatingResponse,
  type WarehouseIssueResponse,
  type WarehouseReceiptResponse,
  type WarehouseStockItemResponse,
  type WarehouseTransactionListItemResponse,
  type WarehouseTransactionListParams,
} from "@/services/adminApi";
import { useAppSelector } from "@/store";
import MaterialRequestListToolbar from "./MaterialRequestListToolbar";
import MaterialAlertsWorkspace from "./MaterialAlertsWorkspace";
import WarehouseWorkspace from "./WarehouseWorkspace";
import ConstructionResourcesWorkspace from "./ConstructionResourcesWorkspace";
import {
  dateTimeLocalToIso,
  todayIsoDate,
  formatDate as formatDateInZone,
  numberFormatter,
  DATE_2DIGIT,
} from "@/lib/displaySettings";
import { getActiveCurrency } from "@/lib/numberFormat";

const ProcurementControlPage = ({ group = "control" }: { group?: ProcurementGroup }) => {
  const [params] = useSearchParams();
  const { has } = usePermissions();
  const requested = params.get("tab");
  if (
    group === "execution" &&
    (purchasingTabs(has).find((tab) => tab === requested) ?? purchasingTabs(has)[0]) === "rfqs"
  )
    return <Navigate replace to={purchasingTabHref("rfqs", params)} />;
  const projectId = Number(params.get("projectId"));
  if (Number.isSafeInteger(projectId) && projectId > 0)
    return <ProcurementWorkspace key={projectId} group={group} projectId={projectId} />;
  return (
    <AdminLayout>
      <ProcurementRegister group={group} />
    </AdminLayout>
  );
};

function ProcurementWorkspace({
  group,
  projectId,
}: {
  group: ProcurementGroup;
  projectId: number;
}) {
  const uiError = useUiError();
  const { t, lang } = useI18n();
  const { has } = usePermissions();
  const { toast } = useToast();
  const currentUser = useAppSelector((state) => state.auth.user);
  const canReadProjects = has(ADMIN_PERMS.operationalProjects);
  const canViewIfc = has(ADMIN_PERMS.procurementIfc);
  const canViewBoq = has(ADMIN_PERMS.procurement);
  const canViewResources = has(ADMIN_PERMS.procurementResources);
  const canManageBoq = has(ADMIN_PERMS.procurementManage);
  const canApproveBoq = has(ADMIN_PERMS.procurementApprove);
  const canViewRequests = has(ADMIN_PERMS.procurementMaterialRequests);
  const canManageRequests = has(ADMIN_PERMS.procurementMaterialRequestsManage);
  const canApproveRequests = has(ADMIN_PERMS.procurementMaterialRequestsApprove);
  const canViewContracts = has(ADMIN_PERMS.procurementContractLines);
  const canManageContracts = has(ADMIN_PERMS.procurementContractLinesManage);
  const canViewWarehouse = has(ADMIN_PERMS.procurementWarehouse);
  const canPostWarehouse = has(ADMIN_PERMS.procurementWarehousePost);
  const canViewAlerts = has(ADMIN_PERMS.procurementMaterialAlerts);
  const canManageAlerts = has(ADMIN_PERMS.procurementMaterialAlertsManage);
  const canViewRatings = has(ADMIN_PERMS.procurementRatings);
  const canManageRatings = has(ADMIN_PERMS.procurementRatingsManage);
  const canApproveRatings = has(ADMIN_PERMS.procurementRatingsApprove);
  const canReadContracts = has(ADMIN_PERMS.contracts);
  const canReadKpiUsers = has(ADMIN_PERMS.kpi);
  const [searchParams, setSearchParams] = useSearchParams();
  const navigate = useNavigate();
  const canViewPlan = has(ADMIN_PERMS.workPackages);
  const queueCount = [canViewResources, canViewAlerts, canViewIfc].filter(Boolean).length;
  const canViewOverview = canViewPlan || canViewBoq || canViewRequests || queueCount > 1;
  const permittedTabs = procurementTabs.filter(
    (tab) =>
      (tab === "overview" && canViewOverview) ||
      (tab === "resourceControl" && canViewBoq) ||
      (tab === "rfqs" && has(ADMIN_PERMS.procurementRfqs)) ||
      (tab === "ifc" && canViewIfc) ||
      (tab === "alerts" && canViewAlerts) ||
      (tab === "resources" && canViewResources) ||
      (tab === "boq" && canViewBoq) ||
      (tab === "requests" && canViewRequests) ||
      (tab === "contracts" && canViewContracts) ||
      (tab === "warehouse" && canViewWarehouse) ||
      (tab === "ratings" && canViewRatings),
  );
  const availableTabs =
    group === "execution"
      ? purchasingTabs(has)
      : (["overview", "resourceControl", "boq", "requests"] as const).filter((tab) =>
          permittedTabs.includes(tab),
        );
  const requestedTab = searchParams.get("tab");
  const queueTabs = Object.keys(procurementWorkQueues) as (keyof typeof procurementWorkQueues)[];
  const requestedQueue =
    group === "control" ? queueTabs.find((tab) => tab === requestedTab) : undefined;
  const standalone =
    requestedQueue ??
    (group === "control" && !availableTabs.length
      ? queueTabs.find((tab) => permittedTabs.includes(tab))
      : undefined);
  const activeTab =
    standalone ?? availableTabs.find((tab) => tab === requestedTab) ?? availableTabs[0] ?? "boq";
  const queueTitle =
    standalone === "resources"
      ? "construction.handoff.title"
      : standalone === "alerts"
        ? "procurement.tabs.alerts"
        : "procurement.ifc.title";
  // Older links and bookmarks name a tab that now lives on the other page.
  const otherGroup: ProcurementGroup = group === "control" ? "execution" : "control";
  const requestedElsewhere =
    requestedTab != null &&
    !availableTabs.some((tab) => tab === requestedTab) &&
    permittedTabs.some(
      (tab) => tab === requestedTab && procurementTabGroups[otherGroup].some((x) => x === tab),
    );
  const nothingHere =
    !standalone &&
    availableTabs.length === 0 &&
    permittedTabs.some((tab) => procurementTabGroups[otherGroup].some((x) => x === tab));

  const [projects, setProjects] = useState<OperationalProjectListItemResponse[]>([]);
  const workspaceLoadId = useRef(0);
  const warehouseLoadId = useRef(0);
  const boqLoadId = useRef(0);
  const requestLoadIdRef = useRef(0);
  const dialogTriggerRef = useRef<HTMLElement | null>(null);
  const [workspace, setWorkspace] = useState<ProcurementWorkspaceResponse | null>(null);
  const [users, setUsers] = useState<UserOption[]>([]);
  const [procurementUsers, setProcurementUsers] = useState<UserOption[]>([]);
  const [contracts, setContracts] = useState<ContractResponse[]>([]);
  const [contractsLookupAvailable, setContractsLookupAvailable] = useState(true);
  const [projectsLoading, setProjectsLoading] = useState(true);
  const [loadedTab, setLoadedTab] = useState<string | null>(null);
  const loading = loadedTab !== activeTab;
  const [error, setError] = useState<string | null>(null);
  const [dialog, setDialog] = useState<DialogKind>(null);
  const [formError, setFormError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const [decision, setDecision] = useState<{
    kind: DecisionKind;
    id: number;
    rowVersion: string;
    approved: boolean;
    history?: ResourceApprovalHistoryItem[];
  } | null>(null);
  const [decisionReason, setDecisionReason] = useState("");
  const [requestSearchInput, setRequestSearchInput] = useState("");
  const [requestSearch, setRequestSearch] = useState("");
  const [requestStatus, setRequestStatus] = useState("all");
  const [requestOwner, setRequestOwner] = useState("all");
  const [requestRequiredFrom, setRequestRequiredFrom] = useState("");
  const [requestRequiredTo, setRequestRequiredTo] = useState("");
  const [requestSortDirection, setRequestSortDirection] = useState<"asc" | "desc">("asc");
  const [requestPage, setRequestPage] = useState(1);
  const [requestTotal, setRequestTotal] = useState(0);
  const [requestRows, setRequestRows] = useState<MaterialRequestResponse[]>([]);
  const [requestBoqContext, setRequestBoqContext] =
    useState<MaterialRequestBoqContextResponse | null>(null);
  const [requestListLoading, setRequestListLoading] = useState(false);
  const [requestListError, setRequestListError] = useState<string | null>(null);
  const [requestExporting, setRequestExporting] = useState(false);
  const [warehouseSearchInput, setWarehouseSearchInput] = useState("");
  const [warehouseSearch, setWarehouseSearch] = useState("");
  const [warehouseType, setWarehouseType] = useState("all");
  const [warehouseStatus, setWarehouseStatus] = useState("all");
  const [warehouseResponsibleUser, setWarehouseResponsibleUser] = useState("all");
  const [warehouseOccurredFrom, setWarehouseOccurredFrom] = useState("");
  const [warehouseOccurredTo, setWarehouseOccurredTo] = useState("");
  const [warehouseSortDirection, setWarehouseSortDirection] = useState<"asc" | "desc">("desc");
  const [warehousePage, setWarehousePage] = useState(1);
  const [warehouseTotal, setWarehouseTotal] = useState(0);
  const [warehouseRows, setWarehouseRows] = useState<WarehouseTransactionListItemResponse[]>([]);
  const [warehouseStock, setWarehouseStock] = useState<WarehouseStockItemResponse[]>([]);
  const [warehouseLoading, setWarehouseLoading] = useState(false);
  const [warehouseError, setWarehouseError] = useState<string | null>(null);
  const [warehouseExporting, setWarehouseExporting] = useState(false);
  const [refreshToken, setRefreshToken] = useState(0);

  const boqCurrency = getActiveCurrency();
  const [boqUpstreamContractId, setBoqUpstreamContractId] = useState(0);
  const [boqLines, setBoqLines] = useState<BoqLineDraft[]>([emptyBoqLine()]);
  const [boqList, setBoqList] = useState<ProjectBoqRevisionListResponse>({
    total: 0,
    page: 1,
    pageSize: 10,
    items: [],
  });
  const [boqSearch, setBoqSearch] = useState("");
  const [boqDebouncedSearch, setBoqDebouncedSearch] = useState("");
  const [boqStatus, setBoqStatus] = useState("all");
  const [boqSortBy, setBoqSortBy] = useState<ProjectBoqRevisionListParams["sortBy"]>("revision");
  const [boqFiltersOpen, setBoqFiltersOpen] = useState(false);
  const [requestFiltersOpen, setRequestFiltersOpen] = useState(false);
  const [boqSortDirection, setBoqSortDirection] =
    useState<ProjectBoqRevisionListParams["sortDirection"]>("desc");
  const [boqPage, setBoqPage] = useState(1);
  const [boqListLoading, setBoqListLoading] = useState(false);
  const [boqListError, setBoqListError] = useState<string | null>(null);
  const [requestForm, setRequestForm] = useState({
    responsibleSiteUserId: 0,
    assignedProcurementUserId: 0,
    requiredAt: localDateTime(1),
    note: "",
  });
  const [requestLines, setRequestLines] = useState<RequestLineDraft[]>([emptyRequestLine()]);
  const [contractForm, setContractForm] = useState({
    contractId: 0,
    projectBoqLineId: 0,
    procurementOwnerUserId: 0,
    quantity: 1,
    negotiatedUnitPrice: 0,
  });
  const [receiptAt, setReceiptAt] = useState(localDateTime());
  const [receiptLines, setReceiptLines] = useState<ReceiptLineDraft[]>([emptyReceiptLine()]);
  const [issueForm, setIssueForm] = useState({
    issuedAt: localDateTime(),
    responsibleSiteUserId: 0,
    workItemCode: "",
  });
  const [issueLines, setIssueLines] = useState<IssueLineDraft[]>([emptyIssueLine()]);
  const [ratingForm, setRatingForm] = useState({
    contractId: 0,
    qualityScore: 80,
    scheduleScore: 80,
    costScore: 80,
    hseScore: 80,
    comments: "",
  });

  const number = useMemo(() => numberFormatter({ maximumFractionDigits: 2 }), [lang]);
  const money = useMemo(() => numberFormatter({ maximumFractionDigits: 0 }), [lang]);

  useEffect(() => {
    if (!canReadProjects) {
      setProjectsLoading(false);
      return;
    }
    let cancelled = false;
    setProjectsLoading(true);
    const loadProjects = async () =>
      (await adminApi.listOperationalProjects({ projectId, page: 1, pageSize: 1 })).data.items;
    loadProjects()
      .then((items) => {
        if (!cancelled) setProjects(items);
      })
      .catch((reason) => {
        if (!cancelled) setError(uiError(reason));
      })
      .finally(() => {
        if (!cancelled) setProjectsLoading(false);
      });
    return () => {
      cancelled = true;
    };
  }, [canReadProjects, projectId, uiError]);

  useEffect(() => {
    const timeout = window.setTimeout(() => {
      setRequestSearch(requestSearchInput.trim());
      setRequestPage(1);
    }, 300);
    return () => window.clearTimeout(timeout);
  }, [requestSearchInput]);

  useEffect(() => {
    const timeout = window.setTimeout(() => {
      setWarehouseSearch(warehouseSearchInput.trim());
      setWarehousePage(1);
    }, 300);
    return () => window.clearTimeout(timeout);
  }, [warehouseSearchInput]);

  useEffect(() => {
    const timer = window.setTimeout(() => {
      setBoqDebouncedSearch(boqSearch.trim());
      setBoqPage(1);
    }, 300);
    return () => window.clearTimeout(timer);
  }, [boqSearch]);

  const loadWorkspace = useCallback(async () => {
    if (!projectId) return;
    const loadId = ++workspaceLoadId.current;
    const needsPeople = ["alerts", "requests", "contracts", "warehouse"].includes(activeTab);
    const needsContracts =
      activeTab === "contracts" ||
      (activeTab === "boq" && canManageBoq) ||
      (activeTab === "ratings" && canManageRatings);
    setLoadedTab(null);
    setError(null);
    try {
      const [workspaceResult, teamResult, kpiUsersResult, contractsResult, buyersResult] =
        await Promise.all([
          canViewBoq && group === "execution"
            ? adminApi.getProcurementWorkspace(projectId)
            : Promise.resolve({
                data: {
                  boqRevisions: [],
                  materialRequests: [],
                  contractLines: [],
                  receipts: [],
                  issues: [],
                  vendorRatings: [],
                } as ProcurementWorkspaceResponse,
              }),
          needsPeople && canReadProjects
            ? adminApi.getOperationalProjectTeam(projectId).catch(() => ({ data: null }))
            : Promise.resolve({ data: null }),
          needsPeople && canReadKpiUsers
            ? adminApi.listKpiEligibleUsers().catch(() => ({ data: [] as KpiUserOptionResponse[] }))
            : Promise.resolve({ data: [] as KpiUserOptionResponse[] }),
          needsContracts && canReadContracts
            ? collectLookupPages((page) =>
                adminApi.listContracts({ pageSize: 200, operationalProjectId: projectId, page }),
              ).catch(() => null)
            : Promise.resolve(null),
          activeTab === "requests" && canManageRequests
            ? adminApi.listProcurementBuyers(projectId).catch(() => ({ data: [] }))
            : Promise.resolve({ data: [] }),
        ]);
      if (loadId !== workspaceLoadId.current) return;
      setWorkspace(workspaceResult.data);
      const activeMembers = (teamResult.data?.members ?? []).filter((member) => member.isActive);
      const teamUsers: UserOption[] = activeMembers.map((member) => ({
        ...member,
        userId: member.userId,
        userName: member.userName,
      }));
      const fallbackUsers = kpiUsersResult.data.map((user) => ({
        ...user,
        userId: user.userId,
        userName: user.userName,
      }));
      const merged = [...teamUsers, ...fallbackUsers];
      if (currentUser) merged.push({ userId: currentUser.userId, userName: currentUser.fullName });
      setUsers(mergePeople(merged));
      setProcurementUsers(mergePeople(buyersResult.data));
      setContractsLookupAvailable(contractsResult != null);
      setContracts(
        (contractsResult?.data.items ?? []).filter(
          (contract) => contract.operationalProjectId === projectId,
        ),
      );
    } catch (reason) {
      if (loadId !== workspaceLoadId.current) return;
      setWorkspace(null);
      setError(uiError(reason));
    } finally {
      if (loadId === workspaceLoadId.current) setLoadedTab(activeTab);
    }
  }, [
    activeTab,
    group,
    canManageBoq,
    canManageRatings,
    canManageRequests,
    canReadContracts,
    canReadKpiUsers,
    canReadProjects,
    canViewBoq,
    currentUser,
    projectId,
    uiError,
  ]);

  const requestParams = useCallback(
    (page = requestPage, pageSize = 20): MaterialRequestListParams => ({
      page,
      pageSize,
      sortBy: "requiredAt",
      sortDirection: requestSortDirection,
      ...(requestSearch ? { search: requestSearch } : {}),
      ...(requestStatus !== "all" ? { status: requestStatus } : {}),
      ...(requestOwner !== "all" ? { assignedProcurementUserId: Number(requestOwner) } : {}),
      ...(requestRequiredFrom ? { requiredFrom: requestRequiredFrom } : {}),
      ...(requestRequiredTo ? { requiredTo: requestRequiredTo } : {}),
    }),
    [
      requestOwner,
      requestPage,
      requestRequiredFrom,
      requestRequiredTo,
      requestSearch,
      requestSortDirection,
      requestStatus,
    ],
  );

  const loadMaterialRequests = useCallback(async () => {
    if (activeTab !== "requests" || !projectId || !canViewRequests) return;
    const requestLoadId = ++requestLoadIdRef.current;
    setRequestListLoading(true);
    setRequestListError(null);
    try {
      const { data } = await adminApi.listMaterialRequests(projectId, requestParams());
      if (requestLoadIdRef.current !== requestLoadId) return;
      setRequestTotal(data.total);
      setRequestRows(data.items);
      setRequestBoqContext(data.currentApprovedBoq ?? null);
    } catch (reason) {
      if (requestLoadIdRef.current !== requestLoadId) return;
      setRequestListError(uiError(reason));
    } finally {
      if (requestLoadIdRef.current === requestLoadId) setRequestListLoading(false);
    }
  }, [activeTab, canViewRequests, projectId, requestParams, uiError]);

  useEffect(() => {
    void loadMaterialRequests();
  }, [loadMaterialRequests, refreshToken]);

  const warehouseParams = useCallback(
    (page = warehousePage, pageSize = 20): WarehouseTransactionListParams => ({
      page,
      pageSize,
      sortBy: "occurredAt",
      sortDirection: warehouseSortDirection,
      ...(warehouseSearch ? { search: warehouseSearch } : {}),
      ...(warehouseType !== "all" ? { type: warehouseType as "receipt" | "issue" } : {}),
      ...(warehouseStatus !== "all" ? { status: warehouseStatus } : {}),
      ...(warehouseResponsibleUser !== "all"
        ? { responsibleUserId: Number(warehouseResponsibleUser) }
        : {}),
      ...(warehouseOccurredFrom ? { occurredFrom: warehouseOccurredFrom } : {}),
      ...(warehouseOccurredTo ? { occurredTo: warehouseOccurredTo } : {}),
    }),
    [
      warehouseOccurredFrom,
      warehouseOccurredTo,
      warehousePage,
      warehouseResponsibleUser,
      warehouseSearch,
      warehouseSortDirection,
      warehouseStatus,
      warehouseType,
    ],
  );

  const loadWarehouseTransactions = useCallback(async () => {
    if (activeTab !== "warehouse" || !projectId || !canViewWarehouse) return;
    const loadId = ++warehouseLoadId.current;
    setWarehouseLoading(true);
    setWarehouseError(null);
    try {
      const { data } = await adminApi.listWarehouseTransactions(projectId, warehouseParams());
      if (warehouseLoadId.current !== loadId) return;
      setWarehouseTotal(data.total);
      setWarehouseRows(data.items);
      setWarehouseStock(data.stock);
    } catch (reason) {
      if (warehouseLoadId.current === loadId) setWarehouseError(uiError(reason));
    } finally {
      if (warehouseLoadId.current === loadId) setWarehouseLoading(false);
    }
  }, [activeTab, canViewWarehouse, projectId, uiError, warehouseParams]);

  useEffect(() => {
    void loadWarehouseTransactions();
  }, [loadWarehouseTransactions, refreshToken]);

  const refreshData = () => {
    setLoadedTab(null);
    setRefreshToken((value) => value + 1);
  };

  const exportWarehouseTransactions = async () => {
    if (!projectId) return;
    setWarehouseExporting(true);
    try {
      const first = (await adminApi.listWarehouseTransactions(projectId, warehouseParams(1, 100)))
        .data;
      const rows = [...first.items];
      for (let page = 2; page <= Math.ceil(first.total / first.pageSize); page += 1) {
        rows.push(
          ...(await adminApi.listWarehouseTransactions(projectId, warehouseParams(page, 100))).data
            .items,
        );
      }
      downloadCsv({
        filename: createCsvFilename(`warehouse-transactions-project-${projectId}`),
        rows,
        columns: [
          {
            header: t("procurement.warehouse.type"),
            value: (row) => t(`procurement.warehouse.${row.type.toLowerCase()}`),
          },
          { header: t("procurement.field.code"), value: "code" },
          {
            header: t("procurement.field.status"),
            value: (row) => t(`procurement.status.${row.status}`),
          },
          {
            header: t("procurement.warehouse.occurredAt"),
            value: (row) => formatDate(row.occurredAt),
          },
          {
            header: t("procurement.warehouse.responsibleUser"),
            value: (row) => row.responsibleUserName ?? row.actorName ?? `#${row.actorUserId}`,
          },
          { header: t("procurement.field.lines"), value: (row) => row.itemCodes.join(" | ") },
          { header: t("procurement.field.quantity"), value: "totalQuantity" },
        ],
      });
    } catch (reason) {
      toast({ variant: "destructive", title: uiError(reason) || t("common.error") });
    } finally {
      setWarehouseExporting(false);
    }
  };

  const exportMaterialRequests = async () => {
    if (!projectId) return;
    setRequestExporting(true);
    try {
      const first = (await adminApi.listMaterialRequests(projectId, requestParams(1, 100))).data;
      const rows = [...first.items];
      for (let page = 2; page <= Math.ceil(first.total / first.pageSize); page += 1) {
        rows.push(
          ...(await adminApi.listMaterialRequests(projectId, requestParams(page, 100))).data.items,
        );
      }
      downloadCsv({
        filename: createCsvFilename(`material-requests-project-${projectId}`),
        rows,
        columns: [
          { header: t("procurement.field.code"), value: "code" },
          {
            header: t("procurement.field.status"),
            value: (row) => t(`procurement.status.${row.status}`),
          },
          {
            header: t("procurement.field.requester"),
            value: (row) => row.siteRequesterName ?? `#${row.siteRequesterUserId}`,
          },
          {
            header: t("procurement.field.responsibleSite"),
            value: (row) => row.responsibleSiteUserName ?? `#${row.responsibleSiteUserId}`,
          },
          {
            header: t("procurement.field.procurementOwner"),
            value: (row) => row.assignedProcurementUserName ?? `#${row.assignedProcurementUserId}`,
          },
          { header: t("procurement.field.requiredAt"), value: (row) => formatDate(row.requiredAt) },
          {
            header: t("procurement.field.lines"),
            value: (row) =>
              row.lines.map((line) => `${line.itemCode}: ${line.requestedQuantity}`).join(" | "),
          },
        ],
      });
    } catch (reason) {
      toast({ variant: "destructive", title: uiError(reason) || t("common.error") });
    } finally {
      setRequestExporting(false);
    }
  };

  useEffect(() => {
    void loadWorkspace();
  }, [loadWorkspace, refreshToken]);

  const boqListParams = useMemo<ProjectBoqRevisionListParams>(
    () => ({
      search: boqDebouncedSearch || undefined,
      status: boqStatus === "all" ? undefined : boqStatus,
      sortBy: boqSortBy,
      sortDirection: boqSortDirection,
      page: boqPage,
      pageSize: boqList.pageSize,
    }),
    [boqDebouncedSearch, boqList.pageSize, boqPage, boqSortBy, boqSortDirection, boqStatus],
  );

  const loadBoqList = useCallback(async () => {
    if (activeTab !== "boq") return;
    const loadId = ++boqLoadId.current;
    if (!projectId || !canViewBoq) {
      setBoqList((current) => ({ ...current, total: 0, page: 1, items: [] }));
      return;
    }
    setBoqListLoading(true);
    setBoqListError(null);
    try {
      const response = await adminApi.listProjectBoqRevisions(projectId, boqListParams);
      if (loadId === boqLoadId.current) setBoqList(response.data);
    } catch (reason) {
      if (loadId === boqLoadId.current) setBoqListError(uiError(reason));
    } finally {
      if (loadId === boqLoadId.current) setBoqListLoading(false);
    }
  }, [activeTab, boqListParams, canViewBoq, projectId, uiError]);

  useEffect(() => {
    void loadBoqList();
  }, [loadBoqList, refreshToken]);

  useEffect(() => {
    setBoqPage(1);
  }, [projectId]);

  const approvedBoq = useMemo(
    () =>
      workspace?.boqRevisions.find((revision) => revision.isFinal) ??
      workspace?.boqRevisions.find((revision) => revision.status === "Approved"),
    [workspace],
  );
  const approvedBoqLines = approvedBoq?.lines ?? [];
  const requestBoqLines = requestBoqContext?.lines ?? [];
  const receivableLines = useMemo(
    () =>
      (workspace?.materialRequests ?? [])
        .filter((request) => ["Approved", "PartiallyFulfilled"].includes(request.status))
        .flatMap((request) => request.lines.map((line) => ({ ...line, requestCode: request.code })))
        .filter((line) => line.requestedQuantity - line.receivedQuantity > 0),
    [workspace],
  );
  const ratingContracts = contracts.filter((contract) => contract.vendorId != null);
  const signedUpstreamContracts = contracts.filter(
    (contract) =>
      contract.direction === "Upstream" &&
      contract.signedDate &&
      !["Draft", "Cancelled"].includes(contract.status),
  );

  const status = (value: string) => (
    <Badge variant="outline" className={statusClass[value] ?? ""}>
      {t(`procurement.status.${value}`)}
    </Badge>
  );
  const formatDate = (value?: string | null) =>
    value ? formatDateInZone(value, lang, DATE_2DIGIT) : "—";

  const openDialog = (kind: Exclude<DialogKind, null>) => {
    dialogTriggerRef.current =
      document.activeElement instanceof HTMLElement ? document.activeElement : null;
    setFormError(null);
    if (kind === "boq") {
      setBoqUpstreamContractId(0);
      setBoqLines([emptyBoqLine()]);
    }
    if (kind === "request") {
      setRequestForm({
        responsibleSiteUserId: 0,
        assignedProcurementUserId: 0,
        requiredAt: localDateTime(1),
        note: "",
      });
      setRequestLines([emptyRequestLine()]);
    }
    if (kind === "contract")
      setContractForm({
        contractId: 0,
        projectBoqLineId: 0,
        procurementOwnerUserId: 0,
        quantity: 1,
        negotiatedUnitPrice: 0,
      });
    if (kind === "receipt") {
      setReceiptAt(localDateTime());
      setReceiptLines([emptyReceiptLine()]);
    }
    if (kind === "issue") {
      setIssueForm({ issuedAt: localDateTime(), responsibleSiteUserId: 0, workItemCode: "" });
      setIssueLines([emptyIssueLine()]);
    }
    if (kind === "rating")
      setRatingForm({
        contractId: 0,
        qualityScore: 80,
        scheduleScore: 80,
        costScore: 80,
        hseScore: 80,
        comments: "",
      });
    setDialog(kind);
  };

  const runMutation = async (
    operation: () => Promise<unknown>,
    successKey: string,
    close = true,
  ) => {
    setBusy(true);
    setFormError(null);
    try {
      await operation();
      if (close) setDialog(null);
      setDecision(null);
      setDecisionReason("");
      toast({ title: t(successKey) });
      refreshData();
    } catch (reason) {
      const message = uiError(reason);
      setFormError(message);
      toast({ title: t("common.error"), description: message, variant: "destructive" });
    } finally {
      setBusy(false);
    }
  };

  const createBoq = () => {
    const normalizedCodes = boqLines.map((line) => line.itemCode.trim().toUpperCase());
    if (normalizedCodes.length !== new Set(normalizedCodes).size) {
      setFormError(t("procurement.validation.duplicateItemCode"));
      return;
    }
    const valid =
      /^[A-Z]{3}$/.test(boqCurrency) &&
      boqUpstreamContractId > 0 &&
      boqLines.length > 0 &&
      boqLines.every(
        (line) =>
          /^[A-Za-z0-9][A-Za-z0-9._/-]*$/.test(line.itemCode.trim()) &&
          line.description.trim() &&
          line.unit.trim() &&
          line.approvedQuantity >= 0 &&
          line.budgetUnitPrice >= 0,
      );
    if (!valid) {
      setFormError(t("procurement.validation.boq"));
      return;
    }
    void runMutation(
      () =>
        adminApi.createProjectBoqRevision(projectId, {
          upstreamContractId: boqUpstreamContractId,
          currency: boqCurrency,
          lines: boqLines.map((line) => ({
            ...line,
            itemCode: line.itemCode.trim(),
            description: line.description.trim(),
            unit: line.unit.trim(),
          })),
        }),
      "procurement.success.boqCreated",
    );
  };

  const createRequest = () => {
    const requiredAt = dateTimeLocalToIso(requestForm.requiredAt);
    const valid =
      requestForm.responsibleSiteUserId > 0 &&
      requestForm.assignedProcurementUserId > 0 &&
      requiredAt &&
      requestForm.requiredAt.slice(0, 10) >= todayIsoDate() &&
      requestLines.length > 0 &&
      requestLines.every((line) => line.projectBoqLineId > 0 && line.requestedQuantity > 0);
    if (!valid) {
      setFormError(t("procurement.validation.request"));
      return;
    }
    const ids = requestLines.map((line) => line.projectBoqLineId);
    if (ids.length !== new Set(ids).size) {
      setFormError(t("procurement.validation.requestLines"));
      return;
    }
    if (
      requestLines.some(
        (line) => !requestBoqLines.some((item) => item.id === line.projectBoqLineId),
      )
    ) {
      setFormError(t("procurement.validation.requestLine"));
      return;
    }
    void runMutation(
      () =>
        adminApi.createMaterialRequest(projectId, {
          ...requestForm,
          requiredAt,
          note: requestForm.note.trim() || null,
          lines: requestLines,
        }),
      "procurement.success.requestCreated",
    );
  };

  const createContractLine = () => {
    if (
      contractForm.contractId < 1 ||
      contractForm.projectBoqLineId < 1 ||
      contractForm.procurementOwnerUserId < 1 ||
      contractForm.quantity <= 0 ||
      contractForm.negotiatedUnitPrice < 0
    ) {
      setFormError(t("procurement.validation.contractLine"));
      return;
    }
    void runMutation(
      () => adminApi.createProcurementContractLine(projectId, contractForm),
      "procurement.success.contractLineCreated",
    );
  };

  const createReceipt = () => {
    const inspectedAt = dateTimeLocalToIso(receiptAt);
    const valid =
      currentUser?.userId &&
      inspectedAt &&
      receiptLines.length > 0 &&
      receiptLines.every((line) => {
        const source = receivableLines.find((item) => item.id === line.materialRequestLineId);
        return (
          source &&
          line.receivedQuantity > 0 &&
          line.receivedQuantity <= source.requestedQuantity - source.receivedQuantity
        );
      });
    if (!valid) {
      setFormError(t("procurement.validation.receipt"));
      return;
    }
    void runMutation(
      () =>
        adminApi.createWarehouseReceipt(projectId, {
          inspectedAt,
          receivedByUserId: currentUser.userId,
          lines: receiptLines,
        }),
      "procurement.success.receiptCreated",
    );
  };

  const createIssue = () => {
    const issuedAt = dateTimeLocalToIso(issueForm.issuedAt);
    const valid =
      currentUser?.userId &&
      issuedAt &&
      issueForm.responsibleSiteUserId > 0 &&
      issueLines.length > 0 &&
      issueLines.every((line) => {
        const stock =
          warehouseStock.find((item) => item.projectBoqLineId === line.projectBoqLineId)
            ?.onHandQuantity ?? 0;
        return line.issuedQuantity > 0 && line.issuedQuantity <= stock;
      });
    if (!valid) {
      setFormError(t("procurement.validation.issue"));
      return;
    }
    void runMutation(
      () =>
        adminApi.createWarehouseIssue(projectId, {
          issuedAt,
          responsibleSiteUserId: issueForm.responsibleSiteUserId,
          issuedByUserId: currentUser.userId,
          workItemCode: issueForm.workItemCode.trim() || undefined,
          lines: issueLines,
        }),
      "procurement.success.issueCreated",
    );
  };

  const createRating = () => {
    const scores = [
      ratingForm.qualityScore,
      ratingForm.scheduleScore,
      ratingForm.costScore,
      ratingForm.hseScore,
    ];
    if (ratingForm.contractId < 1 || scores.some((score) => score < 0 || score > 100)) {
      setFormError(t("procurement.validation.rating"));
      return;
    }
    void runMutation(
      () =>
        adminApi.createVendorRating(projectId, {
          ...ratingForm,
          comments: ratingForm.comments.trim() || null,
        }),
      "procurement.success.ratingCreated",
    );
  };

  const submit = (kind: DecisionKind, record: { id: number; rowVersion: string }) => {
    if (kind === "request") {
      navigate(`/admin/procurement-control/projects/${projectId}/material-requests/${record.id}`);
      return;
    }
    const operation =
      kind === "boq"
        ? () => adminApi.submitProjectBoqRevision(projectId, record.id, record.rowVersion)
        : () => adminApi.submitVendorRating(projectId, record.id, record.rowVersion);
    void runMutation(operation, `procurement.success.${kind}Submitted`, false);
  };

  const decide = () => {
    if (!decision) return;
    if (!decision.approved && decisionReason.trim().length < 3) {
      setFormError(t("procurement.validation.rejectionReason"));
      return;
    }
    const reason = decisionReason.trim() || undefined;
    const operation =
      decision.kind === "boq"
        ? () =>
            adminApi.decideProjectBoqRevision(
              projectId,
              decision.id,
              decision.approved,
              decision.rowVersion,
              reason,
            )
        : decision.kind === "request"
          ? () =>
              adminApi.decideMaterialRequest(
                projectId,
                decision.id,
                decision.approved,
                decision.rowVersion,
                reason,
              )
          : () =>
              adminApi.decideVendorRating(
                projectId,
                decision.id,
                decision.approved,
                decision.rowVersion,
                reason,
              );
    void runMutation(
      operation,
      decision.approved ? "procurement.success.approved" : "procurement.success.rejected",
      false,
    );
  };

  const exportBoq = async () => {
    if (!projectId) return;
    try {
      const response = await adminApi.exportProjectBoqRevisions(projectId, {
        ...boqListParams,
        page: undefined,
        pageSize: undefined,
      });
      const url = URL.createObjectURL(response.data);
      const link = document.createElement("a");
      link.href = url;
      link.download = `project-${projectId}-boq.csv`;
      link.click();
      URL.revokeObjectURL(url);
    } catch (reason) {
      toast({
        title: t("common.error"),
        description: uiError(reason),
        variant: "destructive",
      });
    }
  };

  if (requestedElsewhere || nothingHere)
    return (
      <Navigate
        replace
        to={{ pathname: procurementGroupPath[otherGroup], search: searchParams.toString() }}
      />
    );
  if (standalone && !permittedTabs.includes(standalone))
    return (
      <AdminLayout>
        <PageEmpty message={t("forbidden.title")} />
      </AdminLayout>
    );
  if (projectsLoading)
    return (
      <AdminLayout>
        <PageLoading />
      </AdminLayout>
    );
  return (
    <AdminLayout>
      <div className="space-y-5">
        <PageHeader
          title={t(
            standalone
              ? queueTitle
              : group === "control"
                ? "procurement.title"
                : "procurement.execution.title",
          )}
          description={
            standalone
              ? undefined
              : t(
                  group === "control"
                    ? "procurement.control.subtitle"
                    : "procurement.execution.subtitle",
                )
          }
          actions={
            <Button asChild variant="outline">
              <Link
                to={
                  standalone
                    ? canViewOverview
                      ? `${procurementGroupPath.control}?projectId=${projectId}`
                      : "/admin/overview/procurement"
                    : `${procurementGroupPath[group]}?tab=${activeTab}&scope=${projectId}`
                }
              >
                {t(standalone ? "nav.overview" : "procurement.register.back")}
              </Link>
            </Button>
          }
        />
        {canReadProjects && (
          <ProcurementProjectBar
            id="procurement-project"
            label={t("procurement.project.label")}
            placeholder={t("procurement.project.placeholder")}
            projects={projects}
            selectedProjectId={projectId || null}
            onChange={(value) => {
              setSearchParams(
                (current) => {
                  const next = new URLSearchParams(current);
                  next.set("projectId", value);
                  next.set("tab", activeTab);
                  return next;
                },
                { replace: true },
              );
            }}
            actions={
              <Button
                variant="outline"
                size="icon"
                className="h-11 w-11"
                title={t("procurement.refresh")}
                aria-label={t("procurement.refresh")}
                disabled={loading || (activeTab === "requests" && requestListLoading)}
                onClick={refreshData}
              >
                <RefreshCw className={loading ? "h-4 w-4 animate-spin" : "h-4 w-4"} />
              </Button>
            }
          />
        )}

        <Tabs
          value={activeTab}
          onValueChange={(value) => {
            if (group === "execution") {
              navigate(purchasingTabHref(value, searchParams));
              return;
            }
            setSearchParams(
              (current) => {
                const next = new URLSearchParams(current);
                next.set("tab", value);
                return next;
              },
              { replace: true },
            );
          }}
          className="space-y-4"
        >
          {!standalone && (
            <ProcurementTabList
              tabs={availableTabs}
              title={t(group === "control" ? "procurement.title" : "procurement.execution.title")}
            />
          )}
          {activeTab === "overview" ? (
            <TabsContent value="overview">
              <ProcurementProjectOverview projectId={projectId} />
            </TabsContent>
          ) : activeTab === "resourceControl" ? (
            <TabsContent value="resourceControl">
              <CostPlanPanel projectId={projectId} quantitiesOnly />
            </TabsContent>
          ) : loading ? (
            <PageLoading />
          ) : error ? (
            <PageError message={error} onRetry={() => void loadWorkspace()} />
          ) : workspace ? (
            <>
              {canViewResources && (
                <TabsContent value="resources">
                  <ConstructionResourcesWorkspace
                    key={`${projectId}:${searchParams.get("status")}`}
                    projectId={projectId}
                    initialState={searchParams.get("status") ?? undefined}
                  />
                </TabsContent>
              )}
              {canViewAlerts && (
                <TabsContent value="alerts">
                  <MaterialAlertsWorkspace
                    projectId={projectId}
                    users={users}
                    t={t}
                    formatDate={formatDate}
                    formatNumber={(value) => number.format(value)}
                    refreshToken={refreshToken}
                    initialStatus={searchParams.get("status") ?? undefined}
                    canManage={canManageAlerts}
                  />
                </TabsContent>
              )}

              {canViewBoq && (
                <TabsContent value="boq" className="min-w-0 space-y-5">
                  <CostPlanPanel projectId={projectId} />
                  <h2 className="text-base font-semibold">{t("costPlan.history")}</h2>
                  <ListPanel
                    search={
                      <div className="relative">
                        <Search className="pointer-events-none absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-muted-foreground" />
                        <Input
                          id="boq-search"
                          className="pl-9"
                          type="search"
                          aria-label={t("procurement.boq.filter.search")}
                          placeholder={t("procurement.boq.filter.searchPlaceholder")}
                          value={boqSearch}
                          onChange={(event) => setBoqSearch(event.target.value)}
                        />
                      </div>
                    }
                    filterCount={Number(boqStatus !== "all")}
                    filtersOpen={boqFiltersOpen}
                    onFiltersOpenChange={setBoqFiltersOpen}
                    onClear={
                      boqSearch || boqStatus !== "all"
                        ? () => {
                            setBoqSearch("");
                            setBoqDebouncedSearch("");
                            setBoqStatus("all");
                            setBoqPage(1);
                          }
                        : undefined
                    }
                    filters={
                      <>
                        <div className="space-y-1.5">
                          <Label htmlFor="boq-status">{t("procurement.field.status")}</Label>
                          <Select
                            value={boqStatus}
                            onValueChange={(value) => {
                              setBoqStatus(value);
                              setBoqPage(1);
                            }}
                          >
                            <SelectTrigger id="boq-status">
                              <SelectValue />
                            </SelectTrigger>
                            <SelectContent>
                              <SelectItem value="all">
                                {t("procurement.boq.filter.allStatuses")}
                              </SelectItem>
                              {["Draft", "Submitted", "Approved", "TenderApproved", "Rejected"].map(
                                (value) => (
                                  <SelectItem value={value} key={value}>
                                    {t(`procurement.status.${value}`)}
                                  </SelectItem>
                                ),
                              )}
                            </SelectContent>
                          </Select>
                        </div>
                        <div className="space-y-1.5">
                          <Label htmlFor="boq-sort">{t("procurement.boq.filter.sort")}</Label>
                          <Select
                            value={boqSortBy}
                            onValueChange={(value) => {
                              setBoqSortBy(value as ProjectBoqRevisionListParams["sortBy"]);
                              setBoqPage(1);
                            }}
                          >
                            <SelectTrigger id="boq-sort">
                              <SelectValue />
                            </SelectTrigger>
                            <SelectContent>
                              {[
                                "revision",
                                "status",
                                "total",
                                "preparedBy",
                                "createdAt",
                                "updatedAt",
                              ].map((value) => (
                                <SelectItem value={value} key={value}>
                                  {t(`procurement.boq.sort.${value}`)}
                                </SelectItem>
                              ))}
                            </SelectContent>
                          </Select>
                        </div>
                        <div className="space-y-1.5">
                          <Label htmlFor="boq-direction">
                            {t("procurement.boq.filter.direction")}
                          </Label>
                          <Select
                            value={boqSortDirection}
                            onValueChange={(value) => {
                              setBoqSortDirection(value as "asc" | "desc");
                              setBoqPage(1);
                            }}
                          >
                            <SelectTrigger id="boq-direction">
                              <SelectValue />
                            </SelectTrigger>
                            <SelectContent>
                              <SelectItem value="desc">{t("procurement.boq.sort.desc")}</SelectItem>
                              <SelectItem value="asc">{t("procurement.boq.sort.asc")}</SelectItem>
                            </SelectContent>
                          </Select>
                        </div>
                      </>
                    }
                    tools={
                      <div className="flex flex-wrap items-center justify-end gap-2">
                        <InfoTip>{t("procurement.boq.description")}</InfoTip>
                        <Button
                          variant="outline"
                          onClick={() => void exportBoq()}
                          disabled={boqListLoading || boqList.total === 0}
                        >
                          <Download className="mr-2 h-4 w-4" />
                          {t("procurement.boq.export")}
                        </Button>
                        {canManageBoq && (
                          <Button onClick={() => openDialog("boq")}>
                            <Plus className="mr-2 h-4 w-4" />
                            {t("procurement.boq.create")}
                          </Button>
                        )}
                      </div>
                    }
                    footer={
                      !boqListLoading && !boqListError && boqList.total > boqList.pageSize ? (
                        <div className="flex items-center justify-between gap-3">
                          <p className="text-sm text-muted-foreground">
                            {t("procurement.boq.pagination", {
                              page: boqList.page,
                              pages: Math.ceil(boqList.total / boqList.pageSize),
                              total: boqList.total,
                            })}
                          </p>
                          <div className="flex gap-2">
                            <Button
                              variant="outline"
                              size="sm"
                              disabled={boqPage <= 1}
                              onClick={() => setBoqPage((current) => current - 1)}
                            >
                              {t("common.prev")}
                            </Button>
                            <Button
                              variant="outline"
                              size="sm"
                              disabled={boqPage >= Math.ceil(boqList.total / boqList.pageSize)}
                              onClick={() => setBoqPage((current) => current + 1)}
                            >
                              {t("common.next")}
                            </Button>
                          </div>
                        </div>
                      ) : undefined
                    }
                  >
                    {boqListLoading ? (
                      <PageLoading />
                    ) : boqListError ? (
                      <PageError message={boqListError} onRetry={() => void loadBoqList()} />
                    ) : (
                      <BoqPanel
                        rows={boqList.items}
                        canManage={canManageBoq}
                        canApprove={canApproveBoq}
                        status={status}
                        t={t}
                        onSubmit={(row) =>
                          // A BOQ with unpriced lines is sent from its own page, where the submitter confirms (FR-045).
                          row.unpricedConfirmCount
                            ? navigate(
                                `/admin/procurement-control/projects/${projectId}/boq/${row.id}`,
                              )
                            : submit("boq", row)
                        }
                        onDecision={(row, approved) => {
                          setFormError(null);
                          setDecisionReason("");
                          setDecision({
                            kind: "boq",
                            id: row.id,
                            rowVersion: row.rowVersion,
                            approved,
                          });
                        }}
                        busy={busy}
                      />
                    )}
                  </ListPanel>
                </TabsContent>
              )}
              {canViewRequests && (
                <TabsContent value="requests">
                  <h2 className="sr-only">{t("procurement.request.title")}</h2>
                  <p className="mb-3 text-sm text-muted-foreground">
                    {t("procurement.request.intakeHint")}
                  </p>
                  <MaterialRequestListToolbar
                    filtersOpen={requestFiltersOpen}
                    onFiltersOpenChange={setRequestFiltersOpen}
                    search={requestSearchInput}
                    statusValue={requestStatus}
                    owner={requestOwner}
                    requiredFrom={requestRequiredFrom}
                    requiredTo={requestRequiredTo}
                    sortDirection={requestSortDirection}
                    users={users}
                    total={requestTotal}
                    page={requestPage}
                    pageSize={20}
                    loading={requestListLoading}
                    exporting={requestExporting}
                    t={t}
                    onSearch={setRequestSearchInput}
                    onStatus={(value) => {
                      setRequestStatus(value);
                      setRequestPage(1);
                    }}
                    onOwner={(value) => {
                      setRequestOwner(value);
                      setRequestPage(1);
                    }}
                    onRequiredFrom={(value) => {
                      setRequestRequiredFrom(value);
                      setRequestPage(1);
                    }}
                    onRequiredTo={(value) => {
                      setRequestRequiredTo(value);
                      setRequestPage(1);
                    }}
                    onToggleSort={() => {
                      setRequestSortDirection((current) => (current === "asc" ? "desc" : "asc"));
                      setRequestPage(1);
                    }}
                    onPage={setRequestPage}
                    onExport={() => void exportMaterialRequests()}
                    onClear={() => {
                      setRequestSearchInput("");
                      setRequestSearch("");
                      setRequestStatus("all");
                      setRequestOwner("all");
                      setRequestRequiredFrom("");
                      setRequestRequiredTo("");
                      setRequestPage(1);
                    }}
                    action={
                      canManageRequests &&
                      requestBoqContext != null && (
                        <Button variant="outline" onClick={() => openDialog("request")}>
                          <Plus className="mr-2 h-4 w-4" />
                          {t("procurement.request.create")}
                        </Button>
                      )
                    }
                  >
                    {requestListLoading && requestRows.length === 0 ? (
                      <PageLoading />
                    ) : requestListError ? (
                      <PageError
                        message={requestListError}
                        onRetry={() => void loadMaterialRequests()}
                      />
                    ) : (
                      <RequestPanel
                        rows={requestRows}
                        canManage={canManageRequests}
                        canApprove={canApproveRequests}
                        status={status}
                        number={number}
                        formatDate={formatDate}
                        t={t}
                        onSubmit={(row) => submit("request", row)}
                        onDecision={(row, approved) => {
                          setFormError(null);
                          setDecisionReason("");
                          setDecision({
                            kind: "request",
                            history: row.approvalHistory,
                            id: row.id,
                            rowVersion: row.rowVersion,
                            approved,
                          });
                        }}
                        busy={busy || requestListLoading}
                        hasApprovedBoq={requestBoqContext != null}
                        currentUserId={currentUser?.userId}
                      />
                    )}
                  </MaterialRequestListToolbar>
                </TabsContent>
              )}
              {canViewIfc && (
                <TabsContent value="ifc">
                  <ProcurementIfcInbox
                    key={`${projectId}:${searchParams.get("status")}`}
                    projectId={projectId}
                    initialStatus={searchParams.get("status") ?? undefined}
                  />
                </TabsContent>
              )}
              {canViewContracts && (
                <TabsContent value="contracts">
                  <ProcurementContracts
                    projectId={projectId!}
                    rows={contracts}
                    canRead={canReadContracts}
                    available={contractsLookupAvailable}
                    onRetry={() => void loadWorkspace()}
                  />
                  <ContractLinesPanel
                    rows={workspace.contractLines}
                    canManage={canManageContracts}
                    money={money}
                    number={number}
                    t={t}
                    onCreate={() => openDialog("contract")}
                    hasDependencies={Boolean(
                      approvedBoqLines.length && (contracts.length || !contractsLookupAvailable),
                    )}
                  />
                </TabsContent>
              )}
              {canViewWarehouse && (
                <TabsContent value="warehouse">
                  <WarehouseWorkspace
                    projectId={projectId}
                    rows={warehouseRows}
                    stock={warehouseStock}
                    total={warehouseTotal}
                    page={warehousePage}
                    pageSize={20}
                    loading={warehouseLoading}
                    error={warehouseError}
                    search={warehouseSearchInput}
                    type={warehouseType}
                    status={warehouseStatus}
                    responsibleUserId={warehouseResponsibleUser}
                    occurredFrom={warehouseOccurredFrom}
                    occurredTo={warehouseOccurredTo}
                    sortDirection={warehouseSortDirection}
                    users={users}
                    canPost={canPostWarehouse}
                    canCreateReceipt={receivableLines.length > 0}
                    canCreateIssue={warehouseStock.some((item) => item.onHandQuantity > 0)}
                    exporting={warehouseExporting}
                    t={t}
                    formatDate={formatDate}
                    formatNumber={(value) => number.format(value)}
                    onSearch={setWarehouseSearchInput}
                    onType={(value) => {
                      setWarehouseType(value);
                      setWarehousePage(1);
                    }}
                    onStatus={(value) => {
                      setWarehouseStatus(value);
                      setWarehousePage(1);
                    }}
                    onResponsibleUser={(value) => {
                      setWarehouseResponsibleUser(value);
                      setWarehousePage(1);
                    }}
                    onOccurredFrom={(value) => {
                      setWarehouseOccurredFrom(value);
                      setWarehousePage(1);
                    }}
                    onOccurredTo={(value) => {
                      setWarehouseOccurredTo(value);
                      setWarehousePage(1);
                    }}
                    onToggleSort={() => {
                      setWarehouseSortDirection((current) => (current === "asc" ? "desc" : "asc"));
                      setWarehousePage(1);
                    }}
                    onPage={setWarehousePage}
                    onExport={() => void exportWarehouseTransactions()}
                    onRetry={() => void loadWarehouseTransactions()}
                    onCreateReceipt={() => openDialog("receipt")}
                    onCreateIssue={() => openDialog("issue")}
                  />
                </TabsContent>
              )}
              {canViewRatings && (
                <TabsContent value="ratings">
                  <RatingsPanel
                    rows={workspace.vendorRatings}
                    canManage={canManageRatings}
                    canApprove={canApproveRatings}
                    status={status}
                    number={number}
                    t={t}
                    onCreate={() => openDialog("rating")}
                    onSubmit={(row) => submit("rating", row)}
                    onDecision={(row, approved) => {
                      setFormError(null);
                      setDecisionReason("");
                      setDecision({
                        kind: "rating",
                        id: row.id,
                        rowVersion: row.rowVersion,
                        approved,
                      });
                    }}
                    busy={busy}
                    hasContracts={ratingContracts.length > 0 || !contractsLookupAvailable}
                  />
                </TabsContent>
              )}
            </>
          ) : null}
        </Tabs>
      </div>

      <Dialog
        open={dialog != null}
        onOpenChange={(open) => {
          if (!open && !busy) setDialog(null);
        }}
      >
        <DialogContent
          className="max-h-[92vh] w-[95vw] max-w-4xl overflow-y-auto"
          onCloseAutoFocus={(event) => {
            if (!dialogTriggerRef.current) return;
            event.preventDefault();
            dialogTriggerRef.current.focus();
          }}
        >
          <DialogHeader>
            <DialogTitle>{dialog ? t(`procurement.dialog.${dialog}.title`) : ""}</DialogTitle>
            <DialogDescription>
              {dialog ? t(`procurement.dialog.${dialog}.description`) : ""}
            </DialogDescription>
          </DialogHeader>
          {dialog === "boq" && (
            <BoqForm
              upstreamContractId={boqUpstreamContractId}
              setUpstreamContractId={setBoqUpstreamContractId}
              upstreamContracts={signedUpstreamContracts}
              currency={boqCurrency}
              lines={boqLines}
              setLines={setBoqLines}
              t={t}
            />
          )}
          {dialog === "request" && (
            <RequestForm
              form={requestForm}
              setForm={setRequestForm}
              lines={requestLines}
              setLines={setRequestLines}
              users={users}
              procurementUsers={procurementUsers}
              boqLines={requestBoqLines}
              t={t}
            />
          )}
          {dialog === "contract" && (
            <ContractLineForm
              form={contractForm}
              setForm={setContractForm}
              users={users}
              contracts={contracts}
              contractsLookupAvailable={contractsLookupAvailable}
              boqLines={approvedBoqLines}
              t={t}
            />
          )}
          {dialog === "receipt" && (
            <ReceiptForm
              inspectedAt={receiptAt}
              setInspectedAt={setReceiptAt}
              lines={receiptLines}
              setLines={setReceiptLines}
              requestLines={receivableLines}
              contractLines={workspace?.contractLines ?? []}
              t={t}
              number={number}
            />
          )}
          {dialog === "issue" && (
            <IssueForm
              form={issueForm}
              setForm={setIssueForm}
              lines={issueLines}
              setLines={setIssueLines}
              users={users}
              boqLines={approvedBoqLines}
              t={t}
            />
          )}
          {dialog === "rating" && (
            <RatingForm
              form={ratingForm}
              setForm={setRatingForm}
              contracts={ratingContracts}
              contractsLookupAvailable={contractsLookupAvailable}
              t={t}
            />
          )}
          {formError && (
            <p className="text-sm text-destructive" role="alert">
              {formError}
            </p>
          )}
          <DialogFooter>
            <Button variant="outline" onClick={() => setDialog(null)} disabled={busy}>
              {t("common.cancel")}
            </Button>
            <Button
              onClick={
                dialog === "boq"
                  ? createBoq
                  : dialog === "request"
                    ? createRequest
                    : dialog === "contract"
                      ? createContractLine
                      : dialog === "receipt"
                        ? createReceipt
                        : dialog === "issue"
                          ? createIssue
                          : createRating
              }
              disabled={busy}
            >
              {busy ? t("common.saving") : t("procurement.action.create")}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>

      <Dialog
        open={decision != null}
        onOpenChange={(open) => {
          if (!open && !busy) setDecision(null);
        }}
      >
        <DialogContent>
          <DialogHeader>
            <DialogTitle>
              {t(
                decision?.approved
                  ? "procurement.decision.approveTitle"
                  : "procurement.decision.rejectTitle",
              )}
            </DialogTitle>
            <DialogDescription>{t("procurement.decision.description")}</DialogDescription>
          </DialogHeader>
          <LateRequestNote entries={decision?.history} />
          <div className="space-y-2">
            <Label htmlFor="procurement-decision-reason">
              {t("procurement.field.decisionReason")}
            </Label>
            <Textarea
              id="procurement-decision-reason"
              maxLength={2000}
              value={decisionReason}
              onChange={(event) => setDecisionReason(event.target.value)}
              placeholder={t("procurement.decision.reasonPlaceholder")}
            />
          </div>
          {formError && (
            <p className="text-sm text-destructive" role="alert">
              {formError}
            </p>
          )}
          <DialogFooter>
            <Button variant="outline" onClick={() => setDecision(null)} disabled={busy}>
              {t("common.cancel")}
            </Button>
            <Button
              variant={decision?.approved ? "default" : "destructive"}
              onClick={decide}
              disabled={busy}
            >
              {t(decision?.approved ? "procurement.action.approve" : "procurement.action.reject")}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>
    </AdminLayout>
  );
}

export default ProcurementControlPage;
