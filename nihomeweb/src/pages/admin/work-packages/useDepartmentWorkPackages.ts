import { useApprovalEmailSwitches } from "@/hooks/useApprovalEmailSwitches";
import { BUSINESS_FILE_MAX_MB } from "@/lib/businessFileRules";
import { useUploadLimit } from "@/hooks/useUploadLimit";
import { useUiError } from "@/hooks/useUiError";
import { getUiError } from "@/lib/apiError";
import type { StatusTone } from "@/components/admin/StatusPill";
import { newPriceLine } from "./workPackageFormatting";
import { money, verifyTaskTextKeys } from "./workPackageFormatting";
import { Field, ChoiceGrid, ReviewCheck, PriceOfferDialog, Summary } from "./WorkPackageControls";
import { taskKpiState } from "./taskKpi";
import { FieldScope } from "@/components/ui/field-scope";
import { useConfirm } from "@/components/ui/confirmation";
import { mergePeople, personOption, reachableWhen } from "@/lib/people";
import { SearchableSelect } from "@/components/ui/searchable-select";
import { PeopleChecklist } from "@/components/admin/PeopleChecklist";
import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import { Link, useLocation, useNavigate, useParams, useSearchParams } from "react-router-dom";
import {
  ArrowLeft,
  BriefcaseBusiness,
  ChevronDown,
  ClipboardList,
  Download,
  Loader2,
  Paperclip,
  Plus,
  Search,
  SlidersHorizontal,
  RotateCcw,
  Trash2,
  Upload,
  Users,
} from "lucide-react";
import { DeletionImpactDialog } from "@/components/admin/DeletionImpactDialog";
import { getActiveCurrency } from "@/lib/numberFormat";
import type {
  WorkPackageApprovalPreview,
  WorkPackageApprovalRecipients,
  WorkPackageApproverOption,
  DeletionImpactResponse,
  PermitChecklistItemResponse,
} from "@/services/adminApi";
import AdminLayout from "@/components/layout/AdminLayout";
import { PageError, PageLoading } from "@/components/PageState";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Checkbox } from "@/components/ui/checkbox";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import { Input } from "@/components/ui/input";
import { MoneyInput } from "@/components/ui/money-input";
import { MultiFilePicker } from "@/components/ui/multi-file-picker";
import { Label } from "@/components/ui/label";
import { Progress } from "@/components/ui/progress";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import { Textarea } from "@/components/ui/textarea";
import { usePermissions } from "@/hooks/usePermissions";
import { useAppSelector } from "@/store";
import { useToast } from "@/hooks/use-toast";
import { newIdempotencyKey } from "@/lib/api";
import { DEFAULT_TASK_PRIORITY, type TaskPriority } from "@/lib/taskPriority";
import { extractApiError } from "@/lib/apiError";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { translateError, useI18n } from "@/lib/i18n";
import { cn } from "@/lib/utils";
import {
  adminApi,
  type CreateDepartmentWorkPackageRequest,
  type DepartmentWorkPackageOptionsResponse,
  type DepartmentWorkPackageResponse,
  type DepartmentWorkTaskResponse,
  type DepartmentWorkTaskAttachmentResponse,
  type InputPriceOfferResponse,
  type UpsertFinanceReviewRequest,
  type UpsertInputPriceOfferRequest,
  type OperationalProjectListItemResponse,
  type ProjectScheduleResponse,
  type UpsertDepartmentWorkTaskRequest,
  type UpdateDepartmentWorkPackageRequest,
  type WorkPackageKind,
  type WorkPackagePurpose,
  type WorkPackageStatus,
} from "@/services/adminApi";
import { useScheduleOverrunPrompt } from "@/components/admin/schedule/useScheduleOverrunPrompt";
import { workTaskRequestFrom } from "./workTaskRequest";
import type { DateRange } from "@/lib/scheduleTimeline";
import type { ProjectScheduleItemResponse } from "@/services/admin/types/operationalProjects";

const dateValue = (value?: string | null) => value?.slice(0, 10) ?? "";
function suggestTaskWbsCode(tasks: DepartmentWorkTaskResponse[], parentTaskId: number | null) {
  const parent = tasks.find((task) => task.id === parentTaskId);
  const prefix = parent ? `${parent.wbsCode}.` : "";
  const ordinals = tasks
    .filter((task) => task.parentTaskId === parentTaskId)
    .map((task) => {
      const code = parent ? task.wbsCode.slice(prefix.length) : task.wbsCode;
      return /^\d+$/.test(code) ? Number(code) : 0;
    })
    .filter(Number.isSafeInteger);
  return `${prefix}${Math.max(0, ...ordinals) + 1}`;
}
const apiDate = (value: string) => `${value}T00:00:00.000Z`;
const emptyOptions: DepartmentWorkPackageOptionsResponse = {
  departments: [],
  users: [],
  kpiDefinitions: [],
  vendors: [],
};
const TASK_FILE_EXTENSIONS = [".pdf", ".doc", ".docx", ".xls", ".xlsx", ".png", ".jpg", ".jpeg"];
export type WorkPackageListView = "board" | "cards";
const CARD_PAGE_SIZE = 20;
const BOARD_PAGE_SIZE = 100;
export const statusTone: Record<WorkPackageStatus, StatusTone> = {
  Planned: "neutral",
  Active: "info",
  Completed: "success",
  Cancelled: "neutral",
};

export function useDepartmentWorkPackages() {
  const uiError = useUiError();
  // Per-file limit for task attachments from Settings; null until loaded (the server still checks).
  const taskUploadLimitMb = useUploadLimit("workTasks");
  const confirmAction = useConfirm();
  const emailOn = useApprovalEmailSwitches();
  // Pickers keep people without an email only while the flow's request email is off (decision 11/12/2026).
  const confirmEmailOn = emailOn("work-task.confirm-requested");
  const canConfirm = useMemo(() => reachableWhen(confirmEmailOn), [confirmEmailOn]);
  const { id } = useParams();
  const location = useLocation();
  const [params, setParams] = useSearchParams();
  const navigate = useNavigate();
  const { t } = useI18n();
  const currentUserId = useAppSelector((state) => state.auth.user?.userId ?? null);
  const { toast } = useToast();
  const { has } = usePermissions();
  const packageId = id && /^\d+$/.test(id) ? Number(id) : null;
  // Work is filed under the project, not a contract (NICON, 19/11/2026); old
  // links to the contract list open the project list.
  const kindFromPath: WorkPackageKind | null = location.pathname.endsWith("/internal")
    ? "Internal"
    : location.pathname.endsWith("/projects") || location.pathname.endsWith("/contracts")
      ? "Project"
      : null;
  const kind: WorkPackageKind =
    kindFromPath ?? (params.get("kind") === "Internal" ? "Internal" : "Project");
  const subPages = [
    {
      kind: "Project" as WorkPackageKind,
      path: "/admin/work-packages/projects",
      tabKey: "workPackages.tab.project",
      titleKey: "workPackages.subpage.projectsTitle",
      descriptionKey: "workPackages.subpage.projectsDescription",
    },
    {
      kind: "Internal" as WorkPackageKind,
      path: "/admin/work-packages/internal",
      tabKey: "workPackages.tab.internal",
      titleKey: "workPackages.subpage.internalTitle",
      descriptionKey: "workPackages.subpage.internalDescription",
    },
  ];
  const activeSubPage = subPages.find((page) => page.kind === kind) ?? subPages[0];
  const canViewProjects = has(ADMIN_PERMS.operationalProjects);
  const canManage = has(ADMIN_PERMS.workPackagesManage);
  const canAssign = has(ADMIN_PERMS.workPackagesAssign);
  const canProgress = has(ADMIN_PERMS.workPackagesProgress);
  const canReadPermits = has(ADMIN_PERMS.permits);
  const canCreate = canManage && (kind !== "Internal" || canAssign);
  const [rows, setRows] = useState<DepartmentWorkPackageResponse[]>([]);
  const [total, setTotal] = useState(0);
  const [detail, setDetail] = useState<DepartmentWorkPackageResponse | null>(null);
  const [taskPermits, setTaskPermits] = useState<Record<number, PermitChecklistItemResponse>>({});
  const [permitsLoaded, setPermitsLoaded] = useState(false);
  const originListPath = (location.state as { workPackageListPath?: string } | null)
    ?.workPackageListPath;
  const detailListPath =
    originListPath &&
    ["/admin/work-packages", ...subPages.map((page) => page.path)].includes(originListPath)
      ? originListPath
      : (subPages.find((page) => page.kind === detail?.kind)?.path ?? activeSubPage.path);
  const detailBackTarget = `${detailListPath}${location.search}`;
  const [options, setOptions] = useState(emptyOptions);
  const [projects, setProjects] = useState<OperationalProjectListItemResponse[]>([]);
  const [projectSchedule, setProjectSchedule] = useState<ProjectScheduleResponse | null>(null);
  // Router transitions can lag behind keystrokes. Keep the input synchronous
  // and publish only the settled value to the URL and the list query.
  const settledSearch = params.get("search") ?? "";
  const [search, setSearch] = useState(settledSearch);
  const publishedSearch = useRef<string | null>(null);
  useEffect(() => {
    // A delayed URL update must not replace text typed since we sent it.
    if (publishedSearch.current !== settledSearch) setSearch(settledSearch);
    publishedSearch.current = null;
  }, [settledSearch]);
  const departmentFilter = params.get("departmentId") ?? "";
  const statusFilter = params.get("status") ?? "";
  const purposeFilter = params.get("purpose") ?? "";
  const projectFilter = kind !== "Internal" ? (params.get("projectId") ?? "") : "";
  const page = Math.max(1, Number(params.get("page")) || 1);
  // Kanban is the default. A board asks for the server's largest page; columns and
  // their late-first order cover that page only.
  const view: WorkPackageListView = params.get("view") === "cards" ? "cards" : "board";
  const LIST_PAGE_SIZE = view === "board" ? BOARD_PAGE_SIZE : CARD_PAGE_SIZE;
  const activeFilterCount = [departmentFilter, statusFilter, purposeFilter, projectFilter].filter(
    Boolean,
  ).length;
  const setView = (next: WorkPackageListView) => {
    setParams(
      (current) => {
        const params = new URLSearchParams(current);
        if (next === "cards") params.set("view", "cards");
        else params.delete("view");
        params.delete("page");
        return params;
      },
      { replace: true },
    );
  };
  const setPage = (next: number) => {
    setParams(
      (current) => {
        const params = new URLSearchParams(current);
        if (next > 1) params.set("page", String(next));
        else params.delete("page");
        return params;
      },
      { replace: true },
    );
  };
  const updateFilter = useCallback(
    (key: string, value: string) => {
      setParams(
        (current) => {
          const next = new URLSearchParams(current);
          if (value) next.set(key, value);
          else next.delete(key);
          next.delete("page");
          return next;
        },
        { replace: true },
      );
    },
    [setParams],
  );
  useEffect(() => {
    if (packageId || search === settledSearch) return;
    const timer = window.setTimeout(() => {
      publishedSearch.current = search;
      updateFilter("search", search);
    }, 300);
    return () => window.clearTimeout(timer);
  }, [packageId, search, settledSearch, updateFilter]);
  const requestSequence = useRef(0);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [filtersOpen, setFiltersOpen] = useState(false);
  const [packageOpen, setPackageOpen] = useState(false);
  const [packageTouched, setPackageTouched] = useState<Record<string, boolean>>({});
  const [packageSaveError, setPackageSaveError] = useState<string | null>(null);
  useEffect(() => {
    if (!packageOpen) {
      setPackageTouched({});
      setPackageSaveError(null);
    }
  }, [packageOpen]);
  const [packageEditOpen, setPackageEditOpen] = useState(false);
  const [packageEditForm, setPackageEditForm] = useState<UpdateDepartmentWorkPackageRequest | null>(
    null,
  );
  const [taskOpen, setTaskOpen] = useState(false);
  const [kpiEnabled, setKpiEnabled] = useState(false);
  const [taskFiles, setTaskFiles] = useState<File[]>([]);
  const taskFileKeys = useRef(new Map<File, string>());
  const [attachmentsOpen, setAttachmentsOpen] = useState(false);
  const [attachmentTask, setAttachmentTask] = useState<DepartmentWorkTaskResponse | null>(null);
  const [attachments, setAttachments] = useState<DepartmentWorkTaskAttachmentResponse[]>([]);
  const [attachmentFiles, setAttachmentFiles] = useState<File[]>([]);
  const [attachmentBusy, setAttachmentBusy] = useState(false);
  const [attachmentError, setAttachmentError] = useState<string | null>(null);
  const [progressOpen, setProgressOpen] = useState(false);
  const [saving, setSaving] = useState(false);
  const [deleteOpen, setDeleteOpen] = useState(false);
  const [approvalPreview, setApprovalPreview] = useState<
    | (WorkPackageApprovalPreview & {
        packageId: number;
        offerId?: number;
        boqId?: number;
        rowVersion: string;
        idempotencyKey: string;
      })
    | null
  >(null);
  const [approvalBusy, setApprovalBusy] = useState(false);
  // The rejection waiting for its reason; a dialog asks for the reason and then runs it.
  const [rejection, setRejection] = useState<((reason: string) => Promise<void>) | null>(null);
  // NICON users who may approve, and the one the sender picked.
  const [approvers, setApprovers] = useState<WorkPackageApproverOption[]>([]);
  // Approvers left out because they have no valid email, named in the send dialog (FR-042).
  const [approverNamesWithoutEmail, setApproverNamesWithoutEmail] = useState<string[]>([]);
  // NICON users with an email who may be copied; the CC is picked from them.
  const [emailContacts, setEmailContacts] = useState<WorkPackageApproverOption[]>([]);
  const [approverId, setApproverId] = useState<number | null>(null);
  const [approvalCcIds, setApprovalCcIds] = useState<number[]>([]);
  const [approvalError, setApprovalError] = useState("");
  const [approvalFeedback, setApprovalFeedback] = useState<{
    message: string;
    failed: boolean;
  } | null>(null);
  const [approvalTracking, setApprovalTracking] = useState<{
    packageId: number;
    recordId: number;
    type: string;
  } | null>(null);
  const [approvalDeliveries, setApprovalDeliveries] = useState<
    DepartmentWorkPackageResponse["approvalEmails"]
  >([]);
  const approvalNoticeRef = useRef<HTMLDivElement>(null);
  const [deleteImpact, setDeleteImpact] = useState<DeletionImpactResponse | null>(null);
  const [deleteLoading, setDeleteLoading] = useState(false);
  const [deleteError, setDeleteError] = useState<string | null>(null);
  const [deleting, setDeleting] = useState(false);
  const [taskDeleteOpen, setTaskDeleteOpen] = useState(false);
  const [taskDeleteImpact, setTaskDeleteImpact] = useState<DeletionImpactResponse | null>(null);
  const [taskDeleteTarget, setTaskDeleteTarget] = useState<DepartmentWorkTaskResponse | null>(null);
  const [taskDeleteLoading, setTaskDeleteLoading] = useState(false);
  const [taskDeleteError, setTaskDeleteError] = useState<string | null>(null);
  const [taskDeleting, setTaskDeleting] = useState(false);
  const [taskEditing, setTaskEditing] = useState<DepartmentWorkTaskResponse | null>(null);
  const [progressTaskEditing, setProgressTaskEditing] = useState<DepartmentWorkTaskResponse | null>(
    null,
  );
  const [progressPercent, setProgressPercent] = useState(0);
  const [rejectTaskEditing, setRejectTaskEditing] = useState<DepartmentWorkTaskResponse | null>(
    null,
  );
  const [rejectReason, setRejectReason] = useState("");
  const [priceOpen, setPriceOpen] = useState(false);
  const [priceEditing, setPriceEditing] = useState<{ id: number; rowVersion: string } | null>(null);
  const [priceForm, setPriceForm] = useState<UpsertInputPriceOfferRequest>({
    vendorId: 0,
    supplierReference: "",
    currency: getActiveCurrency(),
    validUntil: "",
    note: "",
    lines: [newPriceLine()],
  });
  const [reviewForm, setReviewForm] = useState<UpsertFinanceReviewRequest>({
    contractConditionsReviewed: false,
    guaranteesReviewed: false,
    paymentTermsReviewed: false,
    financialDossierReviewed: false,
    findings: "",
  });
  const [packageForm, setPackageForm] = useState<CreateDepartmentWorkPackageRequest>({
    kind,
    purpose: "General",
    name: "",
    description: "",
    operationalProjectId: null,
    contractId: null,
    sourceOpportunityId: null,
    sourceQuoteId: null,
    sourceTenderId: null,
    departmentRoleGroupId: 0,
    participantDepartmentRoleGroupIds: [],
    leadUserId: 0,
    plannedStart: null,
    plannedEnd: null,
  });
  const [taskForm, setTaskForm] = useState<UpsertDepartmentWorkTaskRequest>({
    parentTaskId: null,
    wbsCode: "",
    title: "",
    description: "",
    departmentRoleGroupId: null,
    assigneeUserId: 0,
    approverUserId: null,
    kpiDefinitionId: null,
    projectScheduleNodeId: null,
    priority: DEFAULT_TASK_PRIORITY,
    plannedStart: "",
    plannedEnd: "",
    ccUserIds: [],
    predecessorTaskIds: [],
  });
  const unavailablePredecessorIds = useMemo(() => {
    const rootId = taskEditing?.id ?? taskForm.parentTaskId;
    if (!rootId) return new Set<number>();
    const unavailable = new Set([rootId]);
    let parentId = (detail?.tasks ?? []).find((task) => task.id === rootId)?.parentTaskId;
    while (parentId) {
      unavailable.add(parentId);
      parentId = (detail?.tasks ?? []).find((task) => task.id === parentId)?.parentTaskId;
    }
    if (!taskEditing) return unavailable;
    let changed = true;
    while (changed) {
      changed = false;
      for (const task of detail?.tasks ?? []) {
        if (unavailable.has(task.id)) continue;
        if (
          (task.parentTaskId !== null &&
            task.parentTaskId !== undefined &&
            unavailable.has(task.parentTaskId)) ||
          task.predecessorTaskIds.some((id) => unavailable.has(id))
        ) {
          unavailable.add(task.id);
          changed = true;
        }
      }
    }
    return unavailable;
  }, [detail?.tasks, taskEditing, taskForm.parentTaskId]);
  const load = useCallback(async () => {
    const request = ++requestSequence.current;
    setLoading(true);
    setError(null);
    try {
      if (packageId) {
        const response = await adminApi.getWorkPackage(packageId);
        if (request !== requestSequence.current) return;
        setDetail(response.data);
        setApprovalDeliveries(response.data.approvalEmails ?? []);
      } else {
        setDetail(null);
        const projectIdFilter = Number(projectFilter);
        const response = await adminApi.listWorkPackages({
          kind,
          search: settledSearch || undefined,
          operationalProjectId:
            Number.isFinite(projectIdFilter) && projectIdFilter > 0 ? projectIdFilter : undefined,
          departmentRoleGroupId:
            Number(departmentFilter) > 0 ? Number(departmentFilter) : undefined,
          status: (statusFilter || undefined) as WorkPackageStatus | undefined,
          purpose: (purposeFilter || undefined) as WorkPackagePurpose | undefined,
          page,
          pageSize: LIST_PAGE_SIZE,
        });
        if (request !== requestSequence.current) return;
        setRows(response.data.items);
        setTotal(response.data.totalCount);
      }
    } catch (cause) {
      if (request === requestSequence.current)
        setError(uiError(cause, t("workPackages.error.load")));
    } finally {
      if (request === requestSequence.current) setLoading(false);
    }
  }, [
    packageId,
    projectFilter,
    kind,
    settledSearch,
    departmentFilter,
    statusFilter,
    purposeFilter,
    page,
    LIST_PAGE_SIZE,
    uiError,
    t,
  ]);
  useEffect(() => {
    void load();
  }, [load]);
  // Legal tasks cannot complete until their linked permit is issued with a
  // date and scan. Load those permits so the detail can show the real next
  // step instead of letting the user hit the server guard.
  const permitProjectId = detail?.operationalProjectId;
  const permitPackagePurpose = detail?.purpose;
  // A stand-in opens the package without the project; its lookups would answer 404.
  const readsProject = detail?.canReadProject !== false;
  useEffect(() => {
    const loadsPermits = readsProject && canReadPermits;
    if (!permitProjectId || !loadsPermits || permitPackagePurpose !== "LegalPermitting") {
      setTaskPermits({});
      setPermitsLoaded(false);
      return;
    }
    let cancelled = false;
    setPermitsLoaded(false);
    void adminApi
      .listPermits({ operationalProjectId: permitProjectId, pageSize: 200 })
      .then(({ data }) => {
        if (cancelled) return;
        const byTask: Record<number, PermitChecklistItemResponse> = {};
        for (const permit of data.items) {
          if (permit.workTaskId != null) byTask[permit.workTaskId] = permit;
        }
        setTaskPermits(byTask);
        setPermitsLoaded(true);
      })
      .catch(() => {
        if (cancelled) return;
        setTaskPermits({});
        setPermitsLoaded(false);
      });
    return () => {
      cancelled = true;
    };
  }, [permitProjectId, permitPackagePurpose, readsProject, canReadPermits]);
  useEffect(() => {
    if (loading || packageId || page <= 1 || rows.length > 0 || total <= 0) return;
    setParams(
      (current) => {
        const next = new URLSearchParams(current);
        next.delete("page");
        return next;
      },
      { replace: true },
    );
  }, [loading, packageId, page, rows.length, total, setParams]);
  useEffect(() => {
    setApprovalTracking(null);
    setApprovalFeedback(null);
  }, [packageId]);
  useEffect(() => {
    if (!approvalTracking || approvalTracking.packageId !== packageId) return;
    let active = true;
    let timer: ReturnType<typeof setTimeout>;
    const deadline = Date.now() + 120_000;
    const check = async () => {
      try {
        const { data } = await adminApi.getWorkPackage(approvalTracking.packageId);
        if (!active) return;
        setApprovalDeliveries(data.approvalEmails);
        const message = data.approvalEmails.find(
          (item) =>
            item.recordType === approvalTracking.type &&
            item.recordId === approvalTracking.recordId,
        );
        if (message?.status === "Sent" || message?.status === "NeedsAction") {
          const failed = message.status === "NeedsAction";
          const title = t(failed ? "approvalEmail.deliveryFailed" : "approvalEmail.delivered");
          setApprovalFeedback({ message: title, failed });
          toast({ title, variant: failed ? "destructive" : "default" });
          return;
        }
      } catch {
        // Keep the queued confirmation visible; the delivery list can be refreshed
        // if connectivity is unavailable during this short polling window.
      }
      if (active && Date.now() < deadline) timer = setTimeout(() => void check(), 3000);
    };
    void check();
    return () => {
      active = false;
      clearTimeout(timer);
    };
  }, [approvalTracking, packageId, t, toast]);
  useEffect(() => {
    adminApi
      .getWorkPackageDepartments()
      .then((response) => setOptions((current) => ({ ...current, departments: response.data })))
      .catch(() => undefined);
    if (canManage || canAssign)
      adminApi
        .getWorkPackageOptions()
        .then((response) => setOptions(response.data))
        .catch(() => undefined);
    if (canViewProjects) {
      const loadProjects = async () => {
        const allProjects: OperationalProjectListItemResponse[] = [];
        let page = 1;
        while (true) {
          const { data } = await adminApi.listOperationalProjects({ page, pageSize: 100 });
          allProjects.push(...data.items);
          if (allProjects.length >= data.total || data.items.length === 0) break;
          page += 1;
        }
        setProjects(allProjects);
      };
      void loadProjects().catch(() => undefined);
    }
  }, [canViewProjects, canManage, canAssign]);
  useEffect(() => {
    const projectIdValue = detail?.operationalProjectId;
    setProjectSchedule(null);
    if (!projectIdValue || !readsProject) return;
    let cancelled = false;
    adminApi
      .getProjectSchedule(projectIdValue)
      .then((response) => {
        if (!cancelled) setProjectSchedule(response.data);
      })
      .catch(() => {
        if (!cancelled) setProjectSchedule(null);
      });
    return () => {
      cancelled = true;
    };
  }, [detail?.operationalProjectId, readsProject]);
  const autoOpenedCreateRef = useRef<string | null>(null);
  // Display-only: the form posts the quote id, people read the quote code.
  const [sourceQuoteCode, setSourceQuoteCode] = useState<string | null>(null);
  useEffect(() => {
    if (packageId || params.get("create") !== "1" || !canManage) return;
    const requestKey = ["projectId", "opportunityId", "quoteId", "tenderId", "purpose"]
      .map((key) => params.get(key) ?? "")
      .join("|");
    if (autoOpenedCreateRef.current === requestKey) return;
    const project = Number(params.get("projectId"));
    const opportunity = Number(params.get("opportunityId"));
    const quote = Number(params.get("quoteId"));
    const tender = Number(params.get("tenderId"));
    const requestedPurpose = params.get("purpose") as WorkPackagePurpose | null;
    if (requestedPurpose === "LegalPermitting") {
      autoOpenedCreateRef.current = requestKey;
      navigate(project > 0 ? `/admin/permits?operationalProjectId=${project}` : "/admin/permits", {
        replace: true,
      });
      return;
    }
    // Departments arrive in a separate request. Opening before they load would
    // leave the receiving department unset, so wait for them instead of
    // re-opening the form on every options refresh.
    if (options.departments.length === 0) return;
    const purpose: WorkPackagePurpose = [
      "ProcurementInputPricing",
      "FinanceCommercialReview",
      "FinanceTenderReview",
      "TenderPlanning",
    ].includes(requestedPurpose ?? "")
      ? requestedPurpose!
      : tender > 0
        ? "TenderPlanning"
        : "General";
    const expectedCode =
      purpose === "ProcurementInputPricing"
        ? "PROCUREMENT"
        : purpose.startsWith("Finance")
          ? "FINANCE"
          : "";
    const expectedDepartment = options.departments.find((group) => group.code === expectedCode);
    autoOpenedCreateRef.current = requestKey;
    setSourceQuoteCode(params.get("quoteCode"));
    setPackageForm((current) => ({
      ...current,
      kind: "Project",
      purpose,
      operationalProjectId: Number.isFinite(project) && project > 0 ? project : null,
      sourceOpportunityId: Number.isFinite(opportunity) && opportunity > 0 ? opportunity : null,
      sourceQuoteId: Number.isFinite(quote) && quote > 0 ? quote : null,
      sourceTenderId: Number.isFinite(tender) && tender > 0 ? tender : null,
      departmentRoleGroupId: expectedDepartment?.id ?? current.departmentRoleGroupId,
    }));
    setPackageOpen(true);
  }, [canManage, navigate, options.departments, packageId, params]);
  useEffect(() => {
    if (!detail?.financeReview) return;
    setReviewForm({
      contractConditionsReviewed: detail.financeReview.contractConditionsReviewed,
      guaranteesReviewed: detail.financeReview.guaranteesReviewed,
      paymentTermsReviewed: detail.financeReview.paymentTermsReviewed,
      financialDossierReviewed: detail.financeReview.financialDossierReviewed,
      findings: detail.financeReview.findings ?? "",
      rowVersion: detail.financeReview.rowVersion,
    });
  }, [detail?.financeReview]);
  const departmentUsers = useMemo(
    () =>
      options.users.filter(
        (user) => user.roleGroupId === packageForm.departmentRoleGroupId && user.canLead,
      ),
    [options.users, packageForm.departmentRoleGroupId],
  );
  // Who may take over as assigner when editing: people of the receiving department who may assign.
  const editAssigners = useMemo(
    () =>
      options.users.filter(
        (user) => user.roleGroupId === detail?.departmentRoleGroupId && user.canLead,
      ),
    [options.users, detail?.departmentRoleGroupId],
  );
  const taskUsers = useMemo(
    () =>
      options.users.filter(
        (user) =>
          user.roleGroupId === (taskForm.departmentRoleGroupId || detail?.departmentRoleGroupId),
      ),
    [detail?.departmentRoleGroupId, options.users, taskForm.departmentRoleGroupId],
  );
  // The approver gets the confirmation request by email, so people without one cannot be chosen (FR-042).
  const leadUser = options.users.find((user) => user.userId === detail?.leadUserId);
  const approverCandidates = useMemo(() => {
    const meetingSource = taskEditing?.meetingSource;
    const people = meetingSource
      ? (meetingSource.confirmers ?? []).map((person) => ({
          ...person,
          userId: person.id,
        }))
      : taskUsers;
    const candidates = people.filter((user) => user.userId !== taskForm.assigneeUserId);
    const savedApproverId = taskEditing?.approverUserId;
    if (
      savedApproverId == null ||
      savedApproverId === taskForm.assigneeUserId ||
      candidates.some((user) => user.userId === savedApproverId)
    ) {
      return candidates;
    }

    const savedApprover = options.users.find((user) => user.userId === savedApproverId) ?? {
      userId: savedApproverId,
      name: taskEditing?.approverName ?? "",
      email: null,
    };
    return [...candidates, savedApprover];
  }, [options.users, taskEditing, taskForm.assigneeUserId, taskUsers]);
  // Same rule as the server: only a task its own assigner gave to themselves in an internal package has no confirmer.
  const approverRequired = !(
    detail?.kind === "Internal" && taskForm.assigneeUserId === detail.leadUserId
  );
  const kpiShown = kpiEnabled && detail?.kind !== "Internal";
  const taskKpi = taskKpiState(
    options,
    taskForm.assigneeUserId,
    taskForm.kpiDefinitionId,
    taskEditing,
  );
  const approversWithoutEmail = useMemo(
    () =>
      mergePeople([
        ...approverCandidates,
        ...(!taskEditing?.meetingSource && leadUser && leadUser.userId !== taskForm.assigneeUserId
          ? [leadUser]
          : []),
      ]).filter((user) => !canConfirm(user) && user.userId !== taskEditing?.approverUserId),
    [approverCandidates, leadUser, taskForm.assigneeUserId, taskEditing, canConfirm],
  );
  const orderedTasks = useMemo(() => {
    const tasks = detail?.tasks ?? [];
    const ids = new Set(tasks.map((task) => task.id));
    const children = new Map<number, DepartmentWorkTaskResponse[]>();
    for (const task of tasks) {
      if (!task.parentTaskId) continue;
      const siblings = children.get(task.parentTaskId) ?? [];
      siblings.push(task);
      children.set(task.parentTaskId, siblings);
    }
    const seen = new Set<number>();
    const result: { task: DepartmentWorkTaskResponse; depth: number }[] = [];
    const visit = (task: DepartmentWorkTaskResponse, depth: number) => {
      if (seen.has(task.id)) return;
      seen.add(task.id);
      result.push({ task, depth });
      children.get(task.id)?.forEach((child) => visit(child, depth + 1));
    };
    tasks
      .filter((task) => !task.parentTaskId || !ids.has(task.parentTaskId))
      .forEach((task) => visit(task, 0));
    tasks.forEach((task) => visit(task, 0));
    return result;
  }, [detail?.tasks]);
  const availableDepartments = useMemo(
    () =>
      packageForm.kind !== "Internal"
        ? options.departments.filter(
            (group) => packageForm.purpose === "TenderPlanning" || group.canReceiveProjectPackage,
          )
        : options.departments,
    [options.departments, packageForm.kind, packageForm.purpose],
  );
  const openCreatePackage = () => {
    setPackageForm({
      kind,
      purpose: "General",
      name: "",
      description: "",
      operationalProjectId: null,
      contractId: null,
      sourceOpportunityId: null,
      sourceQuoteId: null,
      sourceTenderId: null,
      departmentRoleGroupId: 0,
      participantDepartmentRoleGroupIds: [],
      leadUserId: 0,
      plannedStart: null,
      plannedEnd: null,
    });
    setPackageOpen(true);
  };
  const packageErrors: Record<string, string> = {};
  if (packageForm.kind !== "Internal" && !packageForm.operationalProjectId)
    packageErrors.project = t("workPackages.validation.projectRequired");
  if (packageForm.name.trim().length < 2 || packageForm.name.length > 300)
    packageErrors.name = t("workPackages.validation.name");
  if (!packageForm.departmentRoleGroupId)
    packageErrors.department = t("workPackages.validation.departmentRequired");
  if (!packageForm.leadUserId) packageErrors.lead = t("workPackages.validation.assignerRequired");
  if (packageForm.purpose === "TenderPlanning") {
    if (!packageForm.plannedStart) packageErrors.start = t("workPackages.validation.datesRequired");
    if (!packageForm.plannedEnd) packageErrors.end = t("workPackages.validation.datesRequired");
  }
  if (
    packageForm.plannedStart &&
    packageForm.plannedEnd &&
    packageForm.plannedEnd < packageForm.plannedStart
  )
    packageErrors.end = t("workPackages.validation.dateOrder");
  if ((packageForm.description?.length ?? 0) > 4000)
    packageErrors.description = t("workPackages.validation.description");
  const packageFieldProps = (field: string, required = false) => ({
    htmlFor: `create-package-${field}`,
    required,
    error: packageTouched[field] ? packageErrors[field] : undefined,
    onBlur: () => setPackageTouched((current) => ({ ...current, [field]: true })),
  });
  const packageControlProps = (field: string, required = false) => ({
    id: `create-package-${field}`,
    "aria-required": required || undefined,
    "aria-invalid": (packageTouched[field] && Boolean(packageErrors[field])) || undefined,
    "aria-describedby":
      packageTouched[field] && packageErrors[field] ? `create-package-${field}-error` : undefined,
  });
  const savePackage = async () => {
    setPackageSaveError(null);
    const invalidFields = Object.keys(packageErrors);
    if (invalidFields.length > 0) {
      setPackageTouched(Object.fromEntries(invalidFields.map((field) => [field, true])));
      document.getElementById(`create-package-${invalidFields[0]}`)?.focus();
      return;
    }
    setSaving(true);
    try {
      const response = await adminApi.createWorkPackage(packageForm, newIdempotencyKey());
      setPackageOpen(false);
      toast({ title: t("workPackages.toast.created") });
      navigate(`/admin/work-packages/${response.data.id}`);
    } catch (cause) {
      setPackageSaveError(translateError(t, uiError(cause, t("workPackages.error.save"))));
    } finally {
      setSaving(false);
    }
  };
  const openEditPackage = async () => {
    if (!detail) return;
    setPackageEditForm({
      name: detail.name,
      description: detail.description,
      leadUserId: detail.leadUserId,
      status: detail.status,
      plannedStart: detail.plannedStart,
      plannedEnd: detail.plannedEnd,
      rowVersion: detail.rowVersion,
    });
    setPackageEditOpen(true);
  };
  const saveEditedPackage = async () => {
    if (!detail || !packageEditForm) return;
    if (
      packageEditForm.name.trim().length < 2 ||
      packageEditForm.name.length > 300 ||
      (packageEditForm.description?.length ?? 0) > 4000 ||
      (packageEditForm.plannedStart &&
        packageEditForm.plannedEnd &&
        packageEditForm.plannedEnd < packageEditForm.plannedStart) ||
      (detail.purpose === "TenderPlanning" &&
        (!packageEditForm.plannedStart || !packageEditForm.plannedEnd))
    ) {
      toast({ variant: "destructive", title: t("workPackages.validation.editPackage") });
      return;
    }
    setSaving(true);
    try {
      await adminApi.updateWorkPackage(detail.id, packageEditForm, newIdempotencyKey());
      setPackageEditOpen(false);
      await load();
      toast({ title: t("workPackages.toast.updated") });
    } catch (cause) {
      toast({
        variant: "destructive",
        title: uiError(cause, t("workPackages.error.save")),
      });
    } finally {
      setSaving(false);
    }
  };
  const openTask = (
    task?: DepartmentWorkTaskResponse,
    parent?: DepartmentWorkTaskResponse,
    item?: ProjectScheduleItemResponse,
  ) => {
    setTaskEditing(task ?? null);
    setKpiEnabled(Boolean(task?.kpiDefinitionId));
    setTaskFiles([]);
    taskFileKeys.current.clear();
    setTaskForm(
      task
        ? workTaskRequestFrom(task)
        : {
            parentTaskId: parent?.id ?? null,
            wbsCode: suggestTaskWbsCode(detail?.tasks ?? [], parent?.id ?? null),
            title: "",
            description: "",
            departmentRoleGroupId:
              detail?.kind === "Internal" ? null : detail?.departmentRoleGroupId,
            assigneeUserId: 0,
            approverUserId: null,
            kpiDefinitionId: null,
            // A subtask starts on its parent's master-schedule item.
            projectScheduleNodeId: item?.nodeId ?? parent?.projectScheduleNodeId ?? null,
            priority: DEFAULT_TASK_PRIORITY,
            plannedStart: dateValue(
              item?.plannedStart ?? parent?.plannedStart ?? detail?.plannedStart,
            ),
            plannedEnd: dateValue(item?.plannedEnd ?? parent?.plannedEnd ?? detail?.plannedEnd),
            ccUserIds: [],
            predecessorTaskIds: [],
          },
    );
    setTaskOpen(true);
  };
  const selectTaskFiles = (files: File[], target: "form" | "attachments") => {
    if (
      files.length > 10 ||
      files.some(
        (file) =>
          file.size < 1 ||
          (taskUploadLimitMb != null && file.size > taskUploadLimitMb * 1024 * 1024) ||
          file.name.length > 255 ||
          !TASK_FILE_EXTENSIONS.some((extension) => file.name.toLowerCase().endsWith(extension)),
      )
    ) {
      if (target === "form") setTaskFiles([]);
      else setAttachmentFiles([]);
      toast({
        variant: "destructive",
        title: t("workPackages.attachments.validationLimit", {
          max: taskUploadLimitMb ?? BUSINESS_FILE_MAX_MB,
        }),
      });
      return;
    }
    if (target === "form") setTaskFiles(files);
    else setAttachmentFiles(files);
    taskFileKeys.current.clear();
  };
  const uploadTaskFiles = async (taskId: number, files: File[]) => {
    if (!detail) return { failed: files, error: t("workPackages.error.save") };
    const failed: File[] = [];
    let error: string | null = null;
    for (const file of files) {
      const key = taskFileKeys.current.get(file) ?? newIdempotencyKey();
      taskFileKeys.current.set(file, key);
      try {
        await adminApi.uploadWorkTaskAttachment(detail.id, taskId, file, key);
        taskFileKeys.current.delete(file);
      } catch (cause) {
        failed.push(file);
        error ??= `${file.name}: ${uiError(cause)}`;
      }
    }
    return { failed, error };
  };
  const openAttachments = async (task: DepartmentWorkTaskResponse) => {
    if (!detail) return;
    setAttachmentTask(task);
    setAttachmentsOpen(true);
    setAttachments([]);
    setAttachmentFiles([]);
    setAttachmentError(null);
    setAttachmentBusy(true);
    try {
      setAttachments((await adminApi.listWorkTaskAttachments(detail.id, task.id)).data);
    } catch (cause) {
      setAttachmentError(uiError(cause));
    } finally {
      setAttachmentBusy(false);
    }
  };
  const addAttachments = async () => {
    if (!detail || !attachmentTask || attachmentFiles.length === 0) return;
    setAttachmentBusy(true);
    setAttachmentError(null);
    try {
      const result = await uploadTaskFiles(attachmentTask.id, attachmentFiles);
      setAttachmentFiles(result.failed);
      setAttachments((await adminApi.listWorkTaskAttachments(detail.id, attachmentTask.id)).data);
      if (result.error) setAttachmentError(result.error);
      else toast({ title: t("workPackages.attachments.uploaded") });
    } catch (cause) {
      setAttachmentError(uiError(cause));
    } finally {
      setAttachmentBusy(false);
    }
  };
  const downloadAttachment = async (attachment: DepartmentWorkTaskAttachmentResponse) => {
    if (!detail || !attachmentTask) return;
    setAttachmentBusy(true);
    setAttachmentError(null);
    try {
      const response = await adminApi.downloadWorkTaskAttachment(
        detail.id,
        attachmentTask.id,
        attachment.id,
      );
      const url = URL.createObjectURL(response.data);
      const link = document.createElement("a");
      link.href = url;
      link.download = attachment.originalFileName;
      link.click();
      URL.revokeObjectURL(url);
    } catch (cause) {
      setAttachmentError(uiError(cause));
    } finally {
      setAttachmentBusy(false);
    }
  };
  const loadAttachmentBlob = async (attachment: DepartmentWorkTaskAttachmentResponse) => {
    if (!detail || !attachmentTask)
      throw new Error("Attachment context is no longer available. Reopen the task attachments.");
    const response = await adminApi.downloadWorkTaskAttachment(
      detail.id,
      attachmentTask.id,
      attachment.id,
    );
    return response.data;
  };
  const deleteAttachment = async (attachment: DepartmentWorkTaskAttachmentResponse) => {
    if (
      !detail ||
      !attachmentTask ||
      !(await confirmAction(
        t("workPackages.attachments.deleteConfirm", { name: attachment.originalFileName }),
      ))
    )
      return;
    setAttachmentBusy(true);
    setAttachmentError(null);
    try {
      await adminApi.deleteWorkTaskAttachment(detail.id, attachmentTask.id, attachment.id);
      setAttachments((current) => current.filter((item) => item.id !== attachment.id));
      toast({ title: t("workPackages.attachments.deleted") });
    } catch (cause) {
      setAttachmentError(uiError(cause));
    } finally {
      setAttachmentBusy(false);
    }
  };
  const previewDelete = async () => {
    if (!detail) return;
    setDeleteOpen(true);
    setDeleteLoading(true);
    setDeleteError(null);
    setDeleteImpact(null);
    try {
      setDeleteImpact((await adminApi.getWorkPackageDeletionImpact(detail.id)).data);
    } catch (cause) {
      setDeleteError(uiError(cause));
    } finally {
      setDeleteLoading(false);
    }
  };
  const confirmDelete = async (confirmation: string) => {
    if (!detail || !deleteImpact) return null;
    setDeleting(true);
    setDeleteError(null);
    try {
      await adminApi.deleteWorkPackage(
        detail.id,
        { confirmation, planToken: deleteImpact.planToken, rowVersion: detail.rowVersion },
        newIdempotencyKey(),
      );
      return null;
    } catch (cause) {
      setDeleteError(uiError(cause));
      throw cause;
    } finally {
      setDeleting(false);
    }
  };
  const previewDeleteTask = async (task: DepartmentWorkTaskResponse) => {
    if (!detail) return;
    setTaskDeleteTarget(task);
    setTaskDeleteOpen(true);
    setTaskDeleteLoading(true);
    setTaskDeleteError(null);
    setTaskDeleteImpact(null);
    try {
      setTaskDeleteImpact((await adminApi.getWorkTaskDeletionImpact(detail.id, task.id)).data);
    } catch (cause) {
      setTaskDeleteError(uiError(cause));
    } finally {
      setTaskDeleteLoading(false);
    }
  };
  const confirmDeleteTask = async (confirmation: string) => {
    if (!detail || !taskDeleteImpact || !taskDeleteTarget) return null;
    setTaskDeleting(true);
    setTaskDeleteError(null);
    try {
      await adminApi.deleteWorkTask(
        detail.id,
        taskDeleteTarget.id,
        {
          confirmation,
          planToken: taskDeleteImpact.planToken,
          rowVersion: taskDeleteTarget.rowVersion,
        },
        newIdempotencyKey(),
      );
      return null;
    } catch (cause) {
      setTaskDeleteError(uiError(cause));
      throw cause;
    } finally {
      setTaskDeleting(false);
    }
  };
  const disableTask = async (task: DepartmentWorkTaskResponse) => {
    if (
      !detail ||
      !(await confirmAction(t("workPackages.confirm.disableTaskRetention", { title: task.title }), {
        destructive: false,
        confirmLabel: t("workPackages.action.disableTask"),
      }))
    )
      return;
    try {
      await adminApi.disableWorkTask(detail.id, task.id, task.rowVersion, newIdempotencyKey());
      await load();
    } catch (cause) {
      toast({ variant: "destructive", title: uiError(cause, t("workPackages.error.save")) });
    }
  };
  const restoreTask = async (task: DepartmentWorkTaskResponse) => {
    if (
      !detail ||
      !(await confirmAction(t("workPackages.confirm.restoreTask", { title: task.title }), {
        destructive: false,
        confirmLabel: t("workPackages.action.restoreTask"),
      }))
    )
      return;
    try {
      await adminApi.restoreWorkTask(detail.id, task.id, task.rowVersion, newIdempotencyKey());
      await load();
    } catch (cause) {
      toast({ variant: "destructive", title: uiError(cause, t("workPackages.error.save")) });
    }
  };
  const overrun = useScheduleOverrunPrompt();
  const saveTask = async () => {
    if (
      !detail ||
      !taskForm.wbsCode.trim() ||
      taskForm.title.trim().length < 2 ||
      !taskForm.assigneeUserId ||
      !taskForm.plannedStart ||
      !taskForm.plannedEnd ||
      taskForm.plannedEnd < taskForm.plannedStart ||
      taskForm.assigneeUserId === taskForm.approverUserId ||
      (taskForm.approverUserId == null && approverRequired)
    ) {
      toast({ variant: "destructive", title: t("workPackages.validation.task") });
      return;
    }
    if (
      taskEditing &&
      taskForm.priority !== taskEditing.priority &&
      !taskForm.priorityReason?.trim()
    ) {
      toast({ variant: "destructive", title: t("taskPriority.reasonRequired") });
      return;
    }
    const kpiOn = kpiEnabled && detail.kind !== "Internal" && !taskKpi.isParent;
    if (kpiOn && !taskKpi.selected) {
      toast({
        variant: "destructive",
        title: t(taskKpi.emptyReasonKey ?? "workPackages.validation.kpi"),
      });
      return;
    }
    // The frame loads separately, so it can still be unknown here (first save
    // after opening, or a failed fetch). Load it before validating instead of
    // skipping the link and date checks. If this fetch also fails, the server
    // stays the authority.
    let schedule = projectSchedule;
    if (detail.operationalProjectId && !schedule) {
      try {
        schedule = (await adminApi.getProjectSchedule(detail.operationalProjectId)).data;
        setProjectSchedule(schedule);
      } catch {
        schedule = null;
      }
    }
    const frameItems =
      schedule?.revisions.find((revision) => revision.id === schedule?.publishedRevisionId)
        ?.items ?? [];
    const frameNode = frameItems.find((item) => item.nodeId === taskForm.projectScheduleNodeId);
    if (frameItems.length > 0 && !frameNode) {
      toast({ variant: "destructive", title: t("workPackages.validation.masterWbsRequired") });
      return;
    }
    // Only the start is blocked here, and only when this save moves it; a late end asks for a reason.
    const startMoved =
      !taskEditing ||
      taskEditing.projectScheduleNodeId !== taskForm.projectScheduleNodeId ||
      taskForm.plannedStart < taskEditing.plannedStart.slice(0, 10);
    if (frameNode && startMoved && taskForm.plannedStart < frameNode.plannedStart) {
      toast({
        variant: "destructive",
        title: t("workPackages.validation.masterWbsDates", { wbs: frameNode.wbsCode }),
      });
      return;
    }
    setSaving(true);
    const body = {
      ...taskForm,
      kpiDefinitionId: kpiOn ? (taskKpi.selected?.id ?? null) : null,
      plannedStart: apiDate(taskForm.plannedStart),
      plannedEnd: apiDate(taskForm.plannedEnd),
    };
    try {
      const saved = await overrun.withReason(async (scheduleOverrunReason) => {
        const request = { ...body, scheduleOverrunReason };
        return taskEditing
          ? (await adminApi.updateWorkTask(detail.id, taskEditing.id, request, newIdempotencyKey()))
              .data
          : (await adminApi.addWorkTask(detail.id, request, newIdempotencyKey())).data;
      });
      if (!saved) return;
      const uploads = await uploadTaskFiles(saved.id, taskFiles);
      setTaskFiles(uploads.failed);
      if (uploads.error) {
        setTaskEditing({
          ...saved,
          meetingSource: taskEditing?.meetingSource ?? saved.meetingSource,
        });
        setTaskForm((current) => ({ ...current, rowVersion: saved.rowVersion }));
        toast({ variant: "destructive", title: uploads.error });
        await load();
        return;
      }
      setTaskOpen(false);
      toast({
        title: t(taskEditing ? "workPackages.toast.taskUpdated" : "workPackages.toast.taskCreated"),
      });
      await load();
    } catch (cause) {
      toast({
        variant: "destructive",
        title: uiError(cause, t("workPackages.error.save")),
      });
    } finally {
      setSaving(false);
    }
  };
  /**
   * Saves dates from a Gantt drag, or an overrun reason on unchanged dates; false leaves the bar where it was.
   */
  const moveTask = async (task: DepartmentWorkTaskResponse, range: DateRange, reason?: string) => {
    if (!detail) return false;
    const body = {
      ...workTaskRequestFrom(task),
      plannedStart: apiDate(range.start),
      plannedEnd: apiDate(range.end),
    };
    try {
      const saved = await overrun.withReason((scheduleOverrunReason) =>
        adminApi.updateWorkTask(
          detail.id,
          task.id,
          { ...body, scheduleOverrunReason: scheduleOverrunReason ?? reason },
          newIdempotencyKey(),
        ),
      );
      if (!saved) return false;
      toast({ title: t("scheduleGantt.saved") });
      await load();
      return true;
    } catch (cause) {
      toast({ variant: "destructive", title: uiError(cause, t("workPackages.error.save")) });
      // A stale row would make every later drag of this bar fail too.
      await load();
      return false;
    }
  };
  const transitionPackage = async (status: WorkPackageStatus) => {
    if (
      !detail ||
      (detail.sourceTenderArchived && detail.status === "Completed" && status === "Active")
    )
      return;
    try {
      await adminApi.updateWorkPackage(
        detail.id,
        {
          name: detail.name,
          description: detail.description,
          status,
          plannedStart: detail.plannedStart,
          plannedEnd: detail.plannedEnd,
          rowVersion: detail.rowVersion,
        },
        newIdempotencyKey(),
      );
      await load();
    } catch (cause) {
      toast({
        variant: "destructive",
        title: uiError(cause, t("workPackages.error.save")),
      });
    }
  };
  const progressTask = async (
    task: DepartmentWorkTaskResponse,
    complete = false,
    percent?: number,
  ) => {
    if (!detail) return;
    const selectedSubtasks = task.hasSubtasks
      ? detail.tasks
          .filter((candidate) => candidate.status === "InProgress")
          .filter((candidate) => {
            let parentId = candidate.parentTaskId;
            while (parentId != null) {
              if (parentId === task.id) return true;
              parentId = detail.tasks.find((item) => item.id === parentId)?.parentTaskId;
            }
            return false;
          })
      : [];
    if (
      complete &&
      task.hasSubtasks &&
      !(await confirmAction(
        t("workPackages.confirm.completeParentCascade", {
          tasks: selectedSubtasks.map((item) => `${item.wbsCode} · ${item.title}`).join(", "),
        }),
        {
          destructive: false,
          confirmLabel: t("workPackages.action.completeTask"),
        },
      ))
    )
      return;
    const nextProgress = complete
      ? 100
      : Math.min(99, Math.max(1, percent ?? task.progressPercent));
    try {
      await adminApi.updateWorkTaskProgress(
        detail.id,
        task.id,
        {
          progressPercent: nextProgress,
          status: complete ? "Completed" : "InProgress",
          confirmSubtasksCompletion: complete && task.hasSubtasks,
          rowVersion: task.rowVersion,
        },
        newIdempotencyKey(),
      );
      setProgressOpen(false);
      await load();
    } catch (cause) {
      toast({
        variant: "destructive",
        title: uiError(cause, t("workPackages.error.save")),
      });
    }
  };
  const cancelTask = async (task: DepartmentWorkTaskResponse) => {
    if (
      !detail ||
      !(await confirmAction(
        task.hasSubtasks
          ? t("workPackages.confirm.cancelParent")
          : t("workPackages.confirm.cancelTask", { title: task.title }),
        {
          destructive: true,
          confirmLabel: t("workPackages.action.cancelTask"),
        },
      ))
    )
      return;
    try {
      await adminApi.updateWorkTaskProgress(
        detail.id,
        task.id,
        {
          progressPercent: task.progressPercent,
          status: "Cancelled",
          rowVersion: task.rowVersion,
        },
        newIdempotencyKey(),
      );
      await load();
    } catch (cause) {
      toast({
        variant: "destructive",
        title: uiError(cause, t("workPackages.error.save")),
      });
    }
  };
  const openProgress = (task: DepartmentWorkTaskResponse) => {
    setProgressTaskEditing(task);
    setProgressPercent(Math.max(1, Math.min(99, task.progressPercent || 1)));
    setProgressOpen(true);
  };
  const verifyTask = async (task: DepartmentWorkTaskResponse) => {
    if (!detail) return;
    // Confirming ends the work, so ask first and point at the way back for a task that is not right.
    const confirmed = await confirmAction(
      t("workPackages.confirmTask.message", { title: task.title }),
      {
        destructive: false,
        confirmLabel: t(verifyTaskTextKeys(task).action),
      },
    );
    if (!confirmed) return;
    try {
      await adminApi.verifyWorkTask(detail.id, task.id, task.rowVersion, newIdempotencyKey());
      toast({ title: t(verifyTaskTextKeys(task).toast) });
      await load();
    } catch (cause) {
      toast({
        variant: "destructive",
        title: uiError(cause, t("workPackages.error.save")),
      });
    }
  };
  const changeTaskPriority = async (
    task: DepartmentWorkTaskResponse,
    priority: TaskPriority,
    reason: string,
  ) => {
    if (!detail || priority === task.priority) return;
    try {
      await adminApi.setWorkTaskPriority(
        detail.id,
        task.id,
        priority,
        reason,
        task.rowVersion,
        newIdempotencyKey(),
      );
      toast({ title: t("taskPriority.saved") });
      await load();
    } catch (cause) {
      toast({ variant: "destructive", title: uiError(cause, t("workPackages.error.save")) });
    }
  };
  const rejectTask = async () => {
    if (!detail || !rejectTaskEditing || !rejectReason.trim()) return;
    try {
      await adminApi.rejectWorkTask(
        detail.id,
        rejectTaskEditing.id,
        rejectTaskEditing.rowVersion,
        rejectReason.trim(),
        newIdempotencyKey(),
      );
      setRejectTaskEditing(null);
      setRejectReason("");
      toast({ title: t("workPackages.toast.returned") });
      await load();
    } catch (cause) {
      toast({
        variant: "destructive",
        title: uiError(cause, t("workPackages.error.save")),
      });
    }
  };
  const resetPriceForm = () => {
    setPriceEditing(null);
    setPriceForm({
      vendorId: 0,
      supplierReference: "",
      currency: getActiveCurrency(),
      validUntil: "",
      note: "",
      lines: [newPriceLine()],
    });
  };
  const openPriceOffer = (offer?: InputPriceOfferResponse) => {
    if (!offer) {
      resetPriceForm();
      setPriceOpen(true);
      return;
    }
    setPriceEditing({ id: offer.id, rowVersion: offer.rowVersion });
    setPriceForm({
      vendorId: offer.vendorId,
      supplierReference: offer.supplierReference,
      currency: getActiveCurrency(),
      validUntil: dateValue(offer.validUntil),
      note: offer.note ?? "",
      lines: offer.lines.map((line) => ({
        itemCode: line.itemCode,
        description: line.description,
        unit: line.unit,
        quantity: line.quantity,
        unitPrice: line.unitPrice,
        vatPercent: line.vatPercent,
        sortOrder: line.sortOrder,
      })),
    });
    setPriceOpen(true);
  };
  const savePriceOffer = async () => {
    if (
      !detail ||
      !priceForm.vendorId ||
      !priceForm.supplierReference.trim() ||
      !priceForm.validUntil ||
      priceForm.lines.some(
        (line) =>
          !line.itemCode.trim() ||
          !line.description.trim() ||
          !line.unit.trim() ||
          !Number.isFinite(line.quantity) ||
          line.quantity < 0.0001 ||
          line.quantity > 999999999999 ||
          !Number.isFinite(line.unitPrice) ||
          line.unitPrice < 0 ||
          line.unitPrice > 999999999999 ||
          !Number.isFinite(line.vatPercent) ||
          line.vatPercent < 0 ||
          line.vatPercent > 100,
      )
    ) {
      toast({ variant: "destructive", title: t("workPackages.inputPrice.validation") });
      return;
    }
    setSaving(true);
    const body: UpsertInputPriceOfferRequest = {
      ...priceForm,
      validUntil: `${priceForm.validUntil}T23:59:59.000Z`,
    };
    try {
      if (priceEditing)
        await adminApi.updateInputPriceOffer(
          detail.id,
          priceEditing.id,
          { ...body, rowVersion: priceEditing.rowVersion },
          newIdempotencyKey(),
        );
      else await adminApi.addInputPriceOffer(detail.id, body, newIdempotencyKey());
      setPriceOpen(false);
      resetPriceForm();
      await load();
    } catch (cause) {
      toast({
        variant: "destructive",
        title: uiError(cause, t("workPackages.error.save")),
      });
    } finally {
      setSaving(false);
    }
  };
  const fetchApprovalPreview = (
    packageId: number,
    offerId?: number,
    boqId?: number,
    recipients?: WorkPackageApprovalRecipients,
  ) =>
    boqId
      ? adminApi.previewWorkPackageBoqApproval(packageId, boqId, recipients)
      : adminApi.previewWorkPackageApprovalEmail(packageId, offerId, recipients);
  const previewApproval = async (rowVersion: string, offerId?: number, boqId?: number) => {
    if (!detail || approvalBusy) return;
    // The record's author cannot approve it, so they are left out of the picker.
    const authorId = boqId
      ? detail.boqWorkbooks?.find((boq) => boq.id === boqId)?.preparedByUserId
      : offerId
        ? detail.inputPriceOffers?.find((offer) => offer.id === offerId)?.createdByUserId
        : detail.financeReview?.createdByUserId;
    if (
      !(await confirmAction(t("approvalEmail.sendConfirm"), {
        destructive: false,
        confirmLabel: t("approvalEmail.continue"),
      }))
    )
      return;
    setApprovalBusy(true);
    try {
      const packageId = detail.id;
      void adminApi
        .listWorkPackageEmailContacts(packageId)
        .then(({ data: contacts }) => setEmailContacts(contacts))
        .catch(() => setEmailContacts([]));
      const { data: options } = await adminApi.listWorkPackageApprovers(packageId);
      const candidates = options.filter((option) => option.userId !== authorId);
      const canApprove = reachableWhen(
        emailOn(
          boqId
            ? "work-package-boq.requested"
            : offerId
              ? "input-price-offer.requested"
              : "finance-review.requested",
        ),
      );
      const eligible = candidates.filter(canApprove);
      const withoutEmail = candidates
        .filter((option) => !canApprove(option))
        .map((option) => option.name);
      setApproverNamesWithoutEmail(withoutEmail);
      if (eligible.length === 0) {
        toast({
          variant: "destructive",
          title: t(offerId || boqId ? "approvalEmail.noPriceApprover" : "approvalEmail.noApprover"),
          description:
            withoutEmail.length > 0
              ? t("contracts.review.noEmailHidden", { names: withoutEmail.join(", ") })
              : undefined,
        });
        return;
      }
      // Nobody is preselected: the email is rendered once the sender picks the approver.
      setApprovers(eligible);
      setApproverId(null);
      setApprovalPreview({
        previewToken: "",
        toEmail: "",
        subject: "",
        body: "",
        ccEmails: [],
        emailEnabled: true,
        packageId: detail.id,
        offerId,
        boqId,
        rowVersion,
        idempotencyKey: newIdempotencyKey(),
      });
      setApprovalCcIds([]);
      setApprovalError("");
    } catch (cause) {
      toast({
        variant: "destructive",
        title: uiError(cause, t("workPackages.error.save")),
      });
    } finally {
      setApprovalBusy(false);
    }
  };
  const submitPriceOffer = (offerId: number, rowVersion: string) =>
    previewApproval(rowVersion, offerId);
  // The email is rendered again for every recipient change: the send confirms exactly what was shown.
  const rerenderApproval = async (nextApproverId: number, ccUserIds: number[]) => {
    if (!approvalPreview || approvalBusy) return;
    setApproverId(nextApproverId);
    setApprovalCcIds(ccUserIds);
    setApprovalBusy(true);
    setApprovalError("");
    try {
      const { data } = await fetchApprovalPreview(
        approvalPreview.packageId,
        approvalPreview.offerId,
        approvalPreview.boqId,
        { approverUserId: nextApproverId, ccUserIds },
      );
      setApprovalPreview({ ...approvalPreview, ...data, idempotencyKey: newIdempotencyKey() });
    } catch (cause) {
      setApprovalError(uiError(cause, t("workPackages.error.save")));
    } finally {
      setApprovalBusy(false);
    }
  };
  const chooseApprover = (userId: number) => {
    if (userId === approverId) return;
    void rerenderApproval(
      userId,
      approvalCcIds.filter((id) => id !== userId),
    );
  };
  const chooseCc = (ccUserIds: number[]) => {
    if (approverId !== null) void rerenderApproval(approverId, ccUserIds);
    else setApprovalCcIds(ccUserIds);
  };
  const confirmApproval = async () => {
    if (!approvalPreview || approvalBusy) return;
    setApprovalBusy(true);
    try {
      const {
        packageId: id,
        offerId,
        boqId,
        rowVersion,
        previewToken,
        idempotencyKey,
      } = approvalPreview;
      if (boqId)
        await adminApi.submitWorkPackageBoq(id, boqId, rowVersion, idempotencyKey, previewToken);
      else if (offerId)
        await adminApi.submitInputPriceOffer(id, offerId, rowVersion, idempotencyKey, previewToken);
      else await adminApi.submitFinanceReview(id, rowVersion, idempotencyKey, previewToken);
      setApprovalPreview(null);
      setApprovalFeedback({ message: t("approvalEmail.queued"), failed: false });
      setApprovalTracking({
        packageId: id,
        recordId: boqId ?? offerId ?? detail!.financeReview!.id,
        type: boqId ? "ProjectBoqRevision" : offerId ? "InputPriceOffer" : "FinanceReview",
      });
      toast({ title: t("approvalEmail.queued") });
      await load();
      requestAnimationFrame(() =>
        approvalNoticeRef.current?.scrollIntoView({ behavior: "smooth", block: "nearest" }),
      );
    } catch (cause) {
      setApprovalError(uiError(cause, t("workPackages.error.save")));
      toast({
        variant: "destructive",
        title: uiError(cause, t("workPackages.error.save")),
      });
    } finally {
      setApprovalBusy(false);
    }
  };
  const decidePriceOffer = async (offerId: number, approved: boolean, rowVersion: string) => {
    if (!detail) return;
    const send = async (reason: string | null) => {
      try {
        await adminApi.decideInputPriceOffer(
          detail.id,
          offerId,
          approved,
          reason,
          rowVersion,
          newIdempotencyKey(),
        );
        await load();
      } catch (cause) {
        toast({
          variant: "destructive",
          title: uiError(cause, t("workPackages.error.save")),
        });
      }
    };
    if (approved) await send(null);
    else setRejection(() => send);
  };
  const submitBoq = (boqId: number, rowVersion: string) =>
    previewApproval(rowVersion, undefined, boqId);
  const decideBoq = async (boqId: number, approved: boolean, rowVersion: string) => {
    if (!detail) return;
    const send = async (reason: string | null) => {
      try {
        await adminApi.decideWorkPackageBoq(
          detail.id,
          boqId,
          approved,
          reason,
          rowVersion,
          newIdempotencyKey(),
        );
        await load();
      } catch (cause) {
        toast({
          variant: "destructive",
          title: uiError(cause, t("workPackages.error.save")),
        });
      }
    };
    if (approved) await send(null);
    else setRejection(() => send);
  };
  const saveFinanceReview = async () => {
    if (!detail) return;
    try {
      await adminApi.saveFinanceReview(detail.id, reviewForm, newIdempotencyKey());
      await load();
    } catch (cause) {
      toast({
        variant: "destructive",
        title: uiError(cause, t("workPackages.error.save")),
      });
    }
  };
  const submitFinanceReview = async () => {
    if (detail?.financeReview) await previewApproval(detail.financeReview.rowVersion);
  };
  const decideFinanceReview = async (approved: boolean) => {
    if (!detail?.financeReview) return;
    const { rowVersion } = detail.financeReview;
    const send = async (reason: string | null) => {
      try {
        await adminApi.decideFinanceReview(
          detail.id,
          approved,
          reason,
          rowVersion,
          newIdempotencyKey(),
        );
        await load();
      } catch (cause) {
        toast({
          variant: "destructive",
          title: uiError(cause, t("workPackages.error.save")),
        });
      }
    };
    if (approved) await send(null);
    else setRejection(() => send);
  };
  const cancelRejection = () => setRejection(null);
  const confirmRejection = async (reason: string) => {
    const run = rejection;
    setRejection(null);
    await run?.(reason);
  };
  return {
    overrunDialog: overrun.dialog,
    moveTask,
    canConfirm,
    LIST_PAGE_SIZE,
    view,
    setView,
    id,
    location,
    params,
    setParams,
    navigate,
    t,
    currentUserId,
    has,
    packageId,
    kindFromPath,
    kind,
    subPages,
    activeSubPage,
    canViewProjects,
    canManage,
    canAssign,
    canProgress,
    canCreate,
    rows,
    total,
    detail,
    detailBackTarget,
    options,
    projects,
    projectSchedule,
    search,
    setSearch,
    departmentFilter,
    statusFilter,
    purposeFilter,
    projectFilter,
    page,
    activeFilterCount,
    setPage,
    updateFilter,
    loading,
    error,
    filtersOpen,
    setFiltersOpen,
    packageOpen,
    setPackageOpen,
    packageSaveError,
    packageEditOpen,
    setPackageEditOpen,
    packageEditForm,
    setPackageEditForm,
    taskOpen,
    setTaskOpen,
    taskFiles,
    attachmentsOpen,
    setAttachmentsOpen,
    attachmentTask,
    attachments,
    attachmentFiles,
    attachmentBusy,
    attachmentError,
    taskPermits,
    permitsLoaded,
    progressOpen,
    setProgressOpen,
    saving,
    deleteOpen,
    setDeleteOpen,
    approvalPreview,
    approvers,
    approverNamesWithoutEmail,
    emailContacts,
    approverId,
    chooseApprover,
    setApprovalPreview,
    approvalBusy,
    approvalCcIds,
    chooseCc,
    approvalError,
    setApprovalError,
    approvalFeedback,
    approvalDeliveries,
    approvalNoticeRef,
    deleteImpact,
    deleteLoading,
    deleteError,
    deleting,
    taskEditing,
    progressTaskEditing,
    progressPercent,
    setProgressPercent,
    rejectTaskEditing,
    setRejectTaskEditing,
    rejectReason,
    setRejectReason,
    priceOpen,
    setPriceOpen,
    priceEditing,
    priceForm,
    setPriceForm,
    reviewForm,
    setReviewForm,
    packageForm,
    setPackageForm,
    sourceQuoteCode,
    taskForm,
    setTaskForm,
    taskKpi,
    kpiEnabled,
    setKpiEnabled,
    kpiShown,
    approverRequired,
    unavailablePredecessorIds,
    load,
    departmentUsers,
    taskUploadLimitMb,
    editAssigners,
    taskUsers,
    leadUser,
    approverCandidates,
    approversWithoutEmail,
    orderedTasks,
    changeTaskPriority,
    availableDepartments,
    openCreatePackage,
    packageFieldProps,
    packageControlProps,
    savePackage,
    openEditPackage,
    saveEditedPackage,
    openTask,
    selectTaskFiles,
    openAttachments,
    addAttachments,
    downloadAttachment,
    loadAttachmentBlob,
    deleteAttachment,
    previewDelete,
    confirmDelete,
    taskDeleteOpen,
    setTaskDeleteOpen,
    taskDeleteImpact,
    taskDeleteLoading,
    taskDeleteError,
    taskDeleting,
    previewDeleteTask,
    confirmDeleteTask,
    disableTask,
    restoreTask,
    saveTask,
    transitionPackage,
    progressTask,
    cancelTask,
    openProgress,
    verifyTask,
    rejectTask,
    resetPriceForm,
    openPriceOffer,
    savePriceOffer,
    submitPriceOffer,
    confirmApproval,
    decidePriceOffer,
    submitBoq,
    decideBoq,
    saveFinanceReview,
    submitFinanceReview,
    decideFinanceReview,
    rejection,
    cancelRejection,
    confirmRejection,
    dateValue,
    suggestTaskWbsCode,
    apiDate,
    TASK_FILE_EXTENSIONS,
    statusTone,
  };
}
